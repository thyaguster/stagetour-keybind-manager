using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using StageTourRemapper.Models;

namespace StageTourRemapper.Services;

public enum CaptureMode
{
    None,
    Source,
    TargetKey
}

public sealed class ConnectedDeviceInfo
{
    public InputSourceType Type { get; init; }
    public int Index { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Detail { get; init; } = string.Empty;
}

public sealed class InputEngine : IDisposable
{
    private readonly object _stateLock = new();
    private readonly HashSet<InputToken> _pressedTokens = new();
    private readonly Dictionary<int, int> _heldTargetVkCounts = new();
    private readonly Dictionary<InputToken, List<MappingEntry>> _activeLookup = new();

    private readonly List<IntPtr> _midiHandles = new();
    private readonly List<NativeWin32.MidiInProc> _midiCallbacks = new(); // keep delegates alive
    private readonly Dictionary<int, NativeWin32.JOYCAPS> _joyCaps = new();

    private NativeWin32.LowLevelKeyboardProc? _kbProc;
    private IntPtr _kbHookHandle = IntPtr.Zero;

    private Thread? _pollThread;
    private volatile bool _running;
    private volatile bool _remappingEnabled;
    private volatile bool _onlyWhenGameFocused = true;
    private volatile bool _suppressOriginalKey = true;
    private string _targetProcessName = "StageTour";
    private volatile bool _lastGameFocused;
    private DateTime _lastFocusCheckUtc = DateTime.MinValue;

    private volatile CaptureMode _captureMode = CaptureMode.None;
    private volatile bool _captureIgnoreUntilRelease;

    public event Action<InputToken>? SourceCaptured;
    public event Action<int, string>? TargetKeyCaptured;
    public event Action<string>? LastActivityChanged;
    public event Action<bool>? GameFocusChanged;
    public event Action? EmergencyStopped;
    public event Action<IReadOnlyList<ConnectedDeviceInfo>>? DevicesChanged;
    public event Action<IReadOnlyCollection<InputToken>>? PressedTokensUpdated;

    public bool RemappingEnabled
    {
        get => _remappingEnabled;
        set
        {
            if (_remappingEnabled == value) return;
            _remappingEnabled = value;
            if (!value) ReleaseAllHeldTargetKeys();
        }
    }

    public bool OnlyWhenGameFocused
    {
        get => _onlyWhenGameFocused;
        set
        {
            _onlyWhenGameFocused = value;
            if (!IsEffectivelyActive()) ReleaseAllHeldTargetKeys();
        }
    }

    public bool SuppressOriginalKey
    {
        get => _suppressOriginalKey;
        set => _suppressOriginalKey = value;
    }

    public string TargetProcessName
    {
        get => _targetProcessName;
        set => _targetProcessName = value?.Trim() ?? string.Empty;
    }

    public void Start()
    {
        if (_running) return;
        _running = true;

        InstallKeyboardHook();
        RefreshDevices();

        _pollThread = new Thread(PollLoop)
        {
            IsBackground = true,
            Name = "InputPollThread",
            Priority = ThreadPriority.AboveNormal
        };
        _pollThread.Start();
    }

    public void UpdateMappings(IEnumerable<MappingEntry> entries)
    {
        lock (_stateLock)
        {
            _activeLookup.Clear();
            foreach (var entry in entries)
            {
                if (entry.Source is { SourceType: not InputSourceType.None } src && entry.TargetKeyVk > 0)
                {
                    if (!_activeLookup.TryGetValue(src, out var list))
                    {
                        list = new List<MappingEntry>();
                        _activeLookup[src] = list;
                    }
                    list.Add(entry);
                }
            }
        }
    }

    public void BeginCapture(CaptureMode mode)
    {
        _captureIgnoreUntilRelease = false;
        _captureMode = mode;
    }

    public void CancelCapture()
    {
        _captureMode = CaptureMode.None;
    }

    public void RefreshDevices()
    {
        var devices = new List<ConnectedDeviceInfo>
        {
            new() { Type = InputSourceType.Keyboard, Index = 0, Name = "Keyboard", Detail = "Global Hook" }
        };

        // XInput 0..3
        for (uint i = 0; i < 4; i++)
        {
            if (NativeWin32.XInputGetState(i, out _) == 0)
            {
                devices.Add(new ConnectedDeviceInfo
                {
                    Type = InputSourceType.XInput,
                    Index = (int)i,
                    Name = $"XInput #{i + 1}",
                    Detail = "Xbox / XInput Controller"
                });
            }
        }

        // DirectJoy 0..15
        lock (_joyCaps)
        {
            _joyCaps.Clear();
            uint maxDevs = Math.Min(NativeWin32.joyGetNumDevs(), 16u);
            for (uint i = 0; i < maxDevs; i++)
            {
                var info = new NativeWin32.JOYINFOEX
                {
                    dwSize = (uint)Marshal.SizeOf<NativeWin32.JOYINFOEX>(),
                    dwFlags = NativeWin32.JOY_RETURNALL
                };
                if (NativeWin32.joyGetPosEx(i, ref info) == 0)
                {
                    string pname = $"Joystick #{i + 1}";
                    string detail = "HID / DirectInput";
                    if (NativeWin32.joyGetDevCaps((UIntPtr)i, out var caps, (uint)Marshal.SizeOf<NativeWin32.JOYCAPS>()) == 0)
                    {
                        _joyCaps[(int)i] = caps;
                        if (!string.IsNullOrWhiteSpace(caps.szPname))
                            pname = caps.szPname.Trim();
                        detail = $"{caps.wNumButtons} btns, {caps.wNumAxes} axes";
                    }
                    devices.Add(new ConnectedDeviceInfo
                    {
                        Type = InputSourceType.DirectJoy,
                        Index = (int)i,
                        Name = pname,
                        Detail = detail
                    });
                }
            }
        }

        // MIDI Inputs
        CloseMidiDevices();
        uint midiCount = NativeWin32.midiInGetNumDevs();
        for (uint i = 0; i < midiCount; i++)
        {
            string mname = $"MIDI #{i + 1}";
            if (NativeWin32.midiInGetDevCaps((UIntPtr)i, out var mcaps, (uint)Marshal.SizeOf<NativeWin32.MIDIINCAPS>()) == 0)
            {
                if (!string.IsNullOrWhiteSpace(mcaps.szPname))
                    mname = mcaps.szPname.Trim();
            }

            uint devIdx = i;
            NativeWin32.MidiInProc cb = (hMidiIn, wMsg, dwInstance, dwParam1, dwParam2) =>
                OnMidiMessage((int)devIdx, wMsg, dwParam1);

            if (NativeWin32.midiInOpen(out IntPtr handle, i, cb, IntPtr.Zero, NativeWin32.CALLBACK_FUNCTION) == 0)
            {
                _midiCallbacks.Add(cb);
                _midiHandles.Add(handle);
                NativeWin32.midiInStart(handle);
                devices.Add(new ConnectedDeviceInfo
                {
                    Type = InputSourceType.Midi,
                    Index = (int)i,
                    Name = mname,
                    Detail = "USB MIDI Input"
                });
            }
        }

        DevicesChanged?.Invoke(devices);
    }

    private void CloseMidiDevices()
    {
        foreach (var h in _midiHandles)
        {
            try
            {
                NativeWin32.midiInStop(h);
                NativeWin32.midiInClose(h);
            }
            catch { }
        }
        _midiHandles.Clear();
        _midiCallbacks.Clear();
    }

    private void InstallKeyboardHook()
    {
        _kbProc = KeyboardHookCallback;
        using var curProcess = Process.GetCurrentProcess();
        using var curModule = curProcess.MainModule;
        IntPtr hMod = NativeWin32.GetModuleHandle(curModule?.ModuleName);
        _kbHookHandle = NativeWin32.SetWindowsHookEx(NativeWin32.WH_KEYBOARD_LL, _kbProc, hMod, 0);
    }

    private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var hookStruct = Marshal.PtrToStructure<NativeWin32.KBDLLHOOKSTRUCT>(lParam);
            bool isInjected = (hookStruct.flags & NativeWin32.LLKHF_INJECTED) != 0;

            if (!isInjected)
            {
                int msg = wParam.ToInt32();
                bool isDown = msg is NativeWin32.WM_KEYDOWN or NativeWin32.WM_SYSKEYDOWN;
                bool isUp = msg is NativeWin32.WM_KEYUP or NativeWin32.WM_SYSKEYUP;
                int vk = (int)hookStruct.vkCode;

                // Emergency stop: Ctrl + Shift + F12
                if (isDown && vk == 0x7B)
                {
                    bool ctrl = (NativeWin32.GetAsyncKeyState(0x11) & 0x8000) != 0;
                    bool shift = (NativeWin32.GetAsyncKeyState(0x10) & 0x8000) != 0;
                    if (ctrl && shift)
                    {
                        RemappingEnabled = false;
                        EmergencyStopped?.Invoke();
                        return NativeWin32.CallNextHookEx(_kbHookHandle, nCode, wParam, lParam);
                    }
                }

                // Capture mode
                if (_captureMode != CaptureMode.None)
                {
                    if (isDown)
                    {
                        if (_captureMode == CaptureMode.TargetKey)
                        {
                            _captureMode = CaptureMode.None;
                            TargetKeyCaptured?.Invoke(vk, NativeWin32.GetVkDisplayName(vk));
                            return (IntPtr)1;
                        }
                        if (_captureMode == CaptureMode.Source)
                        {
                            _captureMode = CaptureMode.None;
                            var tok = new InputToken
                            {
                                SourceType = InputSourceType.Keyboard,
                                DeviceIndex = 0,
                                Code = vk,
                                DisplayName = $"KB: {NativeWin32.GetVkDisplayName(vk)}"
                            };
                            SourceCaptured?.Invoke(tok);
                            return (IntPtr)1;
                        }
                    }
                    return NativeWin32.CallNextHookEx(_kbHookHandle, nCode, wParam, lParam);
                }

                // Normal remapping
                if (isDown || isUp)
                {
                    var token = new InputToken
                    {
                        SourceType = InputSourceType.Keyboard,
                        DeviceIndex = 0,
                        Code = vk,
                        DisplayName = $"KB: {NativeWin32.GetVkDisplayName(vk)}"
                    };

                    bool shouldSuppress = HandleTokenTransition(token, isDown);
                    if (shouldSuppress && _suppressOriginalKey)
                        return (IntPtr)1;
                }
            }
        }

        return NativeWin32.CallNextHookEx(_kbHookHandle, nCode, wParam, lParam);
    }

    private void OnMidiMessage(int deviceIdx, int wMsg, IntPtr dwParam1)
    {
        if (wMsg != NativeWin32.MIM_DATA) return;

        int msg = dwParam1.ToInt32();
        int status = msg & 0xFF;
        int note = (msg >> 8) & 0xFF;
        int velocity = (msg >> 16) & 0xFF;

        int cmd = status & 0xF0;
        bool isNoteOn = cmd == 0x90 && velocity > 0;
        bool isNoteOff = cmd == 0x80 || (cmd == 0x90 && velocity == 0);

        if (!isNoteOn && !isNoteOff) return;

        var token = new InputToken
        {
            SourceType = InputSourceType.Midi,
            DeviceIndex = deviceIdx,
            Code = note,
            DisplayName = $"MIDI #{deviceIdx + 1}: {GetMidiDrumName(note)} (#{note})"
        };

        if (isNoteOn)
        {
            if (_captureMode == CaptureMode.Source)
            {
                _captureMode = CaptureMode.None;
                SourceCaptured?.Invoke(token);
                return;
            }

            HandleTokenTransition(token, true);

            // E-drums often send instant Note-On with no sustained Note-Off, so schedule a clean 35ms release
            Task.Delay(35).ContinueWith(_ => HandleTokenTransition(token, false));
        }
        else if (isNoteOff)
        {
            HandleTokenTransition(token, false);
        }
    }

    private void PollLoop()
    {
        while (_running)
        {
            // Periodically check foreground window (~every 120ms)
            var now = DateTime.UtcNow;
            if ((now - _lastFocusCheckUtc).TotalMilliseconds >= 120)
            {
                _lastFocusCheckUtc = now;
                bool focused = NativeWin32.IsProcessFocused(_targetProcessName);
                if (focused != _lastGameFocused)
                {
                    _lastGameFocused = focused;
                    GameFocusChanged?.Invoke(focused);
                    if (!IsEffectivelyActive())
                        ReleaseAllHeldTargetKeys();
                }
            }

            var currentPollTokens = new HashSet<InputToken>();
            PollXInput(currentPollTokens);
            PollDirectJoy(currentPollTokens);

            // Diff non-keyboard, non-MIDI tokens against _pressedTokens
            List<InputToken> newlyPressed = new();
            List<InputToken> newlyReleased = new();

            lock (_stateLock)
            {
                foreach (var t in currentPollTokens)
                {
                    if (!_pressedTokens.Contains(t))
                        newlyPressed.Add(t);
                }

                foreach (var existing in _pressedTokens)
                {
                    if (existing.SourceType is InputSourceType.XInput or InputSourceType.DirectJoy
                        && !currentPollTokens.Contains(existing))
                    {
                        newlyReleased.Add(existing);
                    }
                }
            }

            foreach (var rel in newlyReleased)
                HandleTokenTransition(rel, false);

            foreach (var prs in newlyPressed)
            {
                if (_captureMode == CaptureMode.Source && !_captureIgnoreUntilRelease)
                {
                    _captureMode = CaptureMode.None;
                    _captureIgnoreUntilRelease = true;
                    SourceCaptured?.Invoke(prs);
                    // Still track it in _pressedTokens so we don't re-trigger
                    lock (_stateLock) { _pressedTokens.Add(prs); }
                    continue;
                }

                HandleTokenTransition(prs, true);
            }

            Thread.Sleep(2);
        }
    }

    private void PollXInput(HashSet<InputToken> active)
    {
        for (uint i = 0; i < 4; i++)
        {
            if (NativeWin32.XInputGetState(i, out var state) != 0) continue;
            var g = state.Gamepad;

            void AddBtn(ushort mask, int code, string label)
            {
                if ((g.wButtons & mask) != 0)
                {
                    active.Add(new InputToken
                    {
                        SourceType = InputSourceType.XInput,
                        DeviceIndex = (int)i,
                        Code = code,
                        DisplayName = $"XInput #{i + 1}: {label}"
                    });
                }
            }

            AddBtn(0x0001, 1, "D-Up");
            AddBtn(0x0002, 2, "D-Down");
            AddBtn(0x0004, 3, "D-Left");
            AddBtn(0x0008, 4, "D-Right");
            AddBtn(0x0010, 5, "Start");
            AddBtn(0x0020, 6, "Back");
            AddBtn(0x0040, 7, "L3");
            AddBtn(0x0080, 8, "R3");
            AddBtn(0x0100, 9, "LB");
            AddBtn(0x0200, 10, "RB");
            AddBtn(0x1000, 11, "A");
            AddBtn(0x2000, 12, "B");
            AddBtn(0x4000, 13, "X");
            AddBtn(0x8000, 14, "Y");

            if (g.bLeftTrigger > 80)
                active.Add(new InputToken { SourceType = InputSourceType.XInput, DeviceIndex = (int)i, Code = 15, DisplayName = $"XInput #{i + 1}: LT" });
            if (g.bRightTrigger > 80)
                active.Add(new InputToken { SourceType = InputSourceType.XInput, DeviceIndex = (int)i, Code = 16, DisplayName = $"XInput #{i + 1}: RT" });

            const short stickThresh = 18000;
            if (g.sThumbLY > stickThresh)
                active.Add(new InputToken { SourceType = InputSourceType.XInput, DeviceIndex = (int)i, Code = 17, DisplayName = $"XInput #{i + 1}: LS Up" });
            if (g.sThumbLY < -stickThresh)
                active.Add(new InputToken { SourceType = InputSourceType.XInput, DeviceIndex = (int)i, Code = 18, DisplayName = $"XInput #{i + 1}: LS Down" });
            if (g.sThumbLX < -stickThresh)
                active.Add(new InputToken { SourceType = InputSourceType.XInput, DeviceIndex = (int)i, Code = 19, DisplayName = $"XInput #{i + 1}: LS Left" });
            if (g.sThumbLX > stickThresh)
                active.Add(new InputToken { SourceType = InputSourceType.XInput, DeviceIndex = (int)i, Code = 20, DisplayName = $"XInput #{i + 1}: LS Right" });
            if (g.sThumbRY > stickThresh)
                active.Add(new InputToken { SourceType = InputSourceType.XInput, DeviceIndex = (int)i, Code = 21, DisplayName = $"XInput #{i + 1}: RS Up" });
            if (g.sThumbRY < -stickThresh)
                active.Add(new InputToken { SourceType = InputSourceType.XInput, DeviceIndex = (int)i, Code = 22, DisplayName = $"XInput #{i + 1}: RS Down" });
        }
    }

    private void PollDirectJoy(HashSet<InputToken> active)
    {
        int[] indices;
        lock (_joyCaps)
        {
            if (_joyCaps.Count == 0) return;
            indices = _joyCaps.Keys.ToArray();
        }

        foreach (int idx in indices)
        {
            var info = new NativeWin32.JOYINFOEX
            {
                dwSize = (uint)Marshal.SizeOf<NativeWin32.JOYINFOEX>(),
                dwFlags = NativeWin32.JOY_RETURNALL
            };

            if (NativeWin32.joyGetPosEx((uint)idx, ref info) != 0)
                continue;

            int btnCount = 32;
            lock (_joyCaps)
            {
                if (_joyCaps.TryGetValue(idx, out var caps) && caps.wNumButtons > 0)
                    btnCount = Math.Min((int)caps.wNumButtons, 32);
            }

            for (int b = 0; b < btnCount; b++)
            {
                if ((info.dwButtons & (1u << b)) != 0)
                {
                    active.Add(new InputToken
                    {
                        SourceType = InputSourceType.DirectJoy,
                        DeviceIndex = idx,
                        Code = b + 1,
                        DisplayName = $"Joy #{idx + 1}: Btn {b + 1}"
                    });
                }
            }

            // POV Hat
            if (info.dwPOV != NativeWin32.JOY_POVCENTERED && info.dwPOV < 36000)
            {
                if (info.dwPOV >= 31500 || info.dwPOV <= 4500)
                    active.Add(new InputToken { SourceType = InputSourceType.DirectJoy, DeviceIndex = idx, Code = 101, DisplayName = $"Joy #{idx + 1}: POV Up" });
                if (info.dwPOV is >= 4500 and <= 13500)
                    active.Add(new InputToken { SourceType = InputSourceType.DirectJoy, DeviceIndex = idx, Code = 102, DisplayName = $"Joy #{idx + 1}: POV Right" });
                if (info.dwPOV is >= 13500 and <= 22500)
                    active.Add(new InputToken { SourceType = InputSourceType.DirectJoy, DeviceIndex = idx, Code = 103, DisplayName = $"Joy #{idx + 1}: POV Down" });
                if (info.dwPOV is >= 22500 and <= 31500)
                    active.Add(new InputToken { SourceType = InputSourceType.DirectJoy, DeviceIndex = idx, Code = 104, DisplayName = $"Joy #{idx + 1}: POV Left" });
            }
        }
    }

    private bool HandleTokenTransition(InputToken token, bool isDown)
    {
        bool mapped = false;
        bool active = IsEffectivelyActive();

        List<int>? targetVksToPress = null;
        List<int>? targetVksToRelease = null;

        lock (_stateLock)
        {
            if (isDown)
            {
                if (!_pressedTokens.Add(token))
                    return active && _activeLookup.ContainsKey(token);
            }
            else
            {
                if (!_pressedTokens.Remove(token))
                    return false;
            }

            if (isDown)
                LastActivityChanged?.Invoke(token.DisplayName);

            if (_activeLookup.TryGetValue(token, out var entries) && entries.Count > 0)
            {
                mapped = true;
                if (active)
                {
                    foreach (var entry in entries)
                    {
                        int vk = entry.TargetKeyVk;
                        if (vk <= 0) continue;

                        if (isDown)
                        {
                            _heldTargetVkCounts.TryGetValue(vk, out int count);
                            _heldTargetVkCounts[vk] = count + 1;
                            if (count == 0)
                            {
                                targetVksToPress ??= new List<int>();
                                targetVksToPress.Add(vk);
                            }
                        }
                        else
                        {
                            if (_heldTargetVkCounts.TryGetValue(vk, out int count) && count > 0)
                            {
                                count--;
                                if (count == 0)
                                {
                                    _heldTargetVkCounts.Remove(vk);
                                    targetVksToRelease ??= new List<int>();
                                    targetVksToRelease.Add(vk);
                                }
                                else
                                {
                                    _heldTargetVkCounts[vk] = count;
                                }
                            }
                        }
                    }
                }
            }

            PressedTokensUpdated?.Invoke(_pressedTokens.ToArray());
        }

        if (targetVksToPress is not null)
        {
            foreach (int vk in targetVksToPress)
                NativeWin32.SendKey(vk, true);
        }

        if (targetVksToRelease is not null)
        {
            foreach (int vk in targetVksToRelease)
                NativeWin32.SendKey(vk, false);
        }

        return mapped && active;
    }

    private bool IsEffectivelyActive()
    {
        if (!_remappingEnabled) return false;
        if (_onlyWhenGameFocused && !_lastGameFocused) return false;
        return true;
    }

    private void ReleaseAllHeldTargetKeys()
    {
        int[] vks;
        lock (_stateLock)
        {
            if (_heldTargetVkCounts.Count == 0) return;
            vks = _heldTargetVkCounts.Keys.ToArray();
            _heldTargetVkCounts.Clear();
        }

        foreach (int vk in vks)
            NativeWin32.SendKey(vk, false);
    }

    private static string GetMidiDrumName(int note) => note switch
    {
        35 or 36 => "Kick",
        38 or 40 => "Snare",
        42 or 44 or 46 => "Hi-Hat",
        48 or 50 => "Hi Tom",
        45 or 47 => "Mid Tom",
        41 or 43 => "Floor Tom",
        49 or 57 => "Crash",
        51 or 53 or 59 => "Ride",
        _ => "Pad"
    };

    public void Dispose()
    {
        _running = false;
        ReleaseAllHeldTargetKeys();
        CloseMidiDevices();
        if (_kbHookHandle != IntPtr.Zero)
        {
            NativeWin32.UnhookWindowsHookEx(_kbHookHandle);
            _kbHookHandle = IntPtr.Zero;
        }
    }
}

using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using StageTourRemapper.Models;
using StageTourRemapper.Services;

namespace StageTourRemapper;

public partial class MainWindow : Window
{
    private AppConfig _config = null!;
    private MappingProfile? _currentProfile;
    private readonly ObservableCollection<MappingEntry> _visibleEntries = new();
    private readonly InputEngine _engine = new();

    private MappingEntry? _listeningEntry;
    private bool _wizardActive;
    private int _wizardIndex;

    public MainWindow()
    {
        InitializeComponent();

        _config = ProfileStorage.Load();
        MappingsList.ItemsSource = _visibleEntries;

        OnlyWhenFocusedCheck.IsChecked = _config.OnlyWhenGameFocused;
        SuppressOriginalCheck.IsChecked = _config.SuppressOriginalKey;
        TargetProcessBox.Text = _config.TargetProcessName;

        PopulateProfilesCombo();

        _engine.OnlyWhenGameFocused = _config.OnlyWhenGameFocused;
        _engine.SuppressOriginalKey = _config.SuppressOriginalKey;
        _engine.TargetProcessName = _config.TargetProcessName;

        _engine.DevicesChanged += OnDevicesChanged;
        _engine.LastActivityChanged += OnLastActivityChanged;
        _engine.GameFocusChanged += OnGameFocusChanged;
        _engine.EmergencyStopped += OnEmergencyStopped;
        _engine.SourceCaptured += OnSourceCaptured;
        _engine.TargetKeyCaptured += OnTargetKeyCaptured;
        _engine.PressedTokensUpdated += OnPressedTokensUpdated;

        _engine.Start();
        SyncEngineMappings();
    }

    private void PopulateProfilesCombo()
    {
        ProfileCombo.ItemsSource = _config.Profiles.Select(p => p.Name).ToList();
        var selected = _config.Profiles.FirstOrDefault(p => p.Name == _config.SelectedProfileName)
                       ?? _config.Profiles.First();
        ProfileCombo.SelectedItem = selected.Name;
        LoadProfile(selected);
    }

    private void LoadProfile(MappingProfile profile)
    {
        CancelAllListening();
        _currentProfile = profile;
        _config.SelectedProfileName = profile.Name;
        _visibleEntries.Clear();
        foreach (var e in profile.Entries)
            _visibleEntries.Add(e);
        SyncEngineMappings();
    }

    private void SyncEngineMappings()
    {
        _engine.UpdateMappings(_visibleEntries);
    }

    private void SaveConfig()
    {
        if (_currentProfile is not null)
            _currentProfile.Entries = _visibleEntries.ToList();
        ProfileStorage.Save(_config);
        SyncEngineMappings();
    }

    // --- Engine Event Handlers ---
    private void OnDevicesChanged(IReadOnlyList<ConnectedDeviceInfo> devices)
    {
        Dispatcher.InvokeAsync(() => DevicesList.ItemsSource = devices);
    }

    private void OnLastActivityChanged(string display)
    {
        Dispatcher.InvokeAsync(() => LastInputText.Text = display);
    }

    private void OnGameFocusChanged(bool focused)
    {
        Dispatcher.InvokeAsync(() =>
        {
            FocusDot.Fill = focused ? new SolidColorBrush(Color.FromRgb(34, 197, 94)) : new SolidColorBrush(Color.FromRgb(100, 116, 139));
            FocusText.Text = focused
                ? $"{_config.TargetProcessName}.exe: Focused"
                : $"{_config.TargetProcessName}.exe: Not Focused";
        });
    }

    private void OnEmergencyStopped()
    {
        Dispatcher.InvokeAsync(() =>
        {
            EnableToggle.IsChecked = false;
            StatusText.Text = "Emergency stop triggered (Ctrl+Shift+F12). Remapping disabled.";
        });
    }

    private void OnPressedTokensUpdated(IReadOnlyCollection<InputToken> pressed)
    {
        Dispatcher.InvokeAsync(() =>
        {
            var set = pressed.ToHashSet();
            foreach (var entry in _visibleEntries)
                entry.IsPressed = entry.Source is not null && set.Contains(entry.Source);
        });
    }

    private void OnSourceCaptured(InputToken token)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (_listeningEntry is null) return;

            // In wizard mode, pressing Escape skips the current step
            if (_wizardActive && token.SourceType == InputSourceType.Keyboard && token.Code == 0x1B)
            {
                _listeningEntry.IsListeningSource = false;
                AdvanceWizard();
                return;
            }

            _listeningEntry.Source = token;
            _listeningEntry.IsListeningSource = false;
            StatusText.Text = $"Bound '{_listeningEntry.ActionName}' → {token.DisplayName}";
            SaveConfig();

            if (_wizardActive)
            {
                AdvanceWizard();
            }
            else
            {
                _listeningEntry = null;
            }
        });
    }

    private void OnTargetKeyCaptured(int vk, string display)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (_listeningEntry is null) return;
            _listeningEntry.TargetKeyVk = vk;
            _listeningEntry.TargetKeyDisplay = display;
            _listeningEntry.IsListeningTarget = false;
            StatusText.Text = $"Target key for '{_listeningEntry.ActionName}' set to {display}";
            _listeningEntry = null;
            SaveConfig();
        });
    }

    // --- UI Event Handlers ---
    private void EnableToggle_Click(object sender, RoutedEventArgs e)
    {
        CancelAllListening();
        bool enabled = EnableToggle.IsChecked == true;
        _engine.RemappingEnabled = enabled;
        StatusText.Text = enabled
            ? "Remapping ACTIVE. Switch to Stage Tour to play!"
            : "Remapping paused.";
    }

    private void ProfileCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ProfileCombo.SelectedItem is not string name) return;
        var profile = _config.Profiles.FirstOrDefault(p => p.Name == name);
        if (profile is not null && profile != _currentProfile)
        {
            LoadProfile(profile);
            SaveConfig();
        }
    }

    private void BindSource_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: MappingEntry entry }) return;
        CancelAllListening();

        _listeningEntry = entry;
        entry.IsListeningSource = true;
        _engine.BeginCapture(CaptureMode.Source);
        StatusText.Text = $"Listening for ANY input (Keyboard / Gamepad / Guitar / Drums / MIDI) for '{entry.ActionName}'...";
    }

    private void ClearSource_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: MappingEntry entry }) return;
        CancelAllListening();
        entry.Source = null;
        SaveConfig();
        StatusText.Text = $"Cleared binding for '{entry.ActionName}'.";
    }

    private void BindTarget_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: MappingEntry entry }) return;
        CancelAllListening();

        _listeningEntry = entry;
        entry.IsListeningTarget = true;
        _engine.BeginCapture(CaptureMode.TargetKey);
        StatusText.Text = $"Press the keyboard key that Stage Tour expects for '{entry.ActionName}'...";
    }

    private void AddAction_Click(object sender, RoutedEventArgs e)
    {
        CancelAllListening();
        var entry = new MappingEntry
        {
            ActionName = "New Action",
            TargetKeyVk = 0x20,
            TargetKeyDisplay = "Space"
        };
        _visibleEntries.Add(entry);
        SaveConfig();
    }

    private void RemoveAction_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: MappingEntry entry }) return;
        CancelAllListening();
        _visibleEntries.Remove(entry);
        SaveConfig();
    }

    private void ActionName_LostFocus(object sender, RoutedEventArgs e) => SaveConfig();

    private void RefreshDevices_Click(object sender, RoutedEventArgs e)
    {
        _engine.RefreshDevices();
        StatusText.Text = "Device list refreshed.";
    }

    private void OptionCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        _config.OnlyWhenGameFocused = OnlyWhenFocusedCheck.IsChecked == true;
        _config.SuppressOriginalKey = SuppressOriginalCheck.IsChecked == true;
        _engine.OnlyWhenGameFocused = _config.OnlyWhenGameFocused;
        _engine.SuppressOriginalKey = _config.SuppressOriginalKey;
        SaveConfig();
    }

    private void TargetProcessBox_LostFocus(object sender, RoutedEventArgs e)
    {
        _config.TargetProcessName = TargetProcessBox.Text.Trim();
        _engine.TargetProcessName = _config.TargetProcessName;
        SaveConfig();
    }

    private void ResetDefaults_Click(object sender, RoutedEventArgs e)
    {
        CancelAllListening();
        _config = ProfileStorage.CreateDefaultConfig();
        OnlyWhenFocusedCheck.IsChecked = _config.OnlyWhenGameFocused;
        SuppressOriginalCheck.IsChecked = _config.SuppressOriginalKey;
        TargetProcessBox.Text = _config.TargetProcessName;
        PopulateProfilesCombo();
        SaveConfig();
        StatusText.Text = "Profiles reset to defaults.";
    }

    // --- Auto-Bind Wizard ---
    private void WizardButton_Click(object sender, RoutedEventArgs e)
    {
        if (_visibleEntries.Count == 0) return;
        CancelAllListening();

        _wizardActive = true;
        _wizardIndex = -1;
        WizardBanner.Visibility = Visibility.Visible;
        AdvanceWizard();
    }

    private void AdvanceWizard()
    {
        _wizardIndex++;
        if (_wizardIndex >= _visibleEntries.Count)
        {
            _wizardActive = false;
            _listeningEntry = null;
            WizardBanner.Visibility = Visibility.Collapsed;
            _engine.CancelCapture();
            StatusText.Text = "Auto-Bind Wizard complete! Toggle 'REMAPPING: ACTIVE' when ready to play.";
            return;
        }

        var entry = _visibleEntries[_wizardIndex];
        _listeningEntry = entry;
        entry.IsListeningSource = true;
        WizardPromptText.Text = $"Press button on Keyboard / Gamepad / Guitar / Drums for: {entry.ActionName}";
        WizardSubText.Text = $"Step {_wizardIndex + 1} of {_visibleEntries.Count}  •  Press Esc or click Skip to leave unchanged";
        _engine.BeginCapture(CaptureMode.Source);
    }

    private void WizardSkip_Click(object sender, RoutedEventArgs e)
    {
        if (_listeningEntry is not null)
            _listeningEntry.IsListeningSource = false;
        AdvanceWizard();
    }

    private void WizardCancel_Click(object sender, RoutedEventArgs e)
    {
        CancelAllListening();
        StatusText.Text = "Auto-Bind Wizard cancelled.";
    }

    private void CancelAllListening()
    {
        _wizardActive = false;
        WizardBanner.Visibility = Visibility.Collapsed;
        _engine.CancelCapture();
        if (_listeningEntry is not null)
        {
            _listeningEntry.IsListeningSource = false;
            _listeningEntry.IsListeningTarget = false;
            _listeningEntry = null;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _engine.Dispose();
        base.OnClosed(e);
    }
}

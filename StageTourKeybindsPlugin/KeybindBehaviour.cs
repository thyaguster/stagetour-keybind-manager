using System;
using System.Collections.Generic;
using RebirthClient.Common.Input.Actions;
using GameInputManager = RebirthClient.Common.Input.InputManager;
using UnityEngine;
using UnityEngine.InputSystem;

namespace StageTourKeybinds
{
    public class KeybindBehaviour : MonoBehaviour
    {
        private static readonly string[] MapTabs =
        {
            "FiveFretGuitar",
            "FourLaneDrums",
            "FiveLaneGamepad",
            "FourLaneGamepad",
            "Vocals",
            "Menu",
            "Lane Colors"
        };

        private static readonly string[] TabLabels =
        {
            "5-Fret Guitar",
            "4-Lane Drums",
            "5-Lane Pad",
            "4-Lane Pad",
            "Vocals",
            "Menu",
            "Experimental"
        };

        private const int RowsPerPage = 11;

        private bool _showMenu;
        private int _selectedPlayer;
        private int _selectedTab;
        private int _page;
        private bool _onlyActiveScheme = true;
        private string _status = "";
        private string _lastError = "";
        private bool _loggedError;
        private Texture2D _bgTex;
        private Texture2D _rowTex;
        private readonly Texture2D[] _swatchTex = new Texture2D[6];
        private readonly Dictionary<string, Texture2D> _badgeTexCache = new();

        private InputActionRebindingExtensions.RebindingOperation _activeRebind;
        private InputAction _rebindingAction;
        private bool _rebindingWasEnabled;
        private int _rebindingBindingIndex = -1;
        private string _rebindingLabel = "";

        private Rect _windowRect = new Rect(40, 30, 860, 560);

        public KeybindBehaviour(IntPtr ptr) : base(ptr) { }

        private void Update()
        {
            var mgr = Plugin.ActiveInputManager;
            if (mgr != null && mgr._playerInputs != null)
            {
                var players = mgr._playerInputs;
                for (int i = 0; i < players.Length; i++)
                    Plugin.ApplySavedOverridesIfNeeded(players[i]?.Item1);
            }

            var kb = Keyboard.current;
            if (kb == null) return;

            if (_activeRebind == null && IsMenuKeyPressed(kb, Plugin.CfgMenuKey.Value))
            {
                _showMenu = !_showMenu;
                if (_showMenu)
                {
                    _status = "";
                    _lastError = "";
                    _loggedError = false;
                }
            }
        }

        private static bool IsMenuKeyPressed(Keyboard kb, string keyName)
        {
            return (keyName ?? "F9").ToUpperInvariant() switch
            {
                "F6" => kb.f6Key.wasPressedThisFrame,
                "F7" => kb.f7Key.wasPressedThisFrame,
                "F8" => kb.f8Key.wasPressedThisFrame,
                "F10" => kb.f10Key.wasPressedThisFrame,
                "F11" => kb.f11Key.wasPressedThisFrame,
                _ => kb.f9Key.wasPressedThisFrame
            };
        }

        private void OnGUI()
        {
            if (!_showMenu) return;

            EnsureTextures();
            GUI.DrawTexture(_windowRect, _bgTex);
            GUI.backgroundColor = new Color(0.10f, 0.12f, 0.16f, 1f);
            GUI.Box(_windowRect, $"Stage Tour Keybind Manager ({Plugin.CfgMenuKey.Value} to close)");

            try
            {
                DrawContents(_windowRect);
            }
            catch (Exception ex)
            {
                _lastError = ex.Message;
                if (!_loggedError)
                {
                    _loggedError = true;
                    Plugin.Log.LogError($"Keybind UI error: {ex}");
                }
                GUI.Label(new Rect(_windowRect.x + 16, _windowRect.y + 40, _windowRect.width - 32, 80),
                    $"UI Error: {_lastError}");
            }
        }

        private void DrawContents(Rect r)
        {
            float x = r.x + 14;
            float y = r.y + 30;
            float w = r.width - 28;

            if (GUI.Button(new Rect(r.x + r.width - 74, r.y + 4, 60, 22), "Close"))
            {
                CancelActiveRebind();
                _showMenu = false;
                return;
            }

            var mgr = Plugin.ActiveInputManager;
            if (mgr == null || mgr._playerInputs == null)
            {
                GUI.Label(new Rect(x, y + 10, w, 26),
                    "InputManager is not initialized yet. Wait until the Main Menu loads.");
                return;
            }

            var players = mgr._playerInputs;

            // Player selector row
            GUI.Label(new Rect(x, y + 3, 52, 24), "Player:");
            float px = x + 54;
            float pw = (w - 54) / Math.Max(1, players.Length) - 4;
            for (int i = 0; i < players.Length; i++)
            {
                var p = players[i]?.Item1;
                string devName = p?.Device != null ? p.Device.displayName : "No Device";
                string label = $"P{i + 1}: {devName}";
                bool selected = _selectedPlayer == i;
                GUI.backgroundColor = selected ? new Color(0.22f, 0.50f, 0.92f, 1f) : new Color(0.20f, 0.23f, 0.28f, 1f);
                if (GUI.Button(new Rect(px + i * (pw + 4), y, pw, 26), label))
                {
                    _selectedPlayer = i;
                    _page = 0;
                }
            }
            y += 34;

            if (_selectedPlayer >= players.Length) _selectedPlayer = 0;
            var currentPlayer = players[_selectedPlayer]?.Item1;

            if (currentPlayer == null || currentPlayer._actions == null || currentPlayer._actions.Asset == null)
            {
                GUI.backgroundColor = new Color(0.10f, 0.12f, 0.16f, 0.96f);
                GUI.Label(new Rect(x, y + 10, w, 26), "Selected player has no active InputActionAsset.");
                return;
            }

            var actions = currentPlayer._actions;
            string activeScheme = mgr.GetPlayerInputScheme(currentPlayer.PlayerIndex) ?? "";

            // Scheme & Profile bar
            GUI.backgroundColor = new Color(0.20f, 0.23f, 0.28f, 1f);
            GUI.Label(new Rect(x, y + 3, 210, 22),
                $"Scheme: {(string.IsNullOrEmpty(activeScheme) ? "All" : activeScheme)}");

            string filterLabel = _onlyActiveScheme ? "Filter: Active Scheme" : "Filter: All Schemes";
            if (GUI.Button(new Rect(x + 215, y, 165, 24), filterLabel))
            {
                _onlyActiveScheme = !_onlyActiveScheme;
                _page = 0;
            }

            // Profile switcher (Default, Profile2, Profile3)
            var profs = new[] { "Default", "Profile2", "Profile3" };
            for (int p = 0; p < profs.Length; p++)
            {
                bool activeProf = string.Equals(Plugin.CfgActiveProfile.Value, profs[p], StringComparison.OrdinalIgnoreCase);
                GUI.backgroundColor = activeProf ? new Color(0.16f, 0.48f, 0.30f, 1f) : new Color(0.20f, 0.23f, 0.28f, 1f);
                if (GUI.Button(new Rect(x + 390 + p * 84, y, 80, 24), profs[p]))
                {
                    Plugin.SwitchProfile(profs[p], currentPlayer);
                    _status = $"Switched to keybind profile '{profs[p]}'.";
                }
            }

            GUI.backgroundColor = new Color(0.45f, 0.18f, 0.18f, 1f);
            if (_selectedTab == MapTabs.Length - 1)
            {
                if (GUI.Button(new Rect(x + w - 134, y, 134, 24), "Reset All Colors"))
                    ResetAllLaneColors();
            }
            else
            {
                if (GUI.Button(new Rect(x + w - 134, y, 134, 24), "Reset Current Map"))
                    ResetCurrentMap(currentPlayer, actions);
            }

            y += 30;

            // ActionMap tabs
            float tw = w / TabLabels.Length - 4;
            for (int i = 0; i < TabLabels.Length; i++)
            {
                bool selected = _selectedTab == i;
                GUI.backgroundColor = selected ? new Color(0.22f, 0.50f, 0.92f, 1f) : new Color(0.20f, 0.23f, 0.28f, 1f);
                if (GUI.Button(new Rect(x + i * (tw + 4), y, tw, 26), TabLabels[i]))
                {
                    _selectedTab = i;
                    _page = 0;
                }
            }

            y += 34;

            // Status / listening banner
            GUI.backgroundColor = new Color(0.10f, 0.12f, 0.16f, 0.96f);
            if (_activeRebind != null)
            {
                GUI.color = new Color(1f, 0.85f, 0.35f);
                GUI.Label(new Rect(x, y, w, 24),
                    $"LISTENING: Press any button/key/pad/fret for '{_rebindingLabel}' (Esc to cancel)...");
                GUI.color = Color.white;
            }
            else if (!string.IsNullOrEmpty(_status))
            {
                GUI.color = new Color(0.55f, 0.9f, 1f);
                GUI.Label(new Rect(x, y, w, 24), _status);
                GUI.color = Color.white;
            }
            y += 26;

            if (_selectedTab == MapTabs.Length - 1)
            {
                DrawLaneColorsTab(x, y, w, r);
                DrawFooter(x, w, r, 1, 1, 6);
                return;
            }

            // Collect rows for selected map
            var map = actions.Asset.FindActionMap(MapTabs[_selectedTab], false);
            if (map == null)
            {
                GUI.Label(new Rect(x, y, w, 26), $"ActionMap '{MapTabs[_selectedTab]}' not found.");
                return;
            }

            var rows = new List<(InputAction act, int bindIdx, string label, string path, string groups, bool hasOverride)>();
            var seenLabels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var mapActions = map.actions;
            string schemePrefix = string.IsNullOrEmpty(activeScheme) ? "" : activeScheme.Split('.')[0];

            for (int a = 0; a < mapActions.Count; a++)
            {
                var act = mapActions[a];
                var bindings = act.bindings;
                for (int b = 0; b < bindings.Count; b++)
                {
                    var binding = bindings[b];
                    if (binding.isComposite) continue;

                    string groups = binding.groups ?? "";
                    if (_onlyActiveScheme && !string.IsNullOrEmpty(activeScheme) && !string.IsNullOrEmpty(groups))
                    {
                        bool exact = groups.IndexOf(activeScheme, StringComparison.OrdinalIgnoreCase) >= 0;
                        bool kbDefault = string.Equals(activeScheme, "Keyboard.Default", StringComparison.OrdinalIgnoreCase)
                            && groups.IndexOf("Keyboard.1-Default", StringComparison.OrdinalIgnoreCase) >= 0;
                        bool familyDot = !exact && !kbDefault
                            && !string.Equals(schemePrefix, "Keyboard", StringComparison.OrdinalIgnoreCase)
                            && !string.IsNullOrEmpty(schemePrefix)
                            && groups.IndexOf(schemePrefix + ".", StringComparison.OrdinalIgnoreCase) >= 0;

                        if (!exact && !kbDefault && !familyDot)
                            continue;
                    }

                    string baseLabel = binding.isPartOfComposite && !string.IsNullOrEmpty(binding.name)
                        ? $"{act.name} ({binding.name})"
                        : act.name;

                    seenLabels.TryGetValue(baseLabel, out int count);
                    seenLabels[baseLabel] = count + 1;
                    string actionLabel = count == 0 ? baseLabel : (count == 1 ? $"{baseLabel} (alternative)" : $"{baseLabel} (alt {count})");

                    string effPath = binding.effectivePath ?? "Unbound";
                    rows.Add((act, b, actionLabel, effPath, groups, binding.hasOverrides));
                }
            }

            int totalPages = Math.Max(1, (rows.Count + RowsPerPage - 1) / RowsPerPage);
            if (_page >= totalPages) _page = totalPages - 1;
            if (_page < 0) _page = 0;

            int start = _page * RowsPerPage;
            int end = Math.Min(rows.Count, start + RowsPerPage);

            for (int idx = start; idx < end; idx++)
            {
                var row = rows[idx];
                var rowRect = new Rect(x, y, w, 30);
                GUI.DrawTexture(rowRect, _rowTex);
                GUI.backgroundColor = new Color(0.16f, 0.19f, 0.24f, 1f);
                GUI.Box(rowRect, "");

                // Colored lane badge if applicable
                if (TryGetActionLaneColor(row.label, out var laneCol))
                {
                    var badgeRect = new Rect(x + 4, y + 3, 198, 24);
                    GUI.DrawTexture(badgeRect, GetBadgeTex("bg_" + row.label, new Color(laneCol.r * 0.45f, laneCol.g * 0.45f, laneCol.b * 0.45f, 0.92f)));
                    GUI.DrawTexture(new Rect(x + 4, y + 3, 5, 24), GetBadgeTex("bar_" + row.label, laneCol));
                    GUI.Label(new Rect(x + 14, y + 5, 186, 22), row.label);
                }
                else
                {
                    GUI.Label(new Rect(x + 10, y + 5, 192, 22), row.label);
                }

                string cleanInput = FormatControlPath(row.path);
                string schemeTag = (!_onlyActiveScheme && !string.IsNullOrEmpty(row.groups)) ? $"  [{row.groups}]" : "";
                GUI.Label(new Rect(x + 214, y + 5, w - 385, 22), $"{cleanInput}{schemeTag}");

                bool isThisRebinding = _activeRebind != null
                    && _rebindingAction == row.act
                    && _rebindingBindingIndex == row.bindIdx;

                GUI.enabled = _activeRebind == null;
                GUI.backgroundColor = isThisRebinding
                    ? new Color(0.75f, 0.45f, 0.10f, 1f)
                    : new Color(0.22f, 0.27f, 0.35f, 1f);

                if (GUI.Button(new Rect(x + w - 162, y + 4, 88, 24), isThisRebinding ? "Listening..." : "Rebind"))
                    StartRebind(currentPlayer, row.act, row.bindIdx, row.label);

                if (row.hasOverride)
                {
                    GUI.backgroundColor = new Color(0.35f, 0.22f, 0.22f, 1f);
                    if (GUI.Button(new Rect(x + w - 68, y + 4, 60, 24), "Reset"))
                    {
                        InputActionRebindingExtensions.RemoveBindingOverride(row.act, row.bindIdx);
                        Plugin.SaveOverrides(currentPlayer);
                        _status = $"Reset '{row.label}' to default.";
                    }
                }
                GUI.enabled = true;

                y += 33;
            }

            // Pagination footer
            DrawFooter(x, w, r, _page, totalPages, rows.Count);
        }

        private void DrawFooter(float x, float w, Rect r, int page, int totalPages, int count)
        {
            float fy = r.y + r.height - 34;
            GUI.backgroundColor = new Color(0.20f, 0.23f, 0.28f, 1f);
            GUI.enabled = page > 0;
            if (GUI.Button(new Rect(x, fy, 80, 24), "< Prev")) _page--;
            GUI.enabled = page < totalPages - 1;
            if (GUI.Button(new Rect(x + 88, fy, 80, 24), "Next >")) _page++;
            GUI.enabled = true;

            GUI.Label(new Rect(x + 180, fy + 3, 180, 22), $"Page {page + 1} / {totalPages}  ({count} items)");

            GUI.backgroundColor = Plugin.CfgSkipIntros.Value
                ? new Color(0.16f, 0.45f, 0.24f, 1f)
                : new Color(0.20f, 0.23f, 0.28f, 1f);
            if (GUI.Button(new Rect(x + w - 256, fy, 124, 24),
                $"Skip Intros: {(Plugin.CfgSkipIntros.Value ? "ON" : "OFF")}"))
            {
                Plugin.CfgSkipIntros.Value = !Plugin.CfgSkipIntros.Value;
            }

            GUI.backgroundColor = Plugin.CfgSkipSplash.Value
                ? new Color(0.16f, 0.45f, 0.24f, 1f)
                : new Color(0.20f, 0.23f, 0.28f, 1f);
            if (GUI.Button(new Rect(x + w - 126, fy, 126, 24),
                $"Skip Splash: {(Plugin.CfgSkipSplash.Value ? "ON" : "OFF")}"))
            {
                Plugin.CfgSkipSplash.Value = !Plugin.CfgSkipSplash.Value;
            }
        }

        private void DrawLaneColorsTab(float x, float y, float w, Rect r)
        {
            var lanes = new (string name, BepInEx.Configuration.ConfigEntry<string> cfg, Color stock)[]
            {
                ("Green (Lane 1)",  Plugin.CfgColorGreen,  new Color(0.15f, 0.80f, 0.25f, 1f)),
                ("Red (Lane 2)",    Plugin.CfgColorRed,    new Color(0.90f, 0.20f, 0.20f, 1f)),
                ("Yellow (Lane 3)", Plugin.CfgColorYellow, new Color(0.95f, 0.85f, 0.15f, 1f)),
                ("Blue (Lane 4)",   Plugin.CfgColorBlue,   new Color(0.20f, 0.50f, 0.95f, 1f)),
                ("Orange (Lane 5)", Plugin.CfgColorOrange, new Color(0.95f, 0.52f, 0.12f, 1f)),
                ("Purple (Open/6)", Plugin.CfgColorPurple, new Color(0.68f, 0.25f, 0.90f, 1f)),
            };

            GUI.color = new Color(1f, 0.78f, 0.35f);
            GUI.Label(new Rect(x, y + 3, 240, 22), "[EXPERIMENTAL] Fret Button Style:");
            GUI.color = Color.white;
            var styles = new (string id, string label)[]
            {
                ("Stock", "Stock"),
                ("RectangularFret", "YARG Rect (Exp)"),
                ("CircularFretTop", "YARG Circ (Exp)"),
                ("AprilFoolsFret", "YARG AF (Exp)")
            };
            for (int s = 0; s < styles.Length; s++)
            {
                bool active = string.Equals(Plugin.CfgFretStyle.Value, styles[s].id, StringComparison.OrdinalIgnoreCase);
                GUI.backgroundColor = active ? new Color(0.22f, 0.50f, 0.92f, 1f) : new Color(0.20f, 0.23f, 0.28f, 1f);
                if (GUI.Button(new Rect(x + 245 + s * 145, y, 139, 26), styles[s].label))
                {
                    Plugin.CfgFretStyle.Value = styles[s].id;
                    _status = $"Fret style set to {styles[s].label} (applies on next song load).";
                }
            }
            y += 34;

            GUI.Label(new Rect(x, y, w, 22), "[EXPERIMENTAL] Lane Colors (applies to highway frets & notes on next song load):");
            y += 24;

            for (int i = 0; i < lanes.Length; i++)
            {
                var lane = lanes[i];
                bool isStock = !HighwayPatches.TryParseHex(lane.cfg.Value, out var col);
                if (isStock) col = lane.stock;

                var rowRect = new Rect(x, y, w, 46);
                GUI.DrawTexture(rowRect, _rowTex);
                GUI.backgroundColor = new Color(0.16f, 0.19f, 0.24f, 1f);
                GUI.Box(rowRect, "");

                // Color swatch
                EnsureSwatch(i, col);
                GUI.DrawTexture(new Rect(x + 10, y + 10, 26, 26), _swatchTex[i]);

                string hexText = isStock ? "Stock" : HighwayPatches.ToHex(col);
                GUI.Label(new Rect(x + 44, y + 12, 175, 22), $"{lane.name}: {hexText}");

                // Preset buttons
                var presets = new (string label, string hex)[]
                {
                    ("Stock", ""),
                    ("Cyan", "#00E5FF"),
                    ("Pink", "#FF40A0"),
                    ("Lime", "#7CFC00"),
                    ("Violet", "#9D4EDD"),
                    ("Gold", "#FFD700"),
                    ("White", "#F8FAFC"),
                    ("Red", "#EF4444"),
                    ("Blue", "#3B82F6"),
                };

                float px = x + 225;
                for (int p = 0; p < presets.Length; p++)
                {
                    GUI.backgroundColor = new Color(0.22f, 0.26f, 0.34f, 1f);
                    if (GUI.Button(new Rect(px + p * 56, y + 10, 52, 26), presets[p].label))
                    {
                        lane.cfg.Value = presets[p].hex;
                        _status = $"Updated {lane.name} to {(string.IsNullOrEmpty(presets[p].hex) ? "Stock" : presets[p].label)} (applies on next song load).";
                    }
                }

                y += 52;
            }
        }

        private void EnsureSwatch(int idx, Color c)
        {
            if (_swatchTex[idx] == null)
            {
                _swatchTex[idx] = new Texture2D(1, 1);
                _swatchTex[idx].hideFlags = HideFlags.HideAndDontSave;
            }
            _swatchTex[idx].SetPixel(0, 0, c);
            _swatchTex[idx].Apply();
        }

        private void ResetAllLaneColors()
        {
            Plugin.CfgColorGreen.Value = "";
            Plugin.CfgColorRed.Value = "";
            Plugin.CfgColorYellow.Value = "";
            Plugin.CfgColorBlue.Value = "";
            Plugin.CfgColorOrange.Value = "";
            Plugin.CfgColorPurple.Value = "";
            _status = "Reset all lane colors to Stock (applies on next song load).";
        }

        private void StartRebind(GameInputManager.PlayerInputs player, InputAction action, int bindingIndex, string label)
        {
            CancelActiveRebind();

            _rebindingAction = action;
            _rebindingBindingIndex = bindingIndex;
            _rebindingLabel = label;
            _rebindingWasEnabled = action.enabled;

            if (_rebindingWasEnabled)
                action.Disable();

            var op = InputActionRebindingExtensions.PerformInteractiveRebinding(action, bindingIndex)
                .WithCancelingThrough("<Keyboard>/escape")
                .WithControlsExcluding("<Mouse>/position")
                .WithControlsExcluding("<Mouse>/delta")
                .WithMagnitudeHavingToBeGreaterThan(0.5f);

            op.OnComplete((Action<InputActionRebindingExtensions.RebindingOperation>)(_ =>
            {
                FinishRebind(player, canceled: false);
            }));

            op.OnCancel((Action<InputActionRebindingExtensions.RebindingOperation>)(_ =>
            {
                FinishRebind(player, canceled: true);
            }));

            _activeRebind = op;
            op.Start();
        }

        private void FinishRebind(GameInputManager.PlayerInputs player, bool canceled)
        {
            var op = _activeRebind;
            var act = _rebindingAction;
            int bindIdx = _rebindingBindingIndex;
            bool wasEnabled = _rebindingWasEnabled;
            string label = _rebindingLabel;

            _activeRebind = null;
            _rebindingAction = null;
            _rebindingBindingIndex = -1;

            try { op?.Dispose(); } catch { }
            if (act != null && wasEnabled)
                act.Enable();

            if (!canceled)
            {
                if (player != null && act != null && bindIdx >= 0 && bindIdx < act.bindings.Count && _selectedTab == 0)
                    MirrorGuitarToMenuIfDefault(player, act, bindIdx);

                Plugin.SaveOverrides(player);
                _status = $"Updated '{label}' and saved.";
            }
            else
            {
                _status = $"Cancelled rebinding '{label}'.";
            }
        }

        private static void MirrorGuitarToMenuIfDefault(GameInputManager.PlayerInputs player, InputAction guitarAct, int guitarBindIdx)
        {
            try
            {
                string menuActName = guitarAct.name switch
                {
                    "Green" => "Green",
                    "Red" => "Red",
                    "Yellow" => "Yellow",
                    "Blue" => "Blue",
                    "Orange" => "Orange",
                    "StrumUp" => "Up",
                    "StrumDown" => "Down",
                    _ => null
                };
                if (menuActName == null) return;

                var gb = guitarAct.bindings[guitarBindIdx];
                string newPath = gb.overridePath;
                if (string.IsNullOrEmpty(newPath)) return;

                string srcGroups = gb.groups ?? "";
                string family = string.IsNullOrEmpty(srcGroups) ? "" : srcGroups.Split('.')[0];

                var menuMap = player._actions?.Asset?.FindActionMap("Menu", false);
                var menuAct = menuMap?.FindAction(menuActName, false);
                if (menuAct == null) return;

                var mBindings = menuAct.bindings;
                for (int i = 0; i < mBindings.Count; i++)
                {
                    var mb = mBindings[i];
                    if (mb.isComposite || mb.hasOverrides) continue;

                    string mg = mb.groups ?? "";
                    bool match = (!string.IsNullOrEmpty(srcGroups) && mg.IndexOf(srcGroups, StringComparison.OrdinalIgnoreCase) >= 0)
                              || (!string.IsNullOrEmpty(family) && mg.IndexOf(family + ".", StringComparison.OrdinalIgnoreCase) >= 0);

                    if (match)
                    {
                        InputActionRebindingExtensions.ApplyBindingOverride(menuAct, i, newPath);
                        break;
                    }
                }
            }
            catch { }
        }

        private void CancelActiveRebind()
        {
            if (_activeRebind != null)
            {
                try { _activeRebind.Cancel(); } catch { }
                FinishRebind(null, canceled: true);
            }
        }

        private Texture2D GetBadgeTex(string key, Color c)
        {
            if (!_badgeTexCache.TryGetValue(key, out var tex) || tex == null)
            {
                tex = new Texture2D(1, 1);
                tex.hideFlags = HideFlags.HideAndDontSave;
                tex.SetPixel(0, 0, c);
                tex.Apply();
                _badgeTexCache[key] = tex;
            }
            return tex;
        }

        private static bool TryGetActionLaneColor(string label, out Color color)
        {
            string l = label.ToLowerInvariant();
            if (l.StartsWith("green") || l.StartsWith("lane1")) { color = new Color(0.15f, 0.80f, 0.25f, 1f); return true; }
            if (l.StartsWith("red") || l.StartsWith("lane2"))   { color = new Color(0.90f, 0.20f, 0.20f, 1f); return true; }
            if (l.StartsWith("yellow") || l.StartsWith("lane3")) { color = new Color(0.95f, 0.82f, 0.15f, 1f); return true; }
            if (l.StartsWith("blue") || l.StartsWith("lane4"))  { color = new Color(0.20f, 0.52f, 0.95f, 1f); return true; }
            if (l.StartsWith("orange") || l.StartsWith("lane5")) { color = new Color(0.95f, 0.50f, 0.12f, 1f); return true; }
            if (l.StartsWith("kick"))                           { color = new Color(0.95f, 0.50f, 0.12f, 1f); return true; }
            color = Color.white;
            return false;
        }

        private static string FormatControlPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "Unbound";

            int slash = path.IndexOf('/');
            string device = "";
            string control = path;
            if (slash > 0 && path.StartsWith("<"))
            {
                int close = path.IndexOf('>');
                if (close > 1 && close < slash)
                    device = path.Substring(1, close - 1);
                control = path.Substring(slash + 1);
            }

            string nice = control switch
            {
                "upArrow" => "Up Arrow",
                "downArrow" => "Down Arrow",
                "leftArrow" => "Left Arrow",
                "rightArrow" => "Right Arrow",
                "leftCtrl" => "Left Ctrl",
                "rightCtrl" => "Right Ctrl",
                "leftShift" => "Left Shift",
                "rightShift" => "Right Shift",
                "leftAlt" => "Left Alt",
                "rightAlt" => "Right Alt",
                "enter" => "Enter",
                "space" => "Space",
                "backspace" => "Backspace",
                "pageDown" => "Page Down",
                "pageUp" => "Page Up",
                "escape" => "Esc",
                "greenFret" => "Green Fret",
                "redFret" => "Red Fret",
                "yellowFret" => "Yellow Fret",
                "blueFret" => "Blue Fret",
                "orangeFret" => "Orange Fret",
                "dpad/up" => "D-Pad / Strum Up",
                "dpad/down" => "D-Pad / Strum Down",
                "dpad/left" => "D-Pad Left",
                "dpad/right" => "D-Pad Right",
                "buttonSouth" => "Button South (A / Cross)",
                "buttonEast" => "Button East (B / Circle)",
                "buttonWest" => "Button West (X / Square)",
                "buttonNorth" => "Button North (Y / Triangle)",
                "leftShoulder" => "LB / L1",
                "rightShoulder" => "RB / R1",
                "leftTrigger" => "LT / L2",
                "rightTrigger" => "RT / R2",
                _ => PrettyCamelCase(control)
            };

            if (!string.IsNullOrEmpty(device) && device != "Keyboard")
                return $"{nice}  ({device})";
            return nice;
        }

        private static string PrettyCamelCase(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return raw;
            var sb = new System.Text.StringBuilder(raw.Length + 4);
            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (ch == '/') { sb.Append(' '); continue; }
                if (i == 0) { sb.Append(char.ToUpperInvariant(ch)); continue; }
                if (char.IsUpper(ch) && raw[i - 1] != '/' && !char.IsUpper(raw[i - 1]))
                    sb.Append(' ');
                sb.Append(ch);
            }
            return sb.ToString();
        }

        private void EnsureTextures()
        {
            if (_bgTex == null)
            {
                _bgTex = new Texture2D(1, 1);
                _bgTex.hideFlags = HideFlags.HideAndDontSave;
                _bgTex.SetPixel(0, 0, new Color(0.08f, 0.09f, 0.13f, 0.97f));
                _bgTex.Apply();
            }
            if (_rowTex == null)
            {
                _rowTex = new Texture2D(1, 1);
                _rowTex.hideFlags = HideFlags.HideAndDontSave;
                _rowTex.SetPixel(0, 0, new Color(0.14f, 0.17f, 0.22f, 0.97f));
                _rowTex.Apply();
            }
        }

        private void ResetCurrentMap(GameInputManager.PlayerInputs player, PlayerActions actions)
        {
            var map = actions.Asset.FindActionMap(MapTabs[_selectedTab], false);
            if (map == null) return;
            var mapActions = map.actions;
            for (int i = 0; i < mapActions.Count; i++)
                InputActionRebindingExtensions.RemoveAllBindingOverrides(mapActions[i]);
            Plugin.SaveOverrides(player);
            _status = $"Reset all bindings in {MapTabs[_selectedTab]}.";
        }
    }
}

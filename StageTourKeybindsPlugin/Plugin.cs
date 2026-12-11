using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using RebirthClient.Common.Visuals.Highway;
using RebirthClient.Menu.SplashScreen;
using RebirthClient.Persistent;
using UnityEngine;
using GameInputManager = RebirthClient.Common.Input.InputManager;
using UnityEngine.InputSystem;

namespace StageTourKeybinds
{
    [BepInPlugin(Guid, Name, Version)]
    public class Plugin : BasePlugin
    {
        public const string Guid = "com.thyaguster.stagetour.keybinds";
        public const string Name = "StageTourKeybinds";
        public const string Version = "1.0.0";

        internal static new ManualLogSource Log;
        internal static ConfigEntry<string> CfgMenuKey;
        internal static ConfigEntry<bool> CfgSkipIntros;
        internal static ConfigEntry<bool> CfgSkipSplash;
        internal static ConfigEntry<string> CfgFretStyle;
        internal static ConfigEntry<string> CfgActiveProfile;
        internal static ConfigEntry<string> CfgColorGreen;
        internal static ConfigEntry<string> CfgColorRed;
        internal static ConfigEntry<string> CfgColorYellow;
        internal static ConfigEntry<string> CfgColorBlue;
        internal static ConfigEntry<string> CfgColorOrange;
        internal static ConfigEntry<string> CfgColorPurple;
        internal static string OverridesDir;

        internal static GameInputManager ActiveInputManager;
        private static readonly System.Collections.Generic.HashSet<IntPtr> AppliedAssets = new();

        public override void Load()
        {
            Log = base.Log;
            OverridesDir = Path.Combine(Paths.ConfigPath, "StageTourKeybinds");
            Directory.CreateDirectory(OverridesDir);

            CfgMenuKey = Config.Bind("General", "MenuKey", "F9",
                "Key to toggle the in-game Keybinds overlay (F6-F11).");
            CfgActiveProfile = Config.Bind("General", "ActiveProfile", "Default",
                "Active keybind profile name (Default, Profile2, Profile3).");
            CfgSkipIntros = Config.Bind("General", "SkipIntros", true,
                "Skip startup intro videos automatically.");
            CfgSkipSplash = Config.Bind("General", "SkipSplashScreen", false,
                "Skip the 'Press any button' splash screen straight to the Main Menu.");
            CfgFretStyle = Config.Bind("FretVisuals", "FretStyle", "Stock",
                "Fret button mesh style: Stock, RectangularFret, CircularFretTop, AprilFoolsFret.");

            CfgColorGreen = Config.Bind("LaneColors", "Green", "", "Hex color (#RRGGBB) for Green lane/notes, or empty for stock.");
            CfgColorRed = Config.Bind("LaneColors", "Red", "", "Hex color (#RRGGBB) for Red lane/notes, or empty for stock.");
            CfgColorYellow = Config.Bind("LaneColors", "Yellow", "", "Hex color (#RRGGBB) for Yellow lane/notes, or empty for stock.");
            CfgColorBlue = Config.Bind("LaneColors", "Blue", "", "Hex color (#RRGGBB) for Blue lane/notes, or empty for stock.");
            CfgColorOrange = Config.Bind("LaneColors", "Orange", "", "Hex color (#RRGGBB) for Orange lane/notes, or empty for stock.");
            CfgColorPurple = Config.Bind("LaneColors", "Purple", "", "Hex color (#RRGGBB) for Purple/Open lane/notes, or empty for stock.");

            var harmony = new Harmony(Guid);
            harmony.PatchAll(typeof(InputPatches));
            harmony.PatchAll(typeof(IntroPatches));
            harmony.PatchAll(typeof(HighwayPatches));
            harmony.PatchAll(typeof(FretMeshPatches));

            AddComponent<KeybindBehaviour>();
            Log.LogInfo($"{Name} v{Version} loaded. Press {CfgMenuKey.Value} in-game to open Keybinds.");
        }

        internal static string GetPlayerSavePath(int playerIndex)
        {
            string prof = string.IsNullOrWhiteSpace(CfgActiveProfile?.Value) ? "Default" : CfgActiveProfile.Value.Trim();
            string newPath = Path.Combine(OverridesDir, $"{prof}_player_{playerIndex}.json");
            // Migrate legacy player_{i}.json into Default_player_{i}.json once
            if (prof == "Default" && !File.Exists(newPath))
            {
                string legacyPath = Path.Combine(OverridesDir, $"player_{playerIndex}.json");
                if (File.Exists(legacyPath))
                {
                    try { File.Copy(legacyPath, newPath, false); } catch { }
                }
            }
            return newPath;
        }

        internal static void SwitchProfile(string profileName, GameInputManager.PlayerInputs playerInputs)
        {
            CfgActiveProfile.Value = profileName;
            if (playerInputs?._actions?.Asset == null) return;
            try
            {
                InputActionRebindingExtensions.RemoveAllBindingOverrides(
                    playerInputs._actions.Asset.Cast<IInputActionCollection2>());
                ApplySavedOverrides(playerInputs);
            }
            catch (Exception ex)
            {
                Log.LogWarning($"Failed to switch profile '{profileName}': {ex.Message}");
            }
        }

        internal static void ApplySavedOverridesIfNeeded(GameInputManager.PlayerInputs playerInputs)
        {
            if (playerInputs == null) return;
            var asset = playerInputs._actions?.Asset;
            if (asset == null) return;
            if (AppliedAssets.Contains(asset.Pointer)) return;
            ApplySavedOverrides(playerInputs);
        }

        internal static void ApplySavedOverrides(GameInputManager.PlayerInputs playerInputs)
        {
            if (playerInputs == null) return;
            try
            {
                var actions = playerInputs._actions;
                if (actions == null || actions.Asset == null) return;

                AppliedAssets.Add(actions.Asset.Pointer);

                string path = GetPlayerSavePath(playerInputs.PlayerIndex);
                if (!File.Exists(path)) return;

                string json = File.ReadAllText(path);
                if (string.IsNullOrWhiteSpace(json)) return;

                // New GUID-independent format: JSON array of SavedBindingEntry
                if (json.TrimStart().StartsWith("["))
                {
                    var entries = JsonSerializer.Deserialize<List<SavedBindingEntry>>(json);
                    if (entries == null) return;

                    int applied = 0;
                    foreach (var e in entries)
                    {
                        if (string.IsNullOrEmpty(e.Map) || string.IsNullOrEmpty(e.Action) || string.IsNullOrEmpty(e.Path))
                            continue;
                        var map = actions.Asset.FindActionMap(e.Map, false);
                        var act = map?.FindAction(e.Action, false);
                        if (act == null) continue;

                        if (e.BindingIndex >= 0 && e.BindingIndex < act.bindings.Count)
                        {
                            InputActionRebindingExtensions.ApplyBindingOverride(act, e.BindingIndex, e.Path);
                            applied++;
                        }
                    }
                    actions.UpdateControlGlyphs();
                    Log.LogInfo($"Applied {applied} saved keybind overrides for Player {playerInputs.PlayerIndex + 1}.");

                    if (playerInputs.PlayerIndex == 0 && ActiveInputManager?._unassignedInputs?._actions?.Asset != null)
                        ApplyEntriesToAsset(ActiveInputManager._unassignedInputs._actions.Asset, entries);
                }
            }
            catch (Exception ex)
            {
                Log.LogWarning($"Failed to apply overrides for player {playerInputs.PlayerIndex}: {ex.Message}");
            }
        }

        private static void ApplyEntriesToAsset(InputActionAsset asset, List<SavedBindingEntry> entries)
        {
            foreach (var e in entries)
            {
                if (string.IsNullOrEmpty(e.Map) || string.IsNullOrEmpty(e.Action) || string.IsNullOrEmpty(e.Path))
                    continue;
                var map = asset.FindActionMap(e.Map, false);
                var act = map?.FindAction(e.Action, false);
                if (act == null) continue;
                if (e.BindingIndex >= 0 && e.BindingIndex < act.bindings.Count)
                    InputActionRebindingExtensions.ApplyBindingOverride(act, e.BindingIndex, e.Path);
            }
        }

        internal static void SaveOverrides(GameInputManager.PlayerInputs playerInputs)
        {
            if (playerInputs == null) return;
            try
            {
                var actions = playerInputs._actions;
                if (actions == null || actions.Asset == null) return;

                AppliedAssets.Add(actions.Asset.Pointer);

                var entries = new List<SavedBindingEntry>();
                var maps = actions.Asset.actionMaps;
                for (int m = 0; m < maps.Count; m++)
                {
                    var map = maps[m];
                    var mapActions = map.actions;
                    for (int a = 0; a < mapActions.Count; a++)
                    {
                        var act = mapActions[a];
                        var bindings = act.bindings;
                        for (int b = 0; b < bindings.Count; b++)
                        {
                            var binding = bindings[b];
                            if (binding.hasOverrides && !string.IsNullOrEmpty(binding.overridePath))
                            {
                                entries.Add(new SavedBindingEntry
                                {
                                    Map = map.name,
                                    Action = act.name,
                                    BindingIndex = b,
                                    Groups = binding.groups ?? "",
                                    Path = binding.overridePath
                                });
                            }
                        }
                    }
                }

                string json = JsonSerializer.Serialize(entries, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(GetPlayerSavePath(playerInputs.PlayerIndex), json);
                actions.UpdateControlGlyphs();

                if (playerInputs.PlayerIndex == 0 && ActiveInputManager?._unassignedInputs?._actions?.Asset != null)
                {
                    InputActionRebindingExtensions.RemoveAllBindingOverrides(
                        ActiveInputManager._unassignedInputs._actions.Asset.Cast<IInputActionCollection2>());
                    ApplyEntriesToAsset(ActiveInputManager._unassignedInputs._actions.Asset, entries);
                }
            }
            catch (Exception ex)
            {
                Log.LogWarning($"Failed to save overrides for player {playerInputs.PlayerIndex}: {ex.Message}");
            }
        }
    }

    internal sealed class SavedBindingEntry
    {
        public string Map { get; set; }
        public string Action { get; set; }
        public int BindingIndex { get; set; }
        public string Groups { get; set; }
        public string Path { get; set; }
    }

    internal static class InputPatches
    {
        [HarmonyPatch(typeof(GameInputManager), nameof(GameInputManager.StartHandling))]
        [HarmonyPostfix]
        private static void OnInputManagerStart(GameInputManager __instance)
        {
            Plugin.ActiveInputManager = __instance;
            var players = __instance._playerInputs;
            if (players == null) return;
            for (int i = 0; i < players.Length; i++)
                Plugin.ApplySavedOverrides(players[i]?.Item1);
        }

        [HarmonyPatch(typeof(GameInputManager.PlayerInputs), nameof(GameInputManager.PlayerInputs.SetDevice))]
        [HarmonyPostfix]
        private static void OnSetDevice(GameInputManager.PlayerInputs __instance)
        {
            Plugin.ApplySavedOverrides(__instance);
        }

        [HarmonyPatch(typeof(GameInputManager.PlayerInputs), nameof(GameInputManager.PlayerInputs.SetInputScheme))]
        [HarmonyPostfix]
        private static void OnSetScheme(GameInputManager.PlayerInputs __instance)
        {
            Plugin.ApplySavedOverrides(__instance);
        }

        [HarmonyPatch(typeof(GameInputManager.PlayerInputs), nameof(GameInputManager.PlayerInputs.ReloadProfileSettings))]
        [HarmonyPostfix]
        private static void OnReloadProfile(GameInputManager.PlayerInputs __instance)
        {
            Plugin.ApplySavedOverrides(__instance);
        }

        [HarmonyPatch(typeof(GameInputManager), nameof(GameInputManager.RegisterPlayer))]
        [HarmonyPostfix]
        private static void OnRegisterPlayer(GameInputManager __instance)
        {
            Plugin.ActiveInputManager = __instance;
            var players = __instance._playerInputs;
            if (players == null) return;
            for (int i = 0; i < players.Length; i++)
                Plugin.ApplySavedOverridesIfNeeded(players[i]?.Item1);
        }

        [HarmonyPatch(typeof(GameInputManager.PlayerInputs), nameof(GameInputManager.PlayerInputs.SetPlayer))]
        [HarmonyPostfix]
        private static void OnSetPlayer(GameInputManager.PlayerInputs __instance)
        {
            Plugin.ApplySavedOverrides(__instance);
        }
    }

    internal static class IntroPatches
    {
        [HarmonyPatch(typeof(IntroContainer), nameof(IntroContainer.PlayActiveVideo))]
        [HarmonyPrefix]
        private static bool OnPlayActiveVideo(IntroContainer __instance)
        {
            if (!Plugin.CfgSkipIntros.Value) return true;
            if (!__instance._exiting)
            {
                Plugin.Log.LogInfo("Skipping intro video sequence.");
                __instance.FinishSequence();
            }
            return false;
        }

        [HarmonyPatch(typeof(SplashScreen), nameof(SplashScreen.OnEnable))]
        [HarmonyPostfix]
        private static void OnSplashEnable(SplashScreen __instance)
        {
            if (!Plugin.CfgSkipSplash.Value) return;
            if (!__instance._viewingLegal && !__instance._exiting)
            {
                Plugin.Log.LogInfo("Skipping splash screen to Main Menu.");
                __instance.TryOpenMainMenu();
            }
        }
    }

    internal static class HighwayPatches
    {
        [HarmonyPatch(typeof(FretArray), nameof(FretArray.BuildFrets))]
        [HarmonyPrefix]
        private static void OnBuildFrets(HighwayColorConfig colors)
        {
            if (colors == null) return;
            ApplyLaneColors(colors);
        }

        internal static void ApplyLaneColors(HighwayColorConfig colors)
        {
            if (TryParseHex(Plugin.CfgColorGreen.Value, out var g))
            {
                colors.Green = g;
                colors.BrightGreen = Color.Lerp(g, Color.white, 0.35f);
                colors.DarkGreen = new Color(g.r * 0.55f, g.g * 0.55f, g.b * 0.55f, g.a);
            }
            if (TryParseHex(Plugin.CfgColorRed.Value, out var r))
            {
                colors.Red = r;
                colors.BrightRed = Color.Lerp(r, Color.white, 0.35f);
                colors.DarkRed = new Color(r.r * 0.55f, r.g * 0.55f, r.b * 0.55f, r.a);
            }
            if (TryParseHex(Plugin.CfgColorYellow.Value, out var y))
            {
                colors.Yellow = y;
                colors.BrightYellow = Color.Lerp(y, Color.white, 0.35f);
                colors.DarkYellow = new Color(y.r * 0.55f, y.g * 0.55f, y.b * 0.55f, y.a);
            }
            if (TryParseHex(Plugin.CfgColorBlue.Value, out var b))
            {
                colors.Blue = b;
                colors.BrightBlue = Color.Lerp(b, Color.white, 0.35f);
                colors.DarkBlue = new Color(b.r * 0.55f, b.g * 0.55f, b.b * 0.55f, b.a);
            }
            if (TryParseHex(Plugin.CfgColorOrange.Value, out var o))
            {
                colors.Orange = o;
                colors.BrightOrange = Color.Lerp(o, Color.white, 0.35f);
                colors.DarkOrange = new Color(o.r * 0.55f, o.g * 0.55f, o.b * 0.55f, o.a);
            }
            if (TryParseHex(Plugin.CfgColorPurple.Value, out var p))
            {
                colors.Purple = p;
                colors.BrightPurple = Color.Lerp(p, Color.white, 0.35f);
                colors.DarkPurple = new Color(p.r * 0.55f, p.g * 0.55f, p.b * 0.55f, p.a);
            }
        }

        internal static bool TryParseHex(string hex, out Color color)
        {
            color = Color.white;
            if (string.IsNullOrWhiteSpace(hex)) return false;
            string s = hex.Trim().TrimStart('#');
            if (s.Length != 6) return false;
            if (!int.TryParse(s.Substring(0, 2), System.Globalization.NumberStyles.HexNumber, null, out int r)) return false;
            if (!int.TryParse(s.Substring(2, 2), System.Globalization.NumberStyles.HexNumber, null, out int g)) return false;
            if (!int.TryParse(s.Substring(4, 2), System.Globalization.NumberStyles.HexNumber, null, out int b)) return false;
            color = new Color(r / 255f, g / 255f, b / 255f, 1f);
            return true;
        }

        internal static string ToHex(Color c)
        {
            int r = Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255);
            int g = Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255);
            int b = Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255);
            return $"#{r:X2}{g:X2}{b:X2}";
        }
    }

    internal static class FretMeshPatches
    {
        private sealed class FretVisualState
        {
            public Renderer Renderer;
            public Transform Transform;
            public Vector3 BaseLocalPos;
            public Vector3 BaseLocalScale;
            public Color BaseColor;
            public bool Pressed;
            public bool Sustained;
        }

        private static readonly System.Collections.Generic.Dictionary<string, Mesh> MeshCache = new();
        private static readonly System.Collections.Generic.Dictionary<IntPtr, FretVisualState> States = new();

        [HarmonyPatch(typeof(FretArray), nameof(FretArray.BuildFrets))]
        [HarmonyPostfix]
        private static void OnBuildFretsPostfix(FretArray __instance)
        {
            string style = Plugin.CfgFretStyle?.Value ?? "Stock";
            if (string.IsNullOrWhiteSpace(style) || style == "Stock") return;

            try
            {
                var frets = __instance.GetComponentsInChildren<Fret>(true);
                if (frets == null) return;
                for (int f = 0; f < frets.Length; f++)
                {
                    var fret = frets[f];
                    if (fret == null) continue;
                    var filters = fret.GetComponentsInChildren<MeshFilter>(true);
                    if (filters == null) continue;
                    for (int i = 0; i < filters.Length; i++)
                    {
                        var mf = filters[i];
                        if (mf != null && string.Equals(mf.gameObject.name, "Outer", StringComparison.OrdinalIgnoreCase))
                        {
                            var rend = mf.GetComponent<Renderer>();
                            if (rend != null && rend.material != null)
                            {
                                var c = fret._mainColor;
                                if (c.a < 0.05f) c = Color.white;
                                var mat = rend.material;
                                mat.mainTexture = null;
                                if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.72f);
                                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.15f);
                                mat.EnableKeyword("_EMISSION");

                                var st = new FretVisualState
                                {
                                    Renderer = rend,
                                    Transform = mf.transform,
                                    BaseLocalPos = mf.transform.localPosition,
                                    BaseLocalScale = mf.transform.localScale,
                                    BaseColor = c
                                };
                                States[fret.Pointer] = st;
                                UpdateVisual(st, hitFlash: false);
                            }
                            break;
                        }
                    }
                }
            }
            catch { }
        }

        [HarmonyPatch(typeof(Fret), nameof(Fret.SetPressed))]
        [HarmonyPostfix]
        private static void OnSetPressed(Fret __instance, bool pressed)
        {
            if (__instance == null) return;
            if (!States.TryGetValue(__instance.Pointer, out var st)) return;
            st.Pressed = pressed;
            UpdateVisual(st, hitFlash: false);
        }

        [HarmonyPatch(typeof(Fret), nameof(Fret.SetSustained))]
        [HarmonyPostfix]
        private static void OnSetSustained(Fret __instance, bool sustained)
        {
            if (__instance == null) return;
            if (!States.TryGetValue(__instance.Pointer, out var st)) return;
            st.Sustained = sustained;
            UpdateVisual(st, hitFlash: false);
        }

        [HarmonyPatch(typeof(Fret), nameof(Fret.TriggerHit))]
        [HarmonyPostfix]
        private static void OnTriggerHit(Fret __instance)
        {
            if (__instance == null) return;
            if (!States.TryGetValue(__instance.Pointer, out var st)) return;
            UpdateVisual(st, hitFlash: true);
        }

        private static void UpdateVisual(FretVisualState st, bool hitFlash)
        {
            if (st.Renderer == null || st.Transform == null) return;
            var mat = st.Renderer.material;
            if (mat == null) return;

            bool lit = st.Pressed || st.Sustained || hitFlash;
            Color c = st.BaseColor;
            Color albedo = lit ? Color.Lerp(c, Color.white, hitFlash ? 0.55f : 0.35f) : c;
            Color emission = lit ? c * (hitFlash || st.Sustained ? 2.2f : 1.5f) : c * 0.10f;

            mat.color = albedo;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", albedo);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", albedo);
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", emission);

            if (st.Pressed)
            {
                st.Transform.localPosition = st.BaseLocalPos + new Vector3(0f, -0.045f, 0f);
                st.Transform.localScale = new Vector3(
                    st.BaseLocalScale.x * 1.06f,
                    st.BaseLocalScale.y * 0.78f,
                    st.BaseLocalScale.z * 1.06f);
            }
            else
            {
                st.Transform.localPosition = st.BaseLocalPos;
                st.Transform.localScale = st.BaseLocalScale;
            }
        }

        [HarmonyPatch(typeof(Fret), nameof(Fret.Awake))]
        [HarmonyPostfix]
        private static void OnFretAwake(Fret __instance)
        {
            string style = Plugin.CfgFretStyle?.Value ?? "Stock";
            if (string.IsNullOrWhiteSpace(style) || style == "Stock") return;

            var customMesh = GetOrLoadMesh(style);
            if (customMesh == null) return;

            try
            {
                var filters = __instance.GetComponentsInChildren<MeshFilter>(true);
                if (filters != null && filters.Length > 0)
                {
                    MeshFilter target = null;
                    for (int i = 0; i < filters.Length; i++)
                    {
                        var mf = filters[i];
                        if (mf == null) continue;
                        if (string.Equals(mf.gameObject.name, "Outer", StringComparison.OrdinalIgnoreCase))
                        {
                            target = mf;
                        }
                        else
                        {
                            // Hide Inner, Seam_cover_1_a, Stencil renderers without deactivating GameObjects
                            var hideRend = mf.GetComponent<Renderer>();
                            if (hideRend != null) hideRend.enabled = false;
                        }
                    }
                    if (target == null) target = filters[0];

                    if (target != null)
                    {
                        if (target.sharedMesh != null)
                        {
                            var orig = target.sharedMesh.bounds.size;
                            float targetScale = Mathf.Max(orig.x, orig.z);
                            if (targetScale > 0.01f)
                                target.transform.localScale = target.transform.localScale * targetScale;
                        }
                        target.sharedMesh = customMesh;

                        var rend = target.GetComponent<Renderer>();
                        if (rend != null)
                        {
                            var urpShader = Shader.Find("Universal Render Pipeline/Lit")
                                         ?? Shader.Find("Universal Render Pipeline/Simple Lit")
                                         ?? Shader.Find("Universal Render Pipeline/Unlit");
                            if (urpShader != null)
                            {
                                var mat = new Material(urpShader);
                                mat.hideFlags = HideFlags.HideAndDontSave;
                                rend.sharedMaterial = mat;
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"Failed to apply fret mesh '{style}': {ex.Message}");
            }
        }

        private static Mesh GetOrLoadMesh(string style)
        {
            if (MeshCache.TryGetValue(style, out var cached) && cached != null)
                return cached;

            string pluginDir = Path.GetDirectoryName(typeof(Plugin).Assembly.Location) ?? Paths.PluginPath;
            string objPath = Path.Combine(pluginDir, "FretMeshes", $"{style}.obj");
            if (!File.Exists(objPath)) return null;

            var verts = new System.Collections.Generic.List<Vector3>();
            var tris = new System.Collections.Generic.List<int>();

            foreach (string rawLine in File.ReadAllLines(objPath))
            {
                string line = rawLine.Trim();
                if (line.StartsWith("v "))
                {
                    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 4 &&
                        float.TryParse(parts[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x) &&
                        float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float y) &&
                        float.TryParse(parts[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float z))
                    {
                        verts.Add(new Vector3(x, y, z));
                    }
                }
                else if (line.StartsWith("f "))
                {
                    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 4)
                    {
                        var faceIdx = new int[parts.Length - 1];
                        bool ok = true;
                        for (int i = 1; i < parts.Length; i++)
                        {
                            string tok = parts[i].Split('/')[0];
                            if (int.TryParse(tok, out int idx))
                                faceIdx[i - 1] = idx - 1;
                            else { ok = false; break; }
                        }
                        if (ok)
                        {
                            for (int k = 1; k < faceIdx.Length - 1; k++)
                            {
                                tris.Add(faceIdx[0]);
                                tris.Add(faceIdx[k]);
                                tris.Add(faceIdx[k + 1]);
                            }
                        }
                    }
                }
            }

            if (verts.Count == 0 || tris.Count == 0) return null;

            var mesh = new Mesh();
            mesh.hideFlags = HideFlags.HideAndDontSave;
            mesh.SetVertices(verts.ToArray());
            mesh.SetTriangles(tris.ToArray(), 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            MeshCache[style] = mesh;
            Plugin.Log.LogInfo($"Loaded fret mesh '{style}' ({verts.Count} verts, {tris.Count / 3} tris).");
            return mesh;
        }
    }
}

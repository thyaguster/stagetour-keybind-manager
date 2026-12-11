using System.IO;
using System.Text.Json;
using StageTourRemapper.Models;

namespace StageTourRemapper.Services;

public static class ProfileStorage
{
    private static readonly string ConfigPath = Path.Combine(AppContext.BaseDirectory, "profiles.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                string json = File.ReadAllText(ConfigPath);
                var cfg = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                if (cfg is { Profiles.Count: > 0 })
                    return cfg;
            }
        }
        catch
        {
            // Fall back to defaults if corrupted
        }

        var defaults = CreateDefaultConfig();
        Save(defaults);
        return defaults;
    }

    public static void Save(AppConfig config)
    {
        try
        {
            string json = JsonSerializer.Serialize(config, JsonOptions);
            File.WriteAllText(ConfigPath, json);
        }
        catch
        {
            // Ignore write errors
        }
    }

    public static AppConfig CreateDefaultConfig()
    {
        return new AppConfig
        {
            SelectedProfileName = "5-Fret Guitar",
            TargetProcessName = "StageTour",
            OnlyWhenGameFocused = true,
            SuppressOriginalKey = true,
            Profiles = new List<MappingProfile>
            {
                CreateFiveFretGuitarProfile(),
                CreateFourLaneDrumsProfile(),
                CreateFiveLaneGamepadProfile()
            }
        };
    }

    private static MappingEntry Entry(string action, int vk) => new()
    {
        ActionName = action,
        TargetKeyVk = vk,
        TargetKeyDisplay = NativeWin32.GetVkDisplayName(vk)
    };

    private static MappingProfile CreateFiveFretGuitarProfile() => new()
    {
        Name = "5-Fret Guitar",
        Entries = new List<MappingEntry>
        {
            Entry("Fret 1 (Green)", 0x31),       // 1
            Entry("Fret 2 (Red)", 0x32),         // 2
            Entry("Fret 3 (Yellow)", 0x33),      // 3
            Entry("Fret 4 (Blue)", 0x34),        // 4
            Entry("Fret 5 (Orange)", 0x35),      // 5
            Entry("Fret 6", 0x36),               // 6
            Entry("Strum Up", 0x0D),             // Enter
            Entry("Strum Down", 0x0D),           // Enter
            Entry("Star Power / Overdrive", 0x20), // Space
            Entry("Whammy", 0xBA),               // ;
            Entry("Start / Pause", 0x1B)         // Esc
        }
    };

    private static MappingProfile CreateFourLaneDrumsProfile() => new()
    {
        Name = "4-Lane Drums",
        Entries = new List<MappingEntry>
        {
            Entry("Kick Pedal", 0x20),           // Space
            Entry("Red Pad (Snare)", 0x44),      // D
            Entry("Yellow Pad (Hi-Tom)", 0x46),  // F
            Entry("Blue Pad (Mid-Tom)", 0x4A),   // J
            Entry("Green Pad (Floor)", 0x4B),    // K
            Entry("Yellow Cymbal", 0x52),        // R
            Entry("Blue Cymbal", 0x55),          // U
            Entry("Green Cymbal", 0x49),         // I
            Entry("Star Power / Overdrive", 0x4C), // L
            Entry("Start / Pause", 0x0D)         // Enter
        }
    };

    private static MappingProfile CreateFiveLaneGamepadProfile() => new()
    {
        Name = "5-Lane Gamepad",
        Entries = new List<MappingEntry>
        {
            Entry("Lane 1 (Green)", 0x41),       // A
            Entry("Lane 2 (Red)", 0x53),         // S
            Entry("Lane 3 (Yellow)", 0x44),      // D
            Entry("Lane 4 (Blue)", 0x4B),        // K
            Entry("Lane 5 (Orange)", 0x4C),      // L
            Entry("Star Power / Overdrive", 0x20), // Space
            Entry("Start / Pause", 0x0D),        // Enter
            Entry("Back / Cancel", 0x1B)         // Esc
        }
    };
}

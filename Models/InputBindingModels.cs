using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace StageTourRemapper.Models;

public enum InputSourceType
{
    None = 0,
    Keyboard = 1,
    XInput = 2,
    DirectJoy = 3,
    Midi = 4
}

public sealed class InputToken : IEquatable<InputToken>
{
    public InputSourceType SourceType { get; set; }
    public int DeviceIndex { get; set; }
    public int Code { get; set; }
    public string DisplayName { get; set; } = string.Empty;

    public bool Equals(InputToken? other)
    {
        if (other is null) return false;
        return SourceType == other.SourceType
            && DeviceIndex == other.DeviceIndex
            && Code == other.Code;
    }

    public override bool Equals(object? obj) => Equals(obj as InputToken);

    public override int GetHashCode() => HashCode.Combine((int)SourceType, DeviceIndex, Code);

    public override string ToString() => string.IsNullOrEmpty(DisplayName) ? "Unbound" : DisplayName;
}

public sealed class MappingEntry : INotifyPropertyChanged
{
    private string _actionName = string.Empty;
    private InputToken? _source;
    private int _targetKeyVk;
    private string _targetKeyDisplay = "None";
    private bool _isListeningSource;
    private bool _isListeningTarget;
    private bool _isPressed;

    public string ActionName
    {
        get => _actionName;
        set { _actionName = value; OnPropertyChanged(); }
    }

    public InputToken? Source
    {
        get => _source;
        set
        {
            _source = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SourceDisplay));
        }
    }

    [JsonIgnore]
    public string SourceDisplay => Source?.DisplayName is { Length: > 0 } s ? s : "Unbound";

    public int TargetKeyVk
    {
        get => _targetKeyVk;
        set { _targetKeyVk = value; OnPropertyChanged(); }
    }

    public string TargetKeyDisplay
    {
        get => _targetKeyDisplay;
        set { _targetKeyDisplay = value; OnPropertyChanged(); }
    }

    [JsonIgnore]
    public bool IsListeningSource
    {
        get => _isListeningSource;
        set { _isListeningSource = value; OnPropertyChanged(); }
    }

    [JsonIgnore]
    public bool IsListeningTarget
    {
        get => _isListeningTarget;
        set { _isListeningTarget = value; OnPropertyChanged(); }
    }

    [JsonIgnore]
    public bool IsPressed
    {
        get => _isPressed;
        set { _isPressed = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class MappingProfile
{
    public string Name { get; set; } = "Default";
    public List<MappingEntry> Entries { get; set; } = new();
}

public sealed class AppConfig
{
    public string SelectedProfileName { get; set; } = "5-Fret Guitar";
    public string TargetProcessName { get; set; } = "StageTour";
    public bool OnlyWhenGameFocused { get; set; } = true;
    public bool SuppressOriginalKey { get; set; } = true;
    public List<MappingProfile> Profiles { get; set; } = new();
}

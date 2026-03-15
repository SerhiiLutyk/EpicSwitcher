namespace Switcher;

public class AppConfig
{
    public string? EpicConfigPath { get; set; }
    public string? EpicLauncherPath { get; set; }
    public string LastActiveAccountName { get; set; } = string.Empty;
}

public class AccountProfile : System.ComponentModel.INotifyPropertyChanged
{
    private bool _isSelected;
    private string _name = string.Empty;
    private string _profilePath = string.Empty;

    public string Id { get; set; } = string.Empty;

    public string Name
    {
        get => _name;
        set
        {
            if (_name != value)
            {
                _name = value ?? string.Empty;
                OnPropertyChanged(nameof(Name));
            }
        }
    }

    public string ProfilePath
    {
        get => _profilePath;
        set
        {
            if (_profilePath != value)
            {
                _profilePath = value ?? string.Empty;
                OnPropertyChanged(nameof(ProfilePath));
            }
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                OnPropertyChanged(nameof(IsSelected));
            }
        }
    }

    public override string ToString() => Name;

    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(propertyName));
    }
}

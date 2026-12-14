using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace ChibiAnimeStudio.Models;

public sealed class StoryboardItem : INotifyPropertyChanged
{
    private string _status = "待生成";
    private string? _imagePath;
    private string? _videoPath;
    private string? _audioPath;
    private double _durationSeconds = 4.0;

    public int Index { get; set; }
    public string ScenePrompt { get; set; } = string.Empty;
    public string CameraMotion { get; set; } = "轻微推镜";
    public string Narration { get; set; } = string.Empty;

    public double DurationSeconds
    {
        get => _durationSeconds;
        set { _durationSeconds = value; OnPropertyChanged(); }
    }

    public string Status
    {
        get => _status;
        set { _status = value; OnPropertyChanged(); }
    }

    public string? ImagePath
    {
        get => _imagePath;
        set { _imagePath = value; OnPropertyChanged(); }
    }

    public string? VideoPath
    {
        get => _videoPath;
        set { _videoPath = value; OnPropertyChanged(); }
    }

    public string? AudioPath
    {
        get => _audioPath;
        set { _audioPath = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
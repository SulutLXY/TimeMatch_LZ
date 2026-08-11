using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace TimeMatch.Wpf.Models;

public enum WatermarkPosition
{
    Center,
    BottomRight,
    TopLeft,
    Tile,
    Drift
}

public enum ProcessingStatus
{
    Pending,
    Processing,
    Completed,
    Failed,
    Cancelled
}

public enum VideoOutputMode
{
    Watermark,
    Transcode,
    ExcelBatch,
    Merge,
    Split
}

public partial class VideoFile : ObservableObject
{
    [ObservableProperty]
    private string _filePath = string.Empty;

    [ObservableProperty]
    private string _fileName = string.Empty;

    [ObservableProperty]
    private long _fileSize;

    [ObservableProperty]
    private ProcessingStatus _status = ProcessingStatus.Pending;

    [ObservableProperty]
    private double _progress;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    [ObservableProperty]
    private bool _isSelected = true;

    [ObservableProperty]
    private string? _outputPath;

    [ObservableProperty]
    private double _actualDuration;

    [ObservableProperty]
    private double _targetDuration;

    public string FileSizeText => FileSize > 1024 * 1024 * 1024
        ? $"{FileSize / (1024.0 * 1024 * 1024):F2} GB"
        : $"{FileSize / (1024.0 * 1024):F2} MB";

    public string StatusText => Status switch
    {
        ProcessingStatus.Pending => "等待",
        ProcessingStatus.Processing => "处理中",
        ProcessingStatus.Completed => "完成",
        ProcessingStatus.Failed => "失败",
        ProcessingStatus.Cancelled => "取消",
        _ => "未知"
    };

    partial void OnStatusChanged(ProcessingStatus value)
    {
        OnPropertyChanged(nameof(StatusText));
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        if (System.Windows.Application.Current?.Dispatcher != null &&
            !System.Windows.Application.Current.Dispatcher.CheckAccess())
        {
            System.Windows.Application.Current.Dispatcher.Invoke(() => base.OnPropertyChanged(e));
        }
        else
        {
            base.OnPropertyChanged(e);
        }
    }
}

public partial class WatermarkConfig : ObservableObject
{
    [ObservableProperty]
    private string _imagePath = string.Empty;

    [ObservableProperty]
    private WatermarkPosition _position = WatermarkPosition.Center;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OpacityPercentText))]
    private double _opacity = 1.0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScalePercentText))]
    private double _scale = 1.0;

    [ObservableProperty]
    private bool _embedUserId;

    [ObservableProperty]
    private bool _embedTimestamp;

    [ObservableProperty]
    private string _customUserId = string.Empty;

    public string OpacityPercentText => $"{Opacity * 100:F0}%";
    public string ScalePercentText => $"{Scale * 100:F0}%";
}

public partial class ProcessingOptions : ObservableObject
{
    [ObservableProperty]
    private VideoOutputMode _mode = VideoOutputMode.Watermark;

    [ObservableProperty]
    private bool _preserveBitrate = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CustomBitrateEnabled))]
    private int? _customBitrateKbps;

    [ObservableProperty]
    private string _outputFormat = "mp4";

    [ObservableProperty]
    private int _maxParallelTasks = 2;

    [ObservableProperty]
    private bool _keepFolderStructure = true;

    [ObservableProperty]
    private bool _enableCompression;

    [ObservableProperty]
    private int? _resolutionWidth;

    [ObservableProperty]
    private int? _resolutionHeight;

    [ObservableProperty]
    private int? _frameRate;

    [ObservableProperty]
    private string _videoCodec = "libx264";

    [ObservableProperty]
    private int _crf = 23;

    [ObservableProperty]
    private string _audioCodec = "aac";

    [ObservableProperty]
    private int _audioBitrateKbps = 128;

    [ObservableProperty]
    private int _mergeResolutionWidth = 1920;

    [ObservableProperty]
    private int _mergeResolutionHeight = 1080;

    [ObservableProperty]
    private double _mergeFps = 60.0;

    [ObservableProperty]
    private int _mergeCrf = 18;

    [ObservableProperty]
    private string _mergePreset = "fast";

    [ObservableProperty]
    private bool _splitUseCopyCodec;

    public bool CustomBitrateEnabled => !PreserveBitrate;
    public bool HasResolution => ResolutionWidth.HasValue && ResolutionHeight.HasValue;
}

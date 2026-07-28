using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using TimeMatch.Wpf.Models;
using TimeMatch.Wpf.Services;

namespace TimeMatch.Wpf.ViewModels;

public partial class VideoOutputViewModel : ObservableObject
{
    private readonly FfmpegService _ffmpegService;
    private readonly ExcelService _excelService;
    private CancellationTokenSource? _cts;
    private bool _isInitializing;

    [ObservableProperty]
    private string _sourcePath = string.Empty;

    [ObservableProperty]
    private string _outputPath = string.Empty;

    [ObservableProperty]
    private string _watermarkPath = string.Empty;

    [ObservableProperty]
    private string _excelPath = string.Empty;

    [ObservableProperty]
    private ObservableCollection<VideoFile> _videoFiles = new();

    [ObservableProperty]
    private List<ExcelVideoEntry> _excelEntries = new();

    [ObservableProperty]
    private WatermarkConfig _watermarkConfig = new();

    [ObservableProperty]
    private ProcessingOptions _processingOptions = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartProcessing))]
    [NotifyPropertyChangedFor(nameof(IsNotProcessing))]
    private bool _isProcessing;

    [ObservableProperty]
    private double _totalProgress;

    [ObservableProperty]
    private string _logText = string.Empty;

    [ObservableProperty]
    private int _completedCount;

    [ObservableProperty]
    private int _totalCount;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFfmpeg))]
    private bool _ffmpegAvailable;

    public bool CanStartProcessing =>
        !IsProcessing &&
        VideoFiles.Any(f => f.IsSelected) &&
        FfmpegAvailable &&
        (ProcessingOptions.Mode != VideoOutputMode.ExcelBatch ||
         (!string.IsNullOrEmpty(ExcelPath) && File.Exists(ExcelPath) && ExcelEntries.Count > 0));

    public bool IsNotProcessing => !IsProcessing;
    public bool HasFfmpeg => FfmpegAvailable;

    public VideoOutputViewModel()
    {
        _ffmpegService = new FfmpegService();
        _excelService = new ExcelService();

        try
        {
            FfmpegAvailable = _ffmpegService.IsAvailable;
            LoadSettings();
        }
        catch (Exception ex)
        {
            try { AppendLog($"初始化失败: {ex.Message}"); } catch { }
        }

        VideoFiles.CollectionChanged += (s, e) =>
        {
            if (e.NewItems != null)
                foreach (VideoFile item in e.NewItems)
                    item.PropertyChanged += OnVideoFilePropertyChanged;
            if (e.OldItems != null)
                foreach (VideoFile item in e.OldItems)
                    item.PropertyChanged -= OnVideoFilePropertyChanged;
            StartProcessingCommand.NotifyCanExecuteChanged();
        };

        foreach (var file in VideoFiles)
            file.PropertyChanged += OnVideoFilePropertyChanged;
    }

    private void OnVideoFilePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(VideoFile.IsSelected))
            StartProcessingCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsProcessingChanged(bool value) => StartProcessingCommand.NotifyCanExecuteChanged();
    partial void OnFfmpegAvailableChanged(bool value) => StartProcessingCommand.NotifyCanExecuteChanged();
    partial void OnExcelPathChanged(string value) => OnPropertyChanged(nameof(CanStartProcessing));
    partial void OnExcelEntriesChanged(List<ExcelVideoEntry> value) => OnPropertyChanged(nameof(CanStartProcessing));

    partial void OnProcessingOptionsChanged(ProcessingOptions value)
    {
        if (value is not null)
        {
            value.PropertyChanged -= OnProcessingOptionsPropertyChanged;
            value.PropertyChanged += OnProcessingOptionsPropertyChanged;
        }
    }

    private void OnProcessingOptionsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_isInitializing) return;
        if (e.PropertyName == nameof(ProcessingOptions.Mode) && !string.IsNullOrEmpty(SourcePath) && Directory.Exists(SourcePath))
        {
            _ = ScanVideosAsync();
        }
    }

    private void LoadSettings()
    {
        try
        {
            var settings = ConfigManager.Load();
            _isInitializing = true;

            SourcePath = settings.VideoOutputSourcePath;
            OutputPath = settings.VideoOutputOutputPath;
            WatermarkPath = settings.LastWatermarkPath;
            WatermarkConfig = settings.WatermarkConfig;
            ProcessingOptions = settings.VideoOutputOptions;
        }
        catch (Exception ex)
        {
            AppendLog($"加载配置失败: {ex.Message}");
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private void SaveSettings()
    {
        try
        {
            var settings = ConfigManager.Load();
            settings.VideoOutputSourcePath = SourcePath;
            settings.VideoOutputOutputPath = OutputPath;
            settings.LastWatermarkPath = WatermarkPath;
            settings.WatermarkConfig = WatermarkConfig;
            settings.VideoOutputOptions = ProcessingOptions;
            ConfigManager.Save(settings);
        }
        catch (Exception ex)
        {
            AppendLog($"保存配置失败: {ex.Message}");
        }
    }

    [RelayCommand]
    private void BrowseSource()
    {
        var dialog = new OpenFolderDialog { Title = "选择源文件夹" };
        if (dialog.ShowDialog() == true)
        {
            SourcePath = dialog.FolderName;
        }
    }

    [RelayCommand]
    private void BrowseOutput()
    {
        var dialog = new OpenFolderDialog { Title = "选择输出文件夹" };
        if (dialog.ShowDialog() == true)
        {
            OutputPath = dialog.FolderName;
        }
    }

    [RelayCommand]
    private void BrowseWatermark()
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择水印图片",
            Filter = "图片文件|*.png;*.jpg;*.jpeg;*.bmp",
            InitialDirectory = string.IsNullOrEmpty(WatermarkPath) ? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) : Path.GetDirectoryName(WatermarkPath)
        };
        if (dialog.ShowDialog() == true)
        {
            WatermarkPath = dialog.FileName;
            WatermarkConfig.ImagePath = dialog.FileName;
        }
    }

    [RelayCommand]
    private async Task BrowseExcel()
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择 Excel 表格",
            Filter = "Excel 文件|*.xlsx",
            InitialDirectory = string.IsNullOrEmpty(ExcelPath) ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) : Path.GetDirectoryName(ExcelPath)
        };
        if (dialog.ShowDialog() == true)
        {
            ExcelPath = dialog.FileName;
            ExcelEntries = _excelService.ReadVideoEntries(ExcelPath);
            AppendLog($"已加载 Excel：{ExcelEntries.Count} 条记录");
            await ScanVideosAsync();
        }
    }

    [RelayCommand]
    private async Task ScanVideosAsync()
    {
        try
        {
            if (string.IsNullOrEmpty(SourcePath) || !Directory.Exists(SourcePath)) return;

            VideoFiles.Clear();
            var mode = ProcessingOptions.Mode;
            var extensions = mode == VideoOutputMode.Transcode
                ? new[] { ".mov", ".mp4", ".avi", ".mkv", ".wmv", ".flv", ".webm", ".m4v", ".mpg", ".mpeg", ".ts", ".m2ts", ".vob", ".ogv", ".3gp", ".f4v", ".mts", ".divx", ".xvid", ".rm", ".rmvb", ".asf", ".dv", ".qt" }
                : null;
            var entries = VideoScanner.Scan(SourcePath, extensions);

            if (mode == VideoOutputMode.ExcelBatch && ExcelEntries.Count > 0)
            {
                var entryMap = ExcelEntries.ToDictionary(
                    e => Path.GetFileNameWithoutExtension(e.FileName),
                    StringComparer.OrdinalIgnoreCase);

                foreach (var entry in entries)
                {
                    var key = Path.GetFileNameWithoutExtension(entry.FileName);
                    if (entryMap.TryGetValue(key, out var videoEntry))
                    {
                        var videoFile = new VideoFile
                        {
                            FilePath = entry.FilePath,
                            FileName = entry.FileName,
                            FileSize = entry.FileSize,
                            TargetDuration = videoEntry.TargetDuration,
                            IsSelected = true
                        };
                        var info = await _ffmpegService.GetVideoInfoAsync(entry.FilePath);
                        videoFile.ActualDuration = info.duration;
                        VideoFiles.Add(videoFile);
                    }
                }
            }
            else
            {
                foreach (var entry in entries)
                {
                    VideoFiles.Add(new VideoFile
                    {
                        FilePath = entry.FilePath,
                        FileName = entry.FileName,
                        FileSize = entry.FileSize,
                        IsSelected = true
                    });
                }
            }

            TotalCount = VideoFiles.Count;
            CompletedCount = 0;
            OnPropertyChanged(nameof(CanStartProcessing));
        }
        catch (Exception ex)
        {
            AppendLog($"扫描视频失败: {ex.Message}");
        }
    }

    [RelayCommand(CanExecute = nameof(CanStartProcessing))]
    private async Task StartProcessing()
    {
        if (string.IsNullOrEmpty(OutputPath)) OutputPath = SourcePath + "_output";
        if (!string.IsNullOrWhiteSpace(WatermarkPath) && !File.Exists(WatermarkPath))
        {
            MessageBox.Show("水印图片路径无效，将不添加水印继续处理。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            WatermarkPath = string.Empty;
            WatermarkConfig.ImagePath = string.Empty;
        }

        _cts = new CancellationTokenSource();
        IsProcessing = true;
        TotalProgress = 0;
        CompletedCount = 0;
        LogText = string.Empty;

        SaveSettings();

        var selectedFiles = VideoFiles.Where(f => f.IsSelected).ToList();
        TotalCount = selectedFiles.Count;

        WatermarkConfig? tiledWatermarkConfig = null;
        string? tempTileWatermarkPath = null;

        try
        {
            if (ProcessingOptions.Mode == VideoOutputMode.Watermark &&
                WatermarkConfig.Position == WatermarkPosition.Tile &&
                !string.IsNullOrWhiteSpace(WatermarkConfig.ImagePath) &&
                File.Exists(WatermarkConfig.ImagePath))
            {
                AppendLog("平铺模式：正在分析视频尺寸并生成平铺水印图...");
                var maxWidth = 0;
                var maxHeight = 0;
                foreach (var file in selectedFiles)
                {
                    var (w, h, _) = await _ffmpegService.GetVideoInfoAsync(file.FilePath);
                    if (w > maxWidth) maxWidth = w;
                    if (h > maxHeight) maxHeight = h;
                }

                if (maxWidth > 0 && maxHeight > 0)
                {
                    tempTileWatermarkPath = await _ffmpegService.GenerateTiledWatermarkAsync(
                        WatermarkConfig.ImagePath, maxWidth, maxHeight, _cts.Token);
                    if (!string.IsNullOrEmpty(tempTileWatermarkPath))
                    {
                        tiledWatermarkConfig = new WatermarkConfig
                        {
                            ImagePath = tempTileWatermarkPath,
                            Position = WatermarkPosition.Center,
                            Scale = 1.0,
                            Opacity = WatermarkConfig.Opacity,
                            EmbedUserId = WatermarkConfig.EmbedUserId,
                            EmbedTimestamp = WatermarkConfig.EmbedTimestamp,
                            CustomUserId = WatermarkConfig.CustomUserId
                        };
                        AppendLog($"平铺水印图已生成（{maxWidth}x{maxHeight}）：{tempTileWatermarkPath}");
                    }
                    else
                    {
                        AppendLog("错误：平铺水印图生成失败，请检查水印文件是否有效。");
                        IsProcessing = false;
                        return;
                    }
                }
                else
                {
                    AppendLog("错误：无法获取视频尺寸，无法生成平铺水印图。");
                    IsProcessing = false;
                    return;
                }
            }

            foreach (var file in selectedFiles)
            {
                if (_cts.IsCancellationRequested) break;

                file.Status = ProcessingStatus.Processing;
                file.Progress = 0;
                file.StatusMessage = "处理中...";

                var relativePath = GetRelativePath(file.FilePath, SourcePath);
                var outputFile = Path.Combine(OutputPath, relativePath);
                if (ProcessingOptions.Mode != VideoOutputMode.ExcelBatch)
                {
                    outputFile = Path.ChangeExtension(outputFile, $".{ProcessingOptions.OutputFormat}");
                }
                file.OutputPath = outputFile;

                var progress = new Progress<double>(p =>
                {
                    file.Progress = p;
                    UpdateTotalProgress(selectedFiles);
                });

                double? targetDuration = ProcessingOptions.Mode == VideoOutputMode.ExcelBatch
                    ? file.TargetDuration
                    : null;
                var effectiveWatermark = tiledWatermarkConfig ?? WatermarkConfig;
                var (success, error) = await _ffmpegService.ProcessVideoAsync(
                    file.FilePath, outputFile, effectiveWatermark, ProcessingOptions, targetDuration, progress, _cts.Token);

                if (_cts.IsCancellationRequested)
                {
                    file.Status = ProcessingStatus.Cancelled;
                    file.StatusMessage = "已取消";
                }
                else if (success)
                {
                    file.Status = ProcessingStatus.Completed;
                    file.StatusMessage = "完成";
                    CompletedCount++;
                }
                else
                {
                    file.Status = ProcessingStatus.Failed;
                    file.StatusMessage = $"失败: {error}";
                }

                AppendLog($"[{file.StatusMessage}] {file.FileName}");
            }
        }
        catch (Exception ex)
        {
            AppendLog($"处理异常: {ex.Message}");
            MessageBox.Show($"处理过程中发生错误:\n{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsProcessing = false;
            TotalProgress = 100;
            AppendLog("处理完毕");

            if (!string.IsNullOrEmpty(tempTileWatermarkPath) && File.Exists(tempTileWatermarkPath))
            {
                try { File.Delete(tempTileWatermarkPath); } catch { }
            }
        }
    }

    [RelayCommand]
    private void CancelProcessing()
    {
        _cts?.Cancel();
        AppendLog("取消中...");
    }

    [RelayCommand]
    private void SelectAll()
    {
        foreach (var file in VideoFiles) file.IsSelected = true;
    }

    [RelayCommand]
    private void SelectNone()
    {
        foreach (var file in VideoFiles) file.IsSelected = false;
    }

    [RelayCommand]
    private void InvertSelection()
    {
        foreach (var file in VideoFiles) file.IsSelected = !file.IsSelected;
    }

    [RelayCommand]
    private void OpenOutputFolder()
    {
        if (Directory.Exists(OutputPath))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", OutputPath) { UseShellExecute = true });
        }
    }

    private void UpdateTotalProgress(List<VideoFile> files)
    {
        if (files.Count == 0) return;
        TotalProgress = files.Average(f => f.Progress) * 100;
    }

    private void AppendLog(string message)
    {
        var time = DateTime.Now.ToString("HH:mm:ss");
        LogText += $"[{time}] {message}\n";
    }

    private static string GetRelativePath(string fullPath, string basePath)
    {
        if (!basePath.EndsWith(Path.DirectorySeparatorChar.ToString()))
            basePath += Path.DirectorySeparatorChar;
        return fullPath.StartsWith(basePath) ? fullPath.Substring(basePath.Length) : fullPath;
    }

    partial void OnSourcePathChanged(string value)
    {
        if (_isInitializing) return;
        _ = ScanVideosAsync();
    }
}

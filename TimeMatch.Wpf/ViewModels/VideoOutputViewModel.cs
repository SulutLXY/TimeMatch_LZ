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
    private readonly VideoMergeSplitService _mergeSplitService;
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
    private string _mergeOutputVideoPath = string.Empty;

    [ObservableProperty]
    private string _mergeTableOutputPath = string.Empty;

    [ObservableProperty]
    private string _splitMergedVideoPath = string.Empty;

    [ObservableProperty]
    private string _splitTablePath = string.Empty;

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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMergeSplitService))]
    private bool _mergeSplitAvailable;

    public bool CanStartProcessing
    {
        get
        {
            if (IsProcessing || !FfmpegAvailable) return false;

            return ProcessingOptions.Mode switch
            {
                VideoOutputMode.Merge => Directory.Exists(SourcePath) &&
                                         !string.IsNullOrWhiteSpace(MergeOutputVideoPath),
                VideoOutputMode.Split => File.Exists(SplitMergedVideoPath) &&
                                         File.Exists(SplitTablePath) &&
                                         !string.IsNullOrWhiteSpace(OutputPath),
                VideoOutputMode.ExcelBatch => VideoFiles.Any(f => f.IsSelected) &&
                                              !string.IsNullOrEmpty(ExcelPath) &&
                                              File.Exists(ExcelPath) &&
                                              ExcelEntries.Count > 0,
                _ => VideoFiles.Any(f => f.IsSelected),
            };
        }
    }

    public bool IsNotProcessing => !IsProcessing;
    public bool HasFfmpeg => FfmpegAvailable;
    public bool HasMergeSplitService => MergeSplitAvailable;

    public VideoOutputViewModel()
    {
        _ffmpegService = new FfmpegService();
        _excelService = new ExcelService();
        _mergeSplitService = new VideoMergeSplitService();

        try
        {
            FfmpegAvailable = _ffmpegService.IsAvailable;
            MergeSplitAvailable = _mergeSplitService.IsAvailable;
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

        PropertyChanged += OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SourcePath) && !_isInitializing)
        {
            if (ProcessingOptions.Mode != VideoOutputMode.Split)
            {
                _ = ScanVideosAsync();
            }
        }
    }

    private void OnVideoFilePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(VideoFile.IsSelected))
            StartProcessingCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsProcessingChanged(bool value) => StartProcessingCommand.NotifyCanExecuteChanged();
    partial void OnFfmpegAvailableChanged(bool value) => StartProcessingCommand.NotifyCanExecuteChanged();
    partial void OnMergeSplitAvailableChanged(bool value) => StartProcessingCommand.NotifyCanExecuteChanged();
    partial void OnExcelPathChanged(string value) => OnPropertyChanged(nameof(CanStartProcessing));
    partial void OnExcelEntriesChanged(List<ExcelVideoEntry> value) => OnPropertyChanged(nameof(CanStartProcessing));
    partial void OnSourcePathChanged(string value) => OnPropertyChanged(nameof(CanStartProcessing));
    partial void OnMergeOutputVideoPathChanged(string value) => OnPropertyChanged(nameof(CanStartProcessing));
    partial void OnMergeTableOutputPathChanged(string value) => OnPropertyChanged(nameof(CanStartProcessing));
    partial void OnSplitMergedVideoPathChanged(string value) => OnPropertyChanged(nameof(CanStartProcessing));
    partial void OnSplitTablePathChanged(string value) => OnPropertyChanged(nameof(CanStartProcessing));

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

        if (e.PropertyName == nameof(ProcessingOptions.Mode))
        {
            StartProcessingCommand.NotifyCanExecuteChanged();
            if (!string.IsNullOrEmpty(SourcePath) && Directory.Exists(SourcePath) &&
                ProcessingOptions.Mode != VideoOutputMode.Split)
            {
                _ = ScanVideosAsync();
            }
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

            MergeOutputVideoPath = settings.MergeOutputVideoPath;
            MergeTableOutputPath = settings.MergeTableOutputPath;
            SplitMergedVideoPath = settings.SplitMergedVideoPath;
            SplitTablePath = settings.SplitTablePath;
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

            settings.MergeOutputVideoPath = MergeOutputVideoPath;
            settings.MergeTableOutputPath = MergeTableOutputPath;
            settings.SplitMergedVideoPath = SplitMergedVideoPath;
            settings.SplitTablePath = SplitTablePath;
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
            if (ProcessingOptions.Mode != VideoOutputMode.Split)
            {
                _ = ScanVideosAsync();
            }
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
            InitialDirectory = string.IsNullOrEmpty(WatermarkPath) || !File.Exists(WatermarkPath)
                ? Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
                : Path.GetDirectoryName(WatermarkPath)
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
            InitialDirectory = string.IsNullOrEmpty(ExcelPath) || !File.Exists(ExcelPath)
                ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                : Path.GetDirectoryName(ExcelPath)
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
    private void BrowseMergeOutputVideo()
    {
        var dialog = new SaveFileDialog
        {
            Title = "选择合并输出视频",
            Filter = "MP4 视频|*.mp4",
            DefaultExt = "mp4",
            InitialDirectory = string.IsNullOrEmpty(MergeOutputVideoPath) || !Directory.Exists(Path.GetDirectoryName(MergeOutputVideoPath))
                ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                : Path.GetDirectoryName(MergeOutputVideoPath)
        };
        if (dialog.ShowDialog() == true)
        {
            MergeOutputVideoPath = dialog.FileName;
            if (string.IsNullOrEmpty(MergeTableOutputPath))
            {
                MergeTableOutputPath = Path.ChangeExtension(dialog.FileName, ".csv");
            }
        }
    }

    [RelayCommand]
    private void BrowseMergeTableOutput()
    {
        var dialog = new SaveFileDialog
        {
            Title = "选择记录表输出路径",
            Filter = "CSV 表格|*.csv",
            DefaultExt = "csv",
            InitialDirectory = string.IsNullOrEmpty(MergeTableOutputPath) || !Directory.Exists(Path.GetDirectoryName(MergeTableOutputPath))
                ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                : Path.GetDirectoryName(MergeTableOutputPath)
        };
        if (dialog.ShowDialog() == true)
        {
            MergeTableOutputPath = dialog.FileName;
        }
    }

    [RelayCommand]
    private void BrowseSplitMergedVideo()
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择合并后的视频",
            Filter = "视频文件|*.mp4;*.mov;*.mkv;*.avi",
            InitialDirectory = string.IsNullOrEmpty(SplitMergedVideoPath) || !File.Exists(SplitMergedVideoPath)
                ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                : Path.GetDirectoryName(SplitMergedVideoPath)
        };
        if (dialog.ShowDialog() == true)
        {
            SplitMergedVideoPath = dialog.FileName;
        }
    }

    [RelayCommand]
    private void BrowseSplitTable()
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择记录表 CSV",
            Filter = "CSV 表格|*.csv",
            InitialDirectory = string.IsNullOrEmpty(SplitTablePath) || !File.Exists(SplitTablePath)
                ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                : Path.GetDirectoryName(SplitTablePath)
        };
        if (dialog.ShowDialog() == true)
        {
            SplitTablePath = dialog.FileName;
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
        if (ProcessingOptions.Mode != VideoOutputMode.Split && string.IsNullOrEmpty(OutputPath))
        {
            OutputPath = SourcePath + "_output";
        }

        if (!string.IsNullOrWhiteSpace(WatermarkPath) && !File.Exists(WatermarkPath) &&
            ProcessingOptions.Mode == VideoOutputMode.Watermark)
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

        try
        {
            switch (ProcessingOptions.Mode)
            {
                case VideoOutputMode.Merge:
                    await ProcessMergeAsync();
                    break;
                case VideoOutputMode.Split:
                    await ProcessSplitAsync();
                    break;
                default:
                    await ProcessDefaultAsync();
                    break;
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
        }
    }

    private async Task ProcessMergeAsync()
    {
        if (string.IsNullOrEmpty(MergeOutputVideoPath))
        {
            AppendLog("错误：未指定合并输出视频路径");
            return;
        }
        if (string.IsNullOrEmpty(SourcePath) || !Directory.Exists(SourcePath))
        {
            AppendLog("错误：未指定源文件夹");
            return;
        }

        var tablePath = string.IsNullOrEmpty(MergeTableOutputPath)
            ? Path.ChangeExtension(MergeOutputVideoPath, ".csv")
            : MergeTableOutputPath;

        var progress = new Progress<double>(p => TotalProgress = p * 100);
        var (success, error) = await _mergeSplitService.MergeAsync(
            SourcePath,
            MergeOutputVideoPath,
            tablePath,
            ProcessingOptions.MergeResolutionWidth,
            ProcessingOptions.MergeResolutionHeight,
            ProcessingOptions.MergeFps,
            ProcessingOptions.MergeCrf,
            ProcessingOptions.MergePreset,
            progress,
            _cts!.Token);

        if (success)
        {
            AppendLog($"合并完成：{MergeOutputVideoPath}");
            AppendLog($"记录表：{tablePath}");
        }
        else
        {
            AppendLog($"合并失败：{error}");
            MessageBox.Show($"合并失败：{error}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task ProcessSplitAsync()
    {
        if (!File.Exists(SplitMergedVideoPath))
        {
            AppendLog("错误：合并视频不存在");
            return;
        }
        if (!File.Exists(SplitTablePath))
        {
            AppendLog("错误：记录表不存在");
            return;
        }
        if (string.IsNullOrEmpty(OutputPath))
        {
            AppendLog("错误：未指定输出文件夹");
            return;
        }

        var progress = new Progress<double>(p => TotalProgress = p * 100);
        var (success, error, count) = await _mergeSplitService.SplitAsync(
            SplitMergedVideoPath,
            SplitTablePath,
            OutputPath,
            ProcessingOptions.SplitUseCopyCodec,
            progress,
            _cts!.Token);

        if (success)
        {
            AppendLog($"拆分完成，共 {count} 个片段，输出到：{OutputPath}");
        }
        else
        {
            AppendLog($"拆分失败：{error}");
            MessageBox.Show($"拆分失败：{error}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async Task ProcessDefaultAsync()
    {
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
                        WatermarkConfig.ImagePath, maxWidth, maxHeight, _cts!.Token);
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
                if (_cts!.IsCancellationRequested) break;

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
                    file.FilePath, outputFile, effectiveWatermark, ProcessingOptions, targetDuration, progress, _cts!.Token);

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
        finally
        {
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
        var path = ProcessingOptions.Mode == VideoOutputMode.Split ? OutputPath : OutputPath;
        if (Directory.Exists(path))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", path) { UseShellExecute = true });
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
}

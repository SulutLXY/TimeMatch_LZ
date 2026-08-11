using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using TimeMatch.Wpf.Models;
using TimeMatch.Wpf.Services;

namespace TimeMatch.Wpf.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private CancellationTokenSource? _cts;
    private double _completedWeight;
    private double _stageWeight;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartProcessing))]
    private string _sourceFolder = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartProcessing))]
    private string _tableFile = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartProcessing))]
    private string _outputFolder = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartProcessing))]
    private string _apiKey = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartProcessing))]
    private Platform _selectedPlatform = Platform.DeepSeek;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartProcessing))]
    private ProcessingMode _selectedMode = ProcessingMode.VideoAndTable;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStartProcessing))]
    [NotifyPropertyChangedFor(nameof(IsNotProcessing))]
    private bool _isProcessing;

    [ObservableProperty]
    private double _totalProgress;

    [ObservableProperty]
    private double _stageProgress;

    [ObservableProperty]
    private string _currentStage = "就绪";

    [ObservableProperty]
    private string _statusMessage = "就绪";

    [ObservableProperty]
    private string _logText = string.Empty;

    public ObservableCollection<MatchResult> Results { get; } = new();

    public string ApplicationVersion { get; } = GetApplicationVersion();

    private static string GetApplicationVersion()
    {
        var assembly = System.Reflection.Assembly.GetEntryAssembly()
                       ?? System.Reflection.Assembly.GetExecutingAssembly();
        var version = assembly?.GetName().Version;
        return version != null ? $"v{version.Major}.{version.Minor}.{version.Build}" : "v1.0.7";
    }

    public bool IsNotProcessing => !IsProcessing;

    public bool CanStartProcessing => !IsProcessing && SelectedMode switch
    {
        ProcessingMode.VideoOnly => Directory.Exists(SourceFolder),
        ProcessingMode.TableOnly => File.Exists(TableFile),
        ProcessingMode.VideoAndTable => Directory.Exists(SourceFolder) && File.Exists(TableFile),
        _ => false
    };

    public MainViewModel()
    {
        LoadSettings();
    }

    private void LoadSettings()
    {
        var settings = ConfigManager.Load();
        SourceFolder = settings.SourceFolderPath;
        TableFile = settings.TableFilePath;
        OutputFolder = settings.OutputFolderPath;
        ApiKey = settings.DeepSeekApiKey;
        SelectedPlatform = settings.Platform;
        SelectedMode = settings.LastMode;
    }

    private void SaveSettings()
    {
        var settings = new AppSettings
        {
            SourceFolderPath = SourceFolder,
            TableFilePath = TableFile,
            OutputFolderPath = OutputFolder,
            DeepSeekApiKey = ApiKey,
            Platform = SelectedPlatform,
            LastMode = SelectedMode
        };
        ConfigManager.Save(settings);
    }

    private string GetApiUrl() => SelectedPlatform switch
    {
        Platform.Yunwu => "https://yunwu.ai/v1/chat/completions",
        _ => "https://api.deepseek.com/v1/chat/completions"
    };

    private string GetModel() => "deepseek-v4-flash";

    partial void OnSelectedModeChanged(ProcessingMode value) => StartProcessingCommand.NotifyCanExecuteChanged();
    partial void OnSourceFolderChanged(string value) => StartProcessingCommand.NotifyCanExecuteChanged();
    partial void OnTableFileChanged(string value) => StartProcessingCommand.NotifyCanExecuteChanged();
    partial void OnOutputFolderChanged(string value) => StartProcessingCommand.NotifyCanExecuteChanged();
    partial void OnApiKeyChanged(string value) => StartProcessingCommand.NotifyCanExecuteChanged();
    partial void OnSelectedPlatformChanged(Platform value) => StartProcessingCommand.NotifyCanExecuteChanged();
    partial void OnIsProcessingChanged(bool value) => StartProcessingCommand.NotifyCanExecuteChanged();

    [RelayCommand]
    private void BrowseSource()
    {
        var dialog = new OpenFolderDialog { Title = "选择视频文件夹" };
        if (dialog.ShowDialog() == true)
        {
            SourceFolder = dialog.FolderName;
        }
    }

    [RelayCommand]
    private void BrowseTable()
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择分镜表",
            Filter = "表格文件|*.xlsx;*.xls;*.csv",
            InitialDirectory = string.IsNullOrEmpty(TableFile) || !File.Exists(TableFile)
                ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                : Path.GetDirectoryName(TableFile)
        };
        if (dialog.ShowDialog() == true)
        {
            TableFile = dialog.FileName;
        }
    }

    [RelayCommand]
    private void OpenConfigLibrary()
    {
        var window = new ConfigLibraryWindow
        {
            Owner = Application.Current.MainWindow
        };
        window.ShowDialog();
    }

    [RelayCommand]
    private void BrowseOutput()
    {
        var dialog = new OpenFolderDialog { Title = "选择输出文件夹" };
        if (dialog.ShowDialog() == true)
        {
            OutputFolder = dialog.FolderName;
        }
    }

    [RelayCommand(CanExecute = nameof(CanStartProcessing))]
    private async Task StartProcessing()
    {
        if (string.IsNullOrWhiteSpace(OutputFolder))
        {
            OutputFolder = Directory.Exists(SourceFolder)
                ? SourceFolder
                : Path.GetDirectoryName(TableFile) ?? string.Empty;
        }

        _cts = new CancellationTokenSource();
        IsProcessing = true;
        _completedWeight = 0;
        TotalProgress = 0;
        StageProgress = 0;
        Results.Clear();
        LogText = string.Empty;
        SaveSettings();

        try
        {
            var outputFile = Path.Combine(OutputFolder, $"TimeMatch_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx");
            StatusMessage = "处理中...";

            List<MatchResult> rows;
            var extraColumns = new List<string>();

            switch (SelectedMode)
            {
                case ProcessingMode.VideoOnly:
                    rows = await Task.Run(() => ProcessVideoOnly());
                    break;
                case ProcessingMode.TableOnly:
                    rows = await Task.Run(() => ProcessTableOnly(extraColumns));
                    break;
                case ProcessingMode.VideoAndTable:
                    rows = await Task.Run(() => ProcessVideoAndTable(extraColumns));
                    break;
                default:
                    throw new NotSupportedException($"未知模式: {SelectedMode}");
            }

            if (_cts.IsCancellationRequested)
            {
                StatusMessage = "已取消";
                AppendLog("操作已取消");
                return;
            }

            await Task.Run(() => OutputWriter.WriteExcel(rows, outputFile, extraColumns, CreateStageProgress("输出 Excel", 0.10)));
            CompleteStage();

            foreach (var r in rows)
                Results.Add(r);

            StatusMessage = $"完成：{rows.Count} 条";
            CurrentStage = "完成";
            AppendLog($"输出文件：{outputFile}");
            AppendLog($"总行数：{rows.Count}");
        }
        catch (Exception ex)
        {
            StatusMessage = $"错误：{ex.Message}";
            CurrentStage = "出错";
            AppendLog($"异常：{ex.Message}");
            MessageBox.Show($"处理失败：{ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsProcessing = false;
        }
    }

    private List<MatchResult> ProcessVideoOnly()
    {
        AppendLog("扫描视频中...");
        var rows = Matcher.BuildFromVideosOnly(SourceFolder, CreateStageProgress("扫描视频", 0.80));
        CompleteStage();
        AppendLog($"找到 {rows.Count} 个视频");

        foreach (var row in rows)
            row.DifficultyLevel = "L5";
        AppendLog("视频统计模式无需求文本，难度等级统一为 L5");

        return rows;
    }

    private List<MatchResult> ProcessTableOnly(List<string> extraColumns)
    {
        AppendLog("读取分镜表...");
        StartStage("读取分镜表", 0.10);
        var (tableRows, mapper) = TableReader.Read(TableFile);
        extraColumns.AddRange(mapper.ExtraColumns);
        AppendLog($"表格共 {tableRows.Count} 行");
        CompleteStage();

        AppendLog("准备表格数据...");
        var rows = Matcher.BuildFromTableOnly(tableRows, mapper, CreateStageProgress("准备表格数据", 0.10));
        CompleteStage();

        var needClassify = rows
            .Where(r => string.IsNullOrEmpty(r.CategoryLevel))
            .ToList();

        if (needClassify.Count > 0)
        {
            if (string.IsNullOrWhiteSpace(ApiKey))
                AppendLog($"未填写 API Key，仅使用程序规则分类（{needClassify.Count} 条）...");
            else
                AppendLog($"开始 AI 分类（{needClassify.Count} 条）...");
            var library = CategoryLibraryManager.Load();
            AppendLog($"已加载分类库：L1 {library.L1Rules.Count} 条，L2 {library.L2Categories.Count} 条");
            Classifier.ClassifyAsync(needClassify, ApiKey, GetApiUrl(), GetModel(), library, CreateStageProgress("AI 分类", 0.50), _cts!.Token).GetAwaiter().GetResult();
            CompleteStage();
            AppendLog("分类完成");
        }
        else
        {
            StartStage("AI 分类", 0.50);
            CompleteStage();
        }

        AppendLog($"开始难度分级（{rows.Count} 条）...");
        var difficultyClassifier = new DifficultyClassifier(ApiKey, GetApiUrl(), GetModel());
        difficultyClassifier.ClassifyAsync(rows, CreateStageProgress("难度分级", 0.20), _cts!.Token).GetAwaiter().GetResult();
        CompleteStage();
        AppendLog("难度分级完成");

        return rows;
    }

    private List<MatchResult> ProcessVideoAndTable(List<string> extraColumns)
    {
        AppendLog("读取分镜表...");
        StartStage("读取分镜表", 0.05);
        var (tableRows, mapper) = TableReader.Read(TableFile);
        extraColumns.AddRange(mapper.ExtraColumns);
        AppendLog($"表格共 {tableRows.Count} 行");
        CompleteStage();

        AppendLog("匹配视频与表格...");
        var (results, stats) = Matcher.MatchVideosWithTable(SourceFolder, tableRows, mapper, CreateStageProgress("匹配视频与表格", 0.25));
        AppendLog($"总视频 {stats.TotalVideos}，匹配 {stats.TableMatched}，新增 {stats.NewAdded}，缺失 {stats.VideoMissing}");
        CompleteStage();

        var needClassify = results
            .Where(r => string.IsNullOrEmpty(r.CategoryLevel) && !string.IsNullOrEmpty(r.RequirementText))
            .ToList();

        if (needClassify.Count > 0)
        {
            if (string.IsNullOrWhiteSpace(ApiKey))
                AppendLog($"未填写 API Key，仅使用程序规则分类（{needClassify.Count} 条）...");
            else
                AppendLog($"开始 AI 分类（{needClassify.Count} 条）...");
            var library = CategoryLibraryManager.Load();
            AppendLog($"已加载分类库：L1 {library.L1Rules.Count} 条，L2 {library.L2Categories.Count} 条");
            Classifier.ClassifyAsync(needClassify, ApiKey, GetApiUrl(), GetModel(), library, CreateStageProgress("AI 分类", 0.40), _cts!.Token).GetAwaiter().GetResult();
            CompleteStage();
            AppendLog("分类完成");
        }
        else
        {
            StartStage("AI 分类", 0.40);
            CompleteStage();
        }

        AppendLog($"开始难度分级（{results.Count} 条）...");
        var difficultyClassifier = new DifficultyClassifier(ApiKey, GetApiUrl(), GetModel());
        difficultyClassifier.ClassifyAsync(results, CreateStageProgress("难度分级", 0.20), _cts!.Token).GetAwaiter().GetResult();
        CompleteStage();
        AppendLog("难度分级完成");

        return results;
    }

    private void StartStage(string stageName, double weight)
    {
        _stageWeight = weight;
        _dispatcher.Invoke(() =>
        {
            CurrentStage = stageName;
            StageProgress = 0;
        });
    }

    private IProgress<double> CreateStageProgress(string stageName, double weight)
    {
        _stageWeight = weight;
        return new Progress<double>(p => _dispatcher.Invoke(() =>
        {
            CurrentStage = stageName;
            StageProgress = p * 100;
            TotalProgress = (_completedWeight + p * _stageWeight) * 100;
        }));
    }

    private void CompleteStage()
    {
        _completedWeight += _stageWeight;
        _dispatcher.Invoke(() =>
        {
            StageProgress = 100;
            TotalProgress = _completedWeight * 100;
        });
    }

    [RelayCommand]
    private void CancelProcessing()
    {
        _cts?.Cancel();
        StatusMessage = "取消中...";
        CurrentStage = "取消中";
        AppendLog("用户取消操作");
    }

    [RelayCommand]
    private void OpenOutputFolder()
    {
        if (Directory.Exists(OutputFolder))
        {
            Process.Start(new ProcessStartInfo("explorer.exe", OutputFolder) { UseShellExecute = true });
        }
    }

    private void AppendLog(string message)
    {
        var time = DateTime.Now.ToString("HH:mm:ss");
        _dispatcher.Invoke(() => LogText += $"[{time}] {message}\n");
    }
}

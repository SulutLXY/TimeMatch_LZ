using System.IO;
using System.Windows;
using TimeMatch.Wpf.ViewModels;

namespace TimeMatch.Wpf;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private void SourceFolder_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;

        var files = (string[]?)e.Data.GetData(DataFormats.FileDrop);
        if (files == null || files.Length == 0) return;

        var path = files[0];
        if (File.Exists(path))
            path = Path.GetDirectoryName(path) ?? path;

        if (DataContext is MainViewModel vm)
        {
            vm.SourceFolder = path;
        }
    }
}

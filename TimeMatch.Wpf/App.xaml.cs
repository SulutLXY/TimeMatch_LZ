using System.Windows;
using TimeMatch.Wpf.Services;
using TimeMatch.Wpf.ViewModels;

namespace TimeMatch.Wpf;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var licenseService = new LicenseService();

        // 优先尝试本地验证
        var result = licenseService.VerifyLocal();

        if (!result.IsValid)
        {
            // 验证失败，弹出授权窗口
            var viewModel = new LicenseViewModel(licenseService);
            var licenseWindow = new LicenseWindow(viewModel);

            if (licenseWindow.ShowDialog() != true)
            {
                Shutdown();
                return;
            }
        }

        // 授权通过，显示主窗口
        var mainWindow = new MainWindow();
        mainWindow.Show();
    }
}

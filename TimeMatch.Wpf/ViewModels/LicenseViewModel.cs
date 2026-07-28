using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TimeMatch.Wpf.Services;

namespace TimeMatch.Wpf.ViewModels;

public partial class LicenseViewModel : ObservableObject
{
    private readonly LicenseService _licenseService;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanVerify))]
    private string _licenseCode = string.Empty;

    [ObservableProperty]
    private string _message = string.Empty;

    [ObservableProperty]
    private string _machineCode = MachineCodeService.GetMachineCode();

    [ObservableProperty]
    private bool _isVerified;

    public bool CanVerify => !string.IsNullOrWhiteSpace(LicenseCode);

    public LicenseViewModel()
    {
        _licenseService = new LicenseService();
        LicenseCode = _licenseService.GetDefaultLicenseCode();
    }

    public LicenseViewModel(LicenseService licenseService)
    {
        _licenseService = licenseService;
        LicenseCode = _licenseService.GetDefaultLicenseCode();
    }

    [RelayCommand(CanExecute = nameof(CanVerify))]
    private void Verify()
    {
        var result = _licenseService.VerifyLocal(LicenseCode.Trim());

        if (!result.IsValid)
        {
            Message = $"授权失败：{result.Message}";
            MessageBox.Show(Message, "授权失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        Message = $"授权成功：{result.LicenseCode}";
        IsVerified = true;
        VerifySucceeded?.Invoke(this, System.EventArgs.Empty);
    }

    public event System.EventHandler? VerifySucceeded;

    partial void OnLicenseCodeChanged(string value) => VerifyCommand.NotifyCanExecuteChanged();
}

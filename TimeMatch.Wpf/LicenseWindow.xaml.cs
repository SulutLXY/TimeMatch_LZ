using System;
using System.Windows;
using TimeMatch.Wpf.ViewModels;

namespace TimeMatch.Wpf;

public partial class LicenseWindow : Window
{
    public LicenseWindow()
    {
        InitializeComponent();
        DataContext = new LicenseViewModel();
        WireEvents();
    }

    public LicenseWindow(LicenseViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        WireEvents();
    }

    private void WireEvents()
    {
        if (DataContext is LicenseViewModel vm)
        {
            vm.VerifySucceeded += OnVerifySucceeded;
            Closed += (s, e) => vm.VerifySucceeded -= OnVerifySucceeded;
        }
    }

    private void OnVerifySucceeded(object? sender, EventArgs e)
    {
        DialogResult = true;
        Close();
    }
}

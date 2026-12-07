using System.Globalization;
using System.Windows;
using FrameBench.Models;
using FrameBench.ViewModels;
using Microsoft.Win32;

namespace FrameBench.Views;

/// <summary>백업·복원에서 파일과 보호 방법을 선택하고 ViewModel의 작업 상태를 표시한다.</summary>
public partial class ProtectedSettingsWindow : Window
{
    private readonly ProtectedSettingsViewModel _model;

    /// <summary>메인 작업 공간을 공유하는 설정 ViewModel을 연결한다.</summary>
    internal ProtectedSettingsWindow(ProtectedSettingsViewModel model)
    {
        _model = model;
        InitializeComponent();
        DataContext = model;
    }

    /// <summary>선택한 암호와 내보낼 파일 경로를 백업 ViewModel에 전달한다.</summary>
    private async void Export(object sender, RoutedEventArgs e)
    {
        if (AskPassword("백업 암호 설정", true) is not string password)
        {
            return;
        }

        string date = DateTime.Today.ToString("yyMMdd", CultureInfo.InvariantCulture);
        var target = new SaveFileDialog
        {
            FileName = $"FrameBench_설정백업_{date}.fb-backup",
            Filter = "FrameBench 암호화 백업|*.fb-backup"
        };

        if (target.ShowDialog(this) != true)
        {
            return;
        }

        IsEnabled = false;
        try
        {
            await _model.ExportAsync(target.FileName, password);
        }
        finally
        {
            IsEnabled = true;
        }
    }

    /// <summary>백업 내용을 안내하고 사용자가 승인하면 ViewModel에 복원을 요청한다.</summary>
    private async void Restore(object sender, RoutedEventArgs e)
    {
        var file = new OpenFileDialog { Filter = "FrameBench 암호화 백업|*.fb-backup" };
        if (file.ShowDialog(this) != true || AskPassword("백업 암호 확인", false) is not string password)
        {
            return;
        }

        IsEnabled = false;
        WorkspaceState? state;
        try
        {
            state = await _model.ReadBackupAsync(file.FileName, password);
        }
        finally
        {
            IsEnabled = true;
        }

        if (state is null)
        {
            return;
        }

        string contents = $"구역 {state.Regions?.Length ?? 0}개와 프리셋 {state.Presets?.Length ?? 0}개를 복원할까요?";
        if (MessageBox.Show(this, contents, "백업 확인 · 복원", MessageBoxButton.YesNo,
                MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
        {
            _model.Restore(state);
        }
        else
        {
            _model.CancelRestore();
        }
    }

    /// <summary>기존 보호 설정 창에서 사용자가 선택한 암호 또는 복구키를 받는다.</summary>
    private string? AskPassword(string title, bool newBackup)
    {
        var dialog = new BackupProtectionWindow(newBackup) { Owner = this, Title = title };
        return dialog.ShowDialog() == true ? dialog.Secret : null;
    }

    /// <summary>설정 창을 닫는다.</summary>
    private void CloseSettings(object sender, RoutedEventArgs e) => Close();
}
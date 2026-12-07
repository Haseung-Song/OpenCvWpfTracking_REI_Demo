using System.IO;
using System.Security.Cryptography;
using System.Windows;
using Microsoft.Win32;

namespace FrameBench.Views;

/// <summary>원래 백업 보호 창에서 암호 또는 개인 복구키를 받는다.</summary>
public partial class BackupProtectionWindow : Window
{
    private readonly bool _creating;
    private string? _recoverySecret;

    public string? Secret { get; private set; }

    /// <summary>내보내기와 복원에 필요한 입력 항목을 표시한다.</summary>
    public BackupProtectionWindow(bool creating)
    {
        _creating = creating;
        InitializeComponent();
        HeadingText.Text = creating ? "백업 보호 설정" : "백업 잠금 해제";
        InstructionText.Text = creating ? "백업을 보호할 방식을 선택하세요." : "내보낼 때 선택한 암호 또는 복구키를 입력하세요.";
        PasswordHintText.Text = creating ? "8자 이상 입력하세요." : "저장할 때 설정한 암호를 입력하세요.";
        KeyHintText.Text = "개인 데모의 복구키 파일을 선택하세요.";
        CreateKeyButton.Visibility = creating ? Visibility.Visible : Visibility.Collapsed;
        IncludePanoramas.IsEnabled = false;
        if (!creating)
        {
            ConfirmationRow.Height = new GridLength(0);
            ConfirmPassword.Visibility = Visibility.Collapsed;
            VisibleConfirmPassword.Visibility = Visibility.Collapsed;
            ConfirmationLabel.Visibility = Visibility.Collapsed;
        }

        UsePassword.IsChecked = true;
        BackupPassword.Focus();
    }

    /// <summary>선택한 보호 방식에 필요한 입력 영역을 표시한다.</summary>
    private void ProtectionMode_Changed(object sender, RoutedEventArgs e)
    {
        if (PasswordPanel is null || KeyPanel is null)
        {
            return;
        }

        PasswordPanel.Visibility = UsePassword.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        KeyPanel.Visibility = UsePassword.IsChecked == true ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>암호 입력과 화면 표시 모드를 서로 맞춘다.</summary>
    private void ShowPassword_Changed(object sender, RoutedEventArgs e)
    {
        bool show = ShowPasswordCheckBox.IsChecked == true;
        if (show)
        {
            VisibleBackupPassword.Text = BackupPassword.Password;
            VisibleConfirmPassword.Text = ConfirmPassword.Password;
        }
        else
        {
            BackupPassword.Password = VisibleBackupPassword.Text;
            ConfirmPassword.Password = VisibleConfirmPassword.Text;
            VisibleBackupPassword.Clear();
            VisibleConfirmPassword.Clear();
        }

        BackupPassword.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
        VisibleBackupPassword.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (_creating)
        {
            ConfirmPassword.Visibility = show ? Visibility.Collapsed : Visibility.Visible;
            VisibleConfirmPassword.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// <summary>새 암호화 백업에 사용할 고유한 복구키 파일을 작성한다.</summary>
    private void CreateKey_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog { Filter = "개인 데모 복구키|*.fb-key", FileName = "FrameBench_복구키.fb-key" };
        if (dialog.ShowDialog(this) == true)
        {
            try
            {
                byte[] key = RandomNumberGenerator.GetBytes(32);
                File.WriteAllBytes(dialog.FileName, key);
                _recoverySecret = Convert.ToBase64String(key);
                CryptographicOperations.ZeroMemory(key);
                KeyFileText.Text = Path.GetFileName(dialog.FileName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                StatusText.Text = "복구키 파일을 작성할 수 없습니다.";
            }
        }
    }

    /// <summary>사용자가 지정한 복구키 파일을 읽고 유효한 크기인지 검사한다.</summary>
    private void ChooseKey_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = "개인 데모 복구키|*.fb-key" };
        if (dialog.ShowDialog(this) == true)
        {
            try
            {
                using var stream = File.OpenRead(dialog.FileName);
                if (stream.Length != 32)
                {
                    StatusText.Text = "유효한 복구키가 아닙니다.";
                    return;
                }

                byte[] key = new byte[32];
                stream.ReadExactly(key);
                _recoverySecret = Convert.ToBase64String(key);
                CryptographicOperations.ZeroMemory(key);
                KeyFileText.Text = Path.GetFileName(dialog.FileName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                StatusText.Text = "복구키 파일을 읽을 수 없습니다.";
            }
        }
    }

    /// <summary>암호를 확인하거나 지정한 복구키를 상위 설정 창에 반환한다.</summary>
    private void Continue_Click(object sender, RoutedEventArgs e)
    {
        if (UsePassword.IsChecked == true)
        {
            bool show = ShowPasswordCheckBox.IsChecked == true;
            string password = show ? VisibleBackupPassword.Text : BackupPassword.Password;
            string confirm = show ? VisibleConfirmPassword.Text : ConfirmPassword.Password;
            if (password.Length < (_creating ? 8 : 1) || (_creating && password != confirm))
            {
                StatusText.Text = "백업 암호와 확인 입력을 확인하세요.";
                return;
            }

            Secret = password;
        }
        else if (_recoverySecret is string key)
        {
            Secret = key;
        }
        else
        {
            StatusText.Text = "복구키 파일을 선택하세요.";
            return;
        }

        DialogResult = true;
    }
}
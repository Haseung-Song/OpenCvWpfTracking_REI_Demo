using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace FrameBench.Views;

public partial class MainWindow
{
    private Process? _detectorTest;

    /// <summary>배포 폴더에서 독립 FireCandidateValidator를 한 번만 실행한다.</summary>
    private void OpenAiTestProgram(object sender, RoutedEventArgs e)
    {
        if (_detectorTest is { HasExited: false })
        {
            return;
        }

        _detectorTest?.Dispose();
        _detectorTest = null;

        string folder = Path.Combine(AppContext.BaseDirectory, "FireCandidateValidator");
        string executable = Path.Combine(folder, "FireCandidateValidator.exe");
        if (!File.Exists(executable))
        {
            MessageBox.Show(this, "FireCandidateValidator 실행 파일을 찾을 수 없습니다.", "TEST PROGRAM", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            _detectorTest = Process.Start(new ProcessStartInfo(executable)
            {
                WorkingDirectory = folder,
                UseShellExecute = false
            });
        }
        catch (Win32Exception)
        {
            MessageBox.Show(this, "FireCandidateValidator를 시작할 수 없습니다.", "TEST PROGRAM", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}

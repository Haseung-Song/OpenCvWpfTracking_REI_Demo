using System.Windows;
using FrameBench.Services;

namespace FrameBench.Views;

/// <summary>메인 화면의 소유 창을 기준으로 확인 및 오류 대화상자를 표시한다.</summary>
internal sealed class MainWindowInteraction(Window owner) : IMainWindowInteraction
{
    /// <summary>전체 프리셋 삭제 여부를 확인한다.</summary>
    public bool ConfirmPresetDeletion() =>
        MessageBox.Show(owner, "프리셋을 모두 삭제할까요?", "프리셋 확인",
            MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    /// <summary>저장 실패 메시지를 메인 창에 연결한다.</summary>
    public void ShowSettingsError(string message) =>
        MessageBox.Show(owner, message, "설정 저장 오류", MessageBoxButton.OK, MessageBoxImage.Error);
}
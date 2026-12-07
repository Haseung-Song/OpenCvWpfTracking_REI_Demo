namespace FrameBench.Services;

/// <summary>ViewModel이 화면 구현에 직접 의존하지 않고 사용자에게 확인을 받는 계약이다.</summary>
internal interface IMainWindowInteraction
{
    /// <summary>사용자가 전체 프리셋 삭제를 승인했는지 확인한다.</summary>
    bool ConfirmPresetDeletion();

    /// <summary>로컬 설정 저장에 실패했음을 알린다.</summary>
    void ShowSettingsError(string message);
}
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using FrameBench.Common;
using FrameBench.Models;
using FrameBench.Services;

namespace FrameBench.ViewModels;

/// <summary>설정 백업과 검증·복원의 상태 및 저장 오류를 관리한다.</summary>
internal sealed class ProtectedSettingsViewModel : ObservableBindingState
{
    private readonly WorkspaceViewModel _workspace;

    /// <summary>백업과 복원에 사용할 현재 작업 공간을 받는다.</summary>
    internal ProtectedSettingsViewModel(WorkspaceViewModel workspace)
    {
        _workspace = workspace;
        Set("StatusMessage", "작업을 선택하세요.");
        Set("ShowProgress", false);
        Set("ProgressPercent", 0d);
    }

    /// <summary>현재 스냅샷을 읽어 사용자가 선택한 파일에 암호화한다.</summary>
    internal async Task ExportAsync(string path, string password)
    {
        Begin("백업을 작성하고 있습니다.");
        WorkspaceState state = _workspace.Snapshot();

        try
        {
            await Task.Run(() => WorkspaceBackup.Export(path, password, state));
            Finish("암호화 백업을 저장했습니다.");
        }
        catch (Exception ex) when (IsBackupError(ex))
        {
            Set("StatusMessage", "백업 파일을 작성할 수 없습니다.");
        }
    }

    /// <summary>복원 가능한 백업인지 확인하고 디스크를 변경하기 전에 반환한다.</summary>
    internal async Task<WorkspaceState?> ReadBackupAsync(string path, string password)
    {
        Begin("백업 파일을 확인하고 있습니다.");
        try
        {
            return await Task.Run(() => WorkspaceBackup.Import(path, password));
        }
        catch (Exception ex) when (IsBackupError(ex))
        {
            Set("StatusMessage", "백업을 복원할 수 없습니다. 파일 형식과 암호를 확인하세요.");
            return null;
        }
    }

    /// <summary>사용자가 확인한 설정을 저장하며 실패 시 기존 작업 공간을 복구한다.</summary>
    internal void Restore(WorkspaceState state)
    {
        WorkspaceState before = _workspace.Snapshot();
        _workspace.Replace(state);

        try
        {
            _workspace.Save();
            Finish("백업에서 구역과 프리셋을 복원했습니다.");
        }
        catch (Exception ex) when (IsBackupError(ex))
        {
            _workspace.Replace(before);
            Set("StatusMessage", "백업 설정을 저장할 수 없습니다.");
        }
    }

    /// <summary>복원 대기 상태를 취소 상태로 변경한다.</summary>
    internal void CancelRestore() => Set("StatusMessage", "복원을 취소했습니다.");

    /// <summary>백업 조작의 시작 상태를 표시한다.</summary>
    private void Begin(string status)
    {
        Set("ProgressPercent", 0d);
        Set("ShowProgress", true);
        Set("StatusMessage", status);
    }

    /// <summary>백업 조작 완료 상태를 표시한다.</summary>
    private void Finish(string status)
    {
        Set("ProgressPercent", 100d);
        Set("StatusMessage", status);
    }

    /// <summary>파일 경로와 복호화 읽기에서 사용자에게 안내할 정상 실패를 구분한다.</summary>
    private static bool IsBackupError(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or InvalidDataException or CryptographicException or JsonException;
}
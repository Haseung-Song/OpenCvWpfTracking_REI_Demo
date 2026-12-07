using System.IO;
using System.Text.Json;
using FrameBench.Models;

namespace FrameBench.Services;

/// <summary>
/// 카메라 구역과 프리셋을 사용자별 JSON 파일에 보존한다.
/// </summary>
public sealed class WorkspaceStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true
    };

    private readonly string _path;

    /// <summary>
    /// 사용자 설정 저장 경로를 받는다.
    /// </summary>
    public WorkspaceStore(string path)
    {
        _path = Path.GetFullPath(path);
    }

    /// <summary>
    /// 현재 작업 공간을 읽는다. 초기 실행에서는 빈 상태를 만든다.
    /// </summary>
    public WorkspaceState Load()
    {
        if (!File.Exists(_path))
        {
            return new WorkspaceState([], []);
        }

        using var stream = File.OpenRead(_path);

        return JsonSerializer.Deserialize<WorkspaceState>(stream, Options)
               ?? throw new JsonException("저장된 작업 공간에 데이터가 없습니다.");
    }

    /// <summary>
    /// 새 파일 작성이 끝나면 기존 설정을 교체한다.
    /// </summary>
    public void Save(WorkspaceState state)
    {
        string directory = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(directory);

        string stagedPath = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");

        try
        {
            using (var stream = File.Create(stagedPath))
            {
                JsonSerializer.Serialize(stream, state, Options);
            }

            File.Move(stagedPath, _path, overwrite: true);
        }
        finally
        {
            File.Delete(stagedPath);
        }
    }
}

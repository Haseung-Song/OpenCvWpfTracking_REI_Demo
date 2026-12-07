using System.Collections.ObjectModel;
using FrameBench.Models;
using FrameBench.Services;

namespace FrameBench.ViewModels;

/// <summary>
/// 영상 창에서 편집할 구역과 프리셋을 관리한다.
/// </summary>
public sealed class WorkspaceViewModel
{
    private readonly WorkspaceStore _store;

    public ObservableCollection<Region> Regions { get; } = [];

    public ObservableCollection<Preset> Presets { get; } = [];

    public ICameraControl Camera { get; }

    public OpticalCenter? EoOpticalCenter { get; set; }

    public OpticalCenter? IrOpticalCenter { get; set; }

    /// <summary>
    /// 카메라 제어 계약과 로컬 저장소를 화면 상태에 연결한다.
    /// </summary>
    public WorkspaceViewModel(ICameraControl camera, WorkspaceStore store)
    {
        Camera = camera;
        _store = store;
    }

    /// <summary>
    /// 유효한 구역과 프리셋을 복원한다.
    /// </summary>
    public void Load()
    {
        Replace(_store.Load());
    }

    /// <summary>읽은 작업 공간을 검증하여 현재 편집 목록에 적용한다.</summary>
    public void Replace(WorkspaceState state)
    {
        Regions.Clear();
        Presets.Clear();
        EoOpticalCenter = state.EoOpticalCenter is { IsValid: true } eo ? eo : null;
        IrOpticalCenter = state.IrOpticalCenter is { IsValid: true } ir ? ir : null;

        foreach (Region region in (state.Regions ?? []).OfType<Region>().Where(item => item.IsValid))
        {
            Regions.Add(region);
        }

        foreach (Preset preset in (state.Presets ?? []).OfType<Preset>().Where(item => item.IsValid))
        {
            Presets.Add(preset);
        }
    }

    /// <summary>
    /// 편집된 구역과 프리셋을 파일에 저장한다.
    /// </summary>
    public void Save() => _store.Save(Snapshot());

    /// <summary>현재 구역과 프리셋을 별도의 저장 가능한 상태로 반환한다.</summary>
    public WorkspaceState Snapshot() => new(Regions.ToArray(), Presets.ToArray(), EoOpticalCenter, IrOpticalCenter);
}

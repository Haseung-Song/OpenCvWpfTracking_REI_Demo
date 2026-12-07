using System.Windows;
using FrameBench.Models;

namespace FrameBench.ViewModels;

/// <summary>구역 설정 창의 채널, 모의 캡처 위치와 편집본을 관리한다.</summary>
public sealed class ZoneEditorViewModel
{
    private readonly Dictionary<Channel, CameraPose> _poses;
    private readonly Preset[] _presets;
    private readonly List<Region> _regions;
    private Region? _redraw;

    public Channel Channel { get; private set; }

    public CameraPose CapturePose { get; private set; }

    public IReadOnlyList<Region> Regions => _regions;

    public IEnumerable<Preset> ChannelPresets => _presets.Where(point => point.Channel == Channel);

    public IEnumerable<Region> ChannelScenes => _regions.Where(region => region.Channel == Channel);

    /// <summary>장면 편집에 사용할 현재 채널별 자세와 등록 정보를 복사한다.</summary>
    public ZoneEditorViewModel(Channel channel, CameraPose eo, CameraPose ir, IEnumerable<Region> regions,
        IEnumerable<Preset> presets)
    {
        _poses = new Dictionary<Channel, CameraPose> { [Channel.Visible] = eo, [Channel.Thermal] = ir };
        _presets = presets.ToArray();
        _regions = regions.ToList();
        SelectChannel(channel);
    }

    /// <summary>선택한 채널의 현재 위치를 구역 캡처 기준으로 선택한다.</summary>
    public void SelectChannel(Channel channel)
    {
        Channel = channel;
        CapturePose = _poses[channel];
        _redraw = null;
    }

    /// <summary>선택 프리셋의 자세를 새 모의 캡처 기준으로 지정한다.</summary>
    public void CapturePreset(Preset preset) => CapturePose = preset.Pose;

    /// <summary>새 구역 또는 기존 구역 다시 그리기에 사용할 모의 자세를 선택한다.</summary>
    public void BeginDrawing(Region? current, bool redraw)
    {
        _redraw = redraw ? current : null;
        CapturePose = current?.ScenePose ?? CapturePose;
    }

    /// <summary>그린 경계를 검증한 뒤 새 장면을 추가하거나 다시 그린 장면을 교체한다.</summary>
    public Region? AddScene(Channel channel, Rect bounds, string kind, string target)
    {
        var region = new Region(channel, _redraw?.Name ?? $"탐지 구역 {_regions.Count + 1}",
            bounds.X, bounds.Y, bounds.Width, bounds.Height, CapturePose, kind, target);
        if (!region.IsValid)
        {
            return null;
        }

        int index = _redraw is Region old ? _regions.IndexOf(old) : -1;
        if (index >= 0)
        {
            _regions[index] = region;
        }
        else
        {
            _regions.Add(region);
        }

        _redraw = null;
        return region;
    }

    /// <summary>선택한 장면을 새 구역 유형과 탐지 대상으로 교체한다.</summary>
    public Region Edit(Region scene, string kind, string target)
    {
        Region edited = scene with { Kind = kind, Target = target };
        _regions[_regions.IndexOf(scene)] = edited;
        return edited;
    }

    /// <summary>선택한 장면과 구역을 편집본에서 삭제한다.</summary>
    public void Delete(Region scene) => _regions.Remove(scene);
}
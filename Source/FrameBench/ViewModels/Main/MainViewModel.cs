using System.Globalization;
using System.IO;
using System.Text.Json;
using FrameBench.Common;
using FrameBench.Models;
using FrameBench.Services;

namespace FrameBench.ViewModels;

/// <summary>관제 화면의 상태와 명령을 카메라 제어 및 설정 저장소에 연결한다.</summary>
internal sealed partial class MainViewModel : ObservableBindingState
{
    private readonly WorkspaceViewModel _workspace;
    private readonly IMainWindowInteraction _interaction;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Dictionary<Channel, VideoInput> _inputs = new()
    {
        [Channel.Visible] = VideoInput.Off,
        [Channel.Thermal] = VideoInput.Off
    };

    private Channel _channel;
    private bool _connected;
    private bool _closing;
    private bool _refreshing;
    private Preset[] _scan = [];
    private int _scanIndex;
    private DateTime _nextScan;

    internal event Action<Channel, VideoInput>? VideoInputChanged;

    internal Channel ActiveChannel => _channel;

    internal bool IsConnected => _connected;

    internal bool ShowRegions { get; set; }

    internal IEnumerable<Region> Regions => _workspace.Regions;

    internal IEnumerable<Preset> PanoramaPresets => _workspace.Presets.Where(item => item.Channel == _channel);

    private CancellationToken Session => _lifetime.Token;

    private ICameraControl Camera => _workspace.Camera;

    /// <summary>저장 상태와 제어 서비스, 사용자 확인 창을 주입받아 명령을 구성한다.</summary>
    internal MainViewModel(WorkspaceViewModel workspace, IMainWindowInteraction interaction)
    {
        _workspace = workspace;
        _interaction = interaction;
        InitBindings();
    }

    /// <summary>로컬 작업 공간을 읽고 실패 시 화면 상태에 원인을 표시한다.</summary>
    internal void Load()
    {
        try
        {
            _workspace.Load();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Status("저장된 설정을 불러오지 못했습니다.");
        }
    }

    /// <summary>화면의 상태 조회와 모의 영상 이동을 종료한다.</summary>
    internal async Task CloseAsync()
    {
        _closing = true;
        _lifetime.Cancel();
        try
        {
            await Camera.StopAsync(Channel.Visible, CancellationToken.None);
            await Camera.StopAsync(Channel.Thermal, CancellationToken.None);
        }
        finally
        {
            _lifetime.Dispose();
        }
    }

    /// <summary>스캔을 한 단계 진행하고 EO·IR의 현재 자세를 반환한다.</summary>
    internal async Task<(CameraPose Visible, CameraPose Thermal)?> RefreshAsync()
    {
        if (_refreshing || _closing)
        {
            return null;
        }

        _refreshing = true;

        try
        {
            if (_scan.Length > 0 && DateTime.UtcNow >= _nextScan)
            {
                Preset point = _scan[_scanIndex];
                _scanIndex = (_scanIndex + 1) % _scan.Length;
                _nextScan = DateTime.UtcNow.AddSeconds(Math.Clamp(Number("PresetScanDelay", 2), 1, 60));
                await Camera.SetPoseAsync(point.Channel, point.Pose, Session);
                Status($"AUTO SCAN · {point.Label}");
            }

            await UpdateShortcutLensAsync();
            CameraPose eo = await Camera.ReadPoseAsync(Channel.Visible, Session);
            CameraPose ir = await Camera.ReadPoseAsync(Channel.Thermal, Session);

            if (_closing)
            {
                return null;
            }

            CameraPose current = _channel == Channel.Thermal ? ir : eo;
            Set("EoZoomRatioOverlayText", $"{eo.Zoom:0.00}×");
            Set("IrZoomRatioOverlayText", $"{ir.Zoom:0.00}×");
            Set("CurrentPanText", $"{current.Pan:0.0}°");
            Set("CurrentTiltText", $"{current.Tilt:0.0}°");
            Set("CurrentPresetSnapshotText",
                $"{ChannelNames.Get(_channel)}   PAN {current.Pan:0.0}°   TILT {current.Tilt:0.0}°   ZOOM {current.Zoom:0.00}×");
            UpdatePanTiltSpeedDisplay(current);
            foreach (string scope in new[] { "Rooftop", "Environment" })
            {
                Set(scope + "EoZoomStatusText", $"{eo.Zoom:0.00}×");
                Set(scope + "IrZoomStatusText", $"{ir.Zoom:0.00}×");
                Set(scope + "EoFocusStatusText", $"{eo.Focus:0.0}");
                Set(scope + "IrFocusStatusText", $"{ir.Focus:0.0}");
            }

            return (eo, ir);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            _refreshing = false;
        }
    }

    /// <summary>현재 입력이 켜진 모의 카메라인지 확인한다.</summary>
    internal bool IsControlAvailable(Channel channel)
    {
        if (_connected && _inputs[channel] == VideoInput.Simulated)
        {
            return true;
        }

        Status("모의 영상으로 전환한 뒤 카메라를 조작하세요.");
        return false;
    }

    /// <summary>기존 채널의 이동을 정지한 뒤 조작할 채널을 변경한다.</summary>
    internal async Task SelectChannelAsync(Channel channel)
    {
        await StopDirectionalMoveAsync();
        _channel = channel;
        UpdatePanTiltSpeedDisplay(await Camera.ReadPoseAsync(channel, Session));
    }

    /// <summary>영상 뷰포트 내부 좌표 차이를 카메라의 이동 각도에 적용한다.</summary>
    internal async Task CenterAsync(double horizontal, double vertical)
    {
        if (Read("IsVideoClickCenterEnabled", true) && _inputs[_channel] == VideoInput.Simulated)
        {
            await SetPoseAsync(_channel, pose => pose with
            {
                Pan = pose.Pan + horizontal * 34 / pose.Zoom,
                Tilt = pose.Tilt + vertical * 21 / pose.Zoom
            });
        }
    }

    /// <summary>선택한 채널의 기존 이동을 멈추고 로컬 영상 모드로 전환한다.</summary>
    internal async Task UseLocalVideoAsync(Channel channel)
    {
        await StopAsync();
        await Camera.StopAsync(channel, Session);
        if (!_connected)
        {
            await ConnectAsync();
        }

        SetVideoPower(channel, true);
        _inputs[channel] = VideoInput.LocalFile;
    }

    /// <summary>로컬 영상을 닫고 연결된 채널을 모의 영상 모드로 복구한다.</summary>
    internal void UseSimulatedVideo(Channel channel)
    {
        if (_connected && _inputs[channel] != VideoInput.Off)
        {
            SetVideoPower(channel, true);
        }
    }

    /// <summary>영상 재생 상태와 실패 후의 모의 영상 복귀 상태를 반영한다.</summary>
    internal void UpdateMediaStatus(Channel channel, bool isDemo, string status)
    {
        if (_inputs[channel] != VideoInput.Off)
        {
            _inputs[channel] = isDemo ? VideoInput.Simulated : VideoInput.LocalFile;
        }

        Set(channel == Channel.Visible ? "EoStatusText" : "IrStatusText", status);
    }

    /// <summary>기존 렌즈 조작에 따라 선택한 채널의 배율 또는 초점을 갱신한다.</summary>
    internal Task AdjustLensAsync(Channel channel, string action) => SetPoseAsync(channel, pose => action switch
    {
        "ZoomIn" => pose with { Zoom = pose.Zoom + .25 },
        "ZoomOut" => pose with { Zoom = pose.Zoom - .25 },
        "FocusNear" => pose with { Focus = pose.Focus - .5 },
        "FocusFar" => pose with { Focus = pose.Focus + .5 },
        _ => pose with { Focus = 0 }
    });

    /// <summary>디지털 줌의 모의 배율을 선택한 채널에 설정한다.</summary>
    internal Task SetDigitalZoomAsync(Channel channel, bool enabled) =>
        SetPoseAsync(channel, old => old with { Zoom = enabled ? Math.Max(old.Zoom, 1.5) : 1 });

    /// <summary>자동 초점 상태를 조회하거나 선택한 모의 초점을 초기화한다.</summary>
    internal async Task AdjustFocusAsync(Channel channel, bool query, bool off)
    {
        string field = channel == Channel.Visible ? "EoAutoFocusStatusText" : "IrAutoFocusStatusText";
        if (query)
        {
            CameraPose pose = await Camera.ReadPoseAsync(channel, Session);
            Set(field, $"FOCUS {pose.Focus:0.0}");
        }
        else if (off)
        {
            Set(field, "AF OFF");
        }
        else
        {
            await SetPoseAsync(channel, old => old with { Focus = 0 });
            Set(field, "AF OK");
        }
    }

    /// <summary>모의 동기화 이동을 정지하고 화면 상태를 초기화한다.</summary>
    internal async Task ResetSyncAsync()
    {
        await StopAsync();
        Set("ZoomSyncStatusText", "READY");
    }

    /// <summary>두 채널의 기준 자세와 장면 목록으로 구역 편집 상태를 구성한다.</summary>
    internal async Task<ZoneEditorViewModel> CreateZoneEditorAsync()
    {
        if (_connected)
        {
            await StopAsync();
        }
        CameraPose eo = await Camera.ReadPoseAsync(Channel.Visible, Session);
        CameraPose ir = await Camera.ReadPoseAsync(Channel.Thermal, Session);

        return new ZoneEditorViewModel(_channel, eo, ir, _workspace.Regions, _workspace.Presets);
    }

    /// <summary>구역 편집본이 저장에 실패하면 이전 상태를 복구한다.</summary>
    internal void SaveRegions(IEnumerable<Region> regions)
    {
        Region[] previous = _workspace.Regions.ToArray();
        ReplaceRegions(regions);
        if (!Save())
        {
            ReplaceRegions(previous);
        }
    }

    /// <summary>선택한 채널의 현재 모의 자세를 보정 도구에 전달한다.</summary>
    internal ValueTask<CameraPose> ReadCalibrationPoseAsync(Channel channel) => Camera.ReadPoseAsync(channel, Session);

    /// <summary>사용자가 저장한 영상 중심을 반환하고 초기 상태는 화면 정중앙으로 표시한다.</summary>
    internal OpticalCenter GetOpticalCenter(Channel channel) =>
        (channel == Channel.Visible ? _workspace.EoOpticalCenter : _workspace.IrOpticalCenter) ?? OpticalCenter.Default;

    /// <summary>보정 중심을 사용자 설정에 저장하고 쓰기 실패 시 변경을 되돌린다.</summary>
    internal bool SaveOpticalCenter(Channel channel, OpticalCenter center)
    {
        OpticalCenter? previous = channel == Channel.Visible ? _workspace.EoOpticalCenter : _workspace.IrOpticalCenter;
        AssignOpticalCenter(channel, center);
        if (Save())
        {
            return true;
        }

        AssignOpticalCenter(channel, previous);
        return false;
    }

    /// <summary>지정한 EO 또는 IR 채널에 보정 중심을 연결한다.</summary>
    private void AssignOpticalCenter(Channel channel, OpticalCenter? center)
    {
        if (channel == Channel.Visible)
        {
            _workspace.EoOpticalCenter = center;
        }
        else
        {
            _workspace.IrOpticalCenter = center;
        }
    }

    /// <summary>백업 화면에 동일한 작업 공간 상태를 연결한다.</summary>
    internal ProtectedSettingsViewModel CreateSettings() => new(_workspace);

    /// <summary>프리셋과 구역을 저장하고 쓰기 실패를 사용자에게 알린다.</summary>
    private bool Save()
    {
        try
        {
            _workspace.Save();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _interaction.ShowSettingsError("사용자 설정 폴더에 저장할 수 없습니다.");
            return false;
        }
    }

    /// <summary>구역 컬렉션에 새 편집 상태를 적용한다.</summary>
    private void ReplaceRegions(IEnumerable<Region> regions)
    {
        _workspace.Regions.Clear();
        foreach (Region region in regions)
        {
            _workspace.Regions.Add(region);
        }
    }

    /// <summary>기존 운용 화면과 프리셋 카드에 상태 문구를 표시한다.</summary>
    private void Status(string message)
    {
        Set("PresetCommandStatusText", message);
        Set("HomeZeroStatusText", message);
        Set("ControlLockMessage", message);
    }

    /// <summary>기존 입력의 표시값을 유한한 수치로 파싱한다.</summary>
    private double Number(string name, double fallback)
    {
        string? value = Convert.ToString(Read<object?>(name, null), CultureInfo.CurrentCulture);
        return double.TryParse(value, NumberStyles.Float, CultureInfo.CurrentCulture, out double parsed) && double.IsFinite(parsed)
            ? parsed : fallback;
    }

    private sealed record VideoOption(string DisplayName);
}
using System.Diagnostics;
using FrameBench.Models;

namespace FrameBench.ViewModels;

internal sealed partial class MainViewModel
{
    private (Channel Channel, int Zoom, int Focus, long Timestamp)? _shortcutLens;
    private bool _panoramaRunning;

    internal bool IsManualInputLocked => _panoramaRunning || _scan.Length > 0;

    internal int PanoramaRows => Math.Clamp(Read("SelectedPanoramaCaptureOptionIndex", 1), 0, 4) + 1;

    /// <summary>촬영 범위와 예상 프레임 수를 동시에 갱신한다.</summary>
    internal void UpdateCaptureRange(int selectedIndex)
    {
        Set("SelectedPanoramaCaptureOptionIndex", selectedIndex);
        Set("SelectedPanoramaCaptureSummary", $"TILT {PanoramaRows * 12}° / {PanoramaRows * 36} FRAMES");
    }

    /// <summary>모의 파노라마가 실행되는 동안 수동 입력을 잠그고 기존 안내창을 켠다.</summary>
    internal async Task StartPanoramaCaptureAsync()
    {
        await StopAsync();
        _panoramaRunning = true;
        Set("ControlLockTitle", "PANORAMA CAPTURE");
        Set("ControlLockMessage", "모의 파노라마 촬영 중");
        Set("IsPanoramaCaptureRunning", true);
        Set("IsOperationLockOverlayVisible", true);
    }

    /// <summary>처리한 프레임 수를 기존 상태 안내창에 표시한다.</summary>
    internal void UpdatePanoramaMessage(string message) => Set("ControlLockMessage", message);

    /// <summary>완료 또는 취소 시 상태 안내창을 닫고 수동 입력을 복구한다.</summary>
    internal void EndPanoramaCapture()
    {
        _panoramaRunning = false;
        Set("IsPanoramaCaptureRunning", false);
        Set("IsOperationLockOverlayVisible", false);
        Set("ControlLockTitle", "");
        Set("ControlLockMessage", "");
    }

    /// <summary>방향과 속도 슬라이더 값으로 정규화한 이동을 제어부에 전달한다.</summary>
    public async Task BeginDirectionAsync(string? direction)
    {
        (int pan, int tilt) = direction switch
        {
            "UpLeft" => (-1, 1), "Up" => (0, 1), "UpRight" => (1, 1),
            "Left" => (-1, 0), "Right" => (1, 0),
            "DownLeft" => (-1, -1), "Down" => (0, -1), "DownRight" => (1, -1),
            _ => (0, 0)
        };
        await BeginDirectionalMoveAsync(pan, tilt);
    }

    /// <summary>두 축의 방향과 현재 속도를 모의 팬·틸트에 적용한다.</summary>
    internal async Task BeginDirectionalMoveAsync(int pan, int tilt)
    {
        Channel channel = _channel;
        if (IsManualInputLocked || !IsControlAvailable(channel))
        {
            return;
        }

        CameraPose pose = await Camera.ReadPoseAsync(channel, Session);
        double speed = EffectivePanTiltSpeed(channel, pose, ConfiguredPanTiltSpeed) / 60d;
        await Camera.StartMoveAsync(channel, pan * speed, tilt * speed, Session);
    }

    private int ConfiguredPanTiltSpeed => (int)Math.Round(Math.Clamp(Number("PanTiltSpeedLevel", 30), 1, 60));

    /// <summary>설정 속도와 활성 채널의 배율을 기준으로 모의 이동에 적용할 속도를 계산한다.</summary>
    private int EffectivePanTiltSpeed(Channel channel, CameraPose pose, int configuredSpeed)
    {
        if (!_connected || !Read("IsFovSpeedEnabled", true))
        {
            return configuredSpeed;
        }

        string key = channel == Channel.Thermal ? "Ir" : "Eo";
        double exponent = Math.Clamp(Number(key + "SpeedExponent", 1), 1, 4);
        double minimum = Math.Clamp(Number(key + "MinimumSpeed", 1), 1, configuredSpeed);
        return (int)Math.Round(Math.Clamp(configuredSpeed / Math.Pow(pose.Zoom, exponent), minimum, configuredSpeed));
    }

    /// <summary>현재 제어 채널과 설정·적용 속도를 속도 카드에 표시한다.</summary>
    private void UpdatePanTiltSpeedDisplay(CameraPose pose)
    {
        int configured = ConfiguredPanTiltSpeed;
        int effective = EffectivePanTiltSpeed(_channel, pose, configured);
        Set("EffectivePanTiltSpeedLevel", effective);
        Set("PanTiltSpeedDisplayText", $"SET : {configured} / ACTIVE({ChannelNames.Get(_channel)}) : {effective} / 60");
    }

    /// <summary>현재 모의 카메라 이동과 자동 스캔을 멈춘다.</summary>
    public async Task StopAsync()
    {
        StopShortcutLens();
        await StopDirectionalMoveAsync();
    }

    /// <summary>팬·틸트와 자동 스캔을 정지하고 렌즈 상태는 유지한다.</summary>
    internal async Task StopDirectionalMoveAsync()
    {
        _scan = [];
        Set("IsPresetScanControlLocked", false);
        await Camera.StopAsync(_channel, Session);
    }

    /// <summary>속도 설정을 한 단계 조정한다.</summary>
    internal void StepShortcutSpeed(int delta) =>
        Set("PanTiltSpeedLevel", (double)Math.Clamp(ConfiguredPanTiltSpeed + delta, 1, 60));

    /// <summary>키를 누르는 동안 적용할 채널과 렌즈 방향을 기억한다.</summary>
    internal void StartShortcutLens(Channel channel, int zoom, int focus)
    {
        if (!IsManualInputLocked && IsControlAvailable(channel))
        {
            _shortcutLens = (channel, zoom, focus, Stopwatch.GetTimestamp());
        }
    }

    /// <summary>렌즈 키가 해제되면 이후 프레임의 배율과 초점 변경을 멈춘다.</summary>
    internal void StopShortcutLens() => _shortcutLens = null;

    /// <summary>경과 시간만큼 모의 영상 배율 또는 초점을 변경한다.</summary>
    private async Task UpdateShortcutLensAsync()
    {
        if (_shortcutLens is not { } input || IsManualInputLocked || _inputs[input.Channel] != VideoInput.Simulated)
        {
            return;
        }

        long now = Stopwatch.GetTimestamp();
        _shortcutLens = (input.Channel, input.Zoom, input.Focus, now);
        double seconds = Math.Min(Stopwatch.GetElapsedTime(input.Timestamp, now).TotalSeconds, .2);
        CameraPose pose = await Camera.ReadPoseAsync(input.Channel, Session);
        await Camera.AdjustLensAsync(input.Channel, pose.Zoom + input.Zoom * seconds, pose.Focus + input.Focus * seconds * 2, Session);
    }

    /// <summary>선택한 자세 변경을 적용하면서 다른 축은 유지한다.</summary>
    private async Task SetPoseAsync(Channel channel, Func<CameraPose, CameraPose> change)
    {
        if (_panoramaRunning || !IsControlAvailable(channel))
        {
            return;
        }

        await StopAsync();
        CameraPose current = await Camera.ReadPoseAsync(channel, Session);
        await Camera.SetPoseAsync(channel, change(current).Clamp(), Session);
    }

    /// <summary>반대 채널에 현재 기준 배율을 적용한다.</summary>
    public async Task SyncAsync()
    {
        Channel other = _channel == Channel.Visible ? Channel.Thermal : Channel.Visible;
        double zoom = (await Camera.ReadPoseAsync(_channel, Session)).Zoom;
        await SetPoseAsync(other, pose => pose with { Zoom = zoom });
        Set("ZoomSyncStatusText", $"SYNC · {zoom:0.00}×");
    }
}

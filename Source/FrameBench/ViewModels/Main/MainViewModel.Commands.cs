using System.Windows.Media;
using FrameBench.Models;

namespace FrameBench.ViewModels;

internal sealed partial class MainViewModel
{
    /// <summary>기존 조작 화면의 표시값과 모의 카메라 명령을 초기화한다.</summary>
    private void InitBindings()
    {
        InitDesignDefaults();
        InitAiSettings();

        foreach (string name in new[]
        {
            "IsMainControlEnabled", "IsOperationCommandEnabled", "IsOperationTabNavigationEnabled",
            "IsPanTiltSpeedControlEnabled", "IsHomeZeroVisible", "IsPanTiltZeroVisible",
            "IsPanTiltZeroCommandEnabled", "IsRooftopStatusSelected", "IsPrimaryChannelSelected",
            "IsAutoFocusPanelVisible", "IsContextPanelsVisible", "IsCrosshairVisible",
            "IsPresetSavedOrderMode", "IsPanTurnShortMode", "CanApplyZoomSync"
        })
        {
            Set(name, true);
        }

        Set("SelectedRightPanelTabIndex", 0);
        Set("CurrentStatusEquipmentText", "모의 제어");
        Set("HomeControlHeaderText", "HOME / ZERO CONTROL");
        Set("CurrentControlPowerText", "SIM");
        Set("CurrentEoPowerText", "ON");
        Set("CurrentIrPowerText", "ON");
        Set("EoConnectionStatusText", "Connected");
        Set("IrConnectionStatusText", "Connected");
        Set("EoStatusText", "EO · 모의 카메라");
        Set("IrStatusText", "IR · 모의 카메라");
        Set("DeviceControlConnectionStatusText", "모의 제어");
        Set("CrosshairBrush", Brushes.LightGreen);
        Set("ControlAgentConnectionStatusColor", Brushes.LightGreen);
        Set("PanAbsoluteRangeLabel", "-90° ~ 90°");
        Set("TiltAbsoluteRangeLabel", "-32° ~ 32°");
        Set("PanTiltSpeedLevel", 30d);
        UpdatePanTiltSpeedDisplay(CameraPose.Home);
        Set("PanoramaCaptureRangeOptions", Enumerable.Range(1, 5).Select(row => $"{row * 12}° / {row * 36} FRAMES").ToArray());
        UpdateCaptureRange(1);
        Set("PresetPoints", _workspace.Presets);
        Set("PresetSlotOptions", Enumerable.Range(1, 24).ToArray());
        Set("PresetSlotNumber", 1);
        Set("PresetScanValueOptions", Enumerable.Range(1, 60).ToArray());
        Set("PresetScanSpeed", 30);
        Set("PresetScanDelay", 2);
        Set("SelectedPresetDetailText", "모의 카메라의 현재 자세를 등록할 수 있습니다.");
        Set("ZoomSyncLevelOptions", new[] { new ZoomOption("현재 채널 기준") });
        Set("SelectedZoomSyncLevel", ((ZoomOption[])Read<object>("ZoomSyncLevelOptions", Array.Empty<ZoomOption>()))[0]);
        Set("SelectedZoomSyncLevelText", "CURRENT");
        Set("ZoomSyncStatusText", "READY");
        ResetPositionInput();

        Set("EoRtspAddress", "");
        Set("IrRtspAddress", "");
        var inputs = new[] { new VideoOption("직접 입력") };
        Set("EoRtspSourceOptions", inputs);
        Set("IrRtspSourceOptions", inputs);
        Set("SelectedEoRtspSource", inputs[0]);
        Set("SelectedIrRtspSource", inputs[0]);
        Set("IsSelectedControlAgentWebAgent", true);
        Set("IsEnvironmentStatusSelected", true);
        Set("IsRooftopStatusSelected", false);
        Set("IsVideoClickCenterEnabled", true);
        Set("IsFovSpeedEnabled", true);
        Set("IsZoomRatioOverlayVisible", false);
        Set("IsCrosshairVisible", false);
        Set("EoSpeedExponent", "1");
        Set("IrSpeedExponent", "1");
        Set("EoMinimumSpeed", "1");
        Set("IrMinimumSpeed", "1");
        Set("EoZoomRatioOverlayText", "1.00×");
        Set("IrZoomRatioOverlayText", "1.00×");
        Set("IsContextPanelsVisible", false);
        Set("EoPowerControlStatusText", "UNKNOWN");
        Set("IrPowerControlStatusText", "UNKNOWN");
        Set("EoConnectionStatusText", "Disconnected");
        Set("IrConnectionStatusText", "Disconnected");
        Set("EoConnectionStatusColor", Brushes.IndianRed);
        Set("IrConnectionStatusColor", Brushes.IndianRed);
        Set("CurrentEoPowerStatusColor", Brushes.Khaki);
        Set("CurrentIrPowerStatusColor", Brushes.Khaki);
        Set("ControlAgentConnectionStatusText", "Disconnected");
        Set("DeviceControlConnectionStatusText", "Disconnected");
        Set("ControlAgentConnectionStatusColor", Brushes.IndianRed);
        Set("EoStatusText", "[EO] Disconnected");
        Set("IrStatusText", "[IR] Disconnected");
        Set("CurrentControlPowerText", "OFF");
        Set("CurrentEoPowerText", "OFF");
        Set("CurrentIrPowerText", "OFF");
        Set("LaPresetPoints", _workspace.Presets);
        Set("LaPresetSlotOptions", Enumerable.Range(1, 24).ToArray());
        Set("LaPresetSlotNumber", 1);
        Set("LaPresetScanSpeed", 30);
        Set("LaPresetScanDelay", 2);

        Command("ConnectCommand", ConnectAsync);
        Command("DisconnectCommand", DisconnectAsync);
        Command("EoPowerOnCommand", () => PowerAsync(Channel.Visible, true));
        Command("EoPowerOffCommand", () => PowerAsync(Channel.Visible, false));
        Command("IrPowerOnCommand", () => PowerAsync(Channel.Thermal, true));
        Command("IrPowerOffCommand", () => PowerAsync(Channel.Thermal, false));


        Command("StopMoveCommand", StopAsync);
        Command("MoveHomePositionCommand", () => SetPoseAsync(_channel, _ => CameraPose.Home));
        Command("SetPanZeroCommand", () => SetPoseAsync(_channel, pose => pose with { Pan = 0 }));
        Command("SetTiltZeroCommand", () => SetPoseAsync(_channel, pose => pose with { Tilt = 0 }));
        Command("MovePanAbsoluteCommand", () => SetPoseAsync(_channel, pose => pose with { Pan = Number("PanAbsoluteValue", pose.Pan) }));
        Command("MoveTiltAbsoluteCommand", () => SetPoseAsync(_channel, pose => pose with { Tilt = Number("TiltAbsoluteValue", pose.Tilt) }));
        Command("StopAbsoluteMoveCommand", StopAsync);
        Command("SetZoomPositionCommand", () => ApplyLensValueAsync("ZoomPositionValue"));
        Command("SetZoomRatioCommand", () => ApplyLensValueAsync("ZoomRatioValue"));
        Command("SetFocusPositionCommand", () => ApplyLensValueAsync("FocusPositionValue"));
        Command("ResetPositionInputCommand", () =>
        {
            ResetPositionInput();
            return Task.CompletedTask;
        });
        Command("AddOrUpdatePresetCommand", SavePresetAsync);
        Command("DeletePresetCommand", () => DeletePresetAsync(false));
        Command("ClearAllPresetsCommand", () => DeletePresetAsync(true));
        Command("MoveToPresetCommand", RecallPresetAsync);
        Command("StopPresetMoveCommand", StopAsync);
        Command("StartPresetScanCommand", StartScanAsync);
        Command("UpdatePresetScanCommand", () =>
        {
            Status("스캔 간격을 적용했습니다.");
            return Task.CompletedTask;
        });
        Command("StopActivePresetScanCommand", StopAsync);
        Command("PreviousZoomSyncLevelCommand", () => StepSyncAsync(-.25));
        Command("NextZoomSyncLevelCommand", () => StepSyncAsync(.25));
        Command("ApplyZoomSyncCommand", SyncAsync);
        Command("StopZoomSyncCommand", StopAsync);
    }

    /// <summary>기존 WPF 명령 이름과 현재 화면 조작을 등록한다.</summary>
    private void Command(string name, Func<Task> execute) =>
        Register(name, execute, _ => Status("카메라 조작을 적용할 수 없습니다."));

    /// <summary>절대 위치와 렌즈 입력란을 기본 수치로 초기화한다.</summary>
    private void ResetPositionInput()
    {
        Set("PanAbsoluteValue", "0");
        Set("TiltAbsoluteValue", "0");
        Set("ZoomPositionValue", "1");
        Set("ZoomRatioValue", "1");
        Set("FocusPositionValue", "0");
    }

    /// <summary>현재 선택 채널의 렌즈 설정 숫자를 검증한 뒤 적용한다.</summary>
    private Task ApplyLensValueAsync(string field) => SetPoseAsync(_channel, old =>
        field == "FocusPositionValue"
            ? old with { Focus = Number(field, old.Focus) }
            : old with { Zoom = Number(field, old.Zoom) });

    /// <summary>동기화 기준 채널의 모의 배율을 한 단계 바꾼다.</summary>
    private async Task StepSyncAsync(double step)
    {
        await SetPoseAsync(_channel, pose => pose with { Zoom = pose.Zoom + step });
        CameraPose pose = await Camera.ReadPoseAsync(_channel, Session);
        Set("SelectedZoomSyncLevelText", $"{pose.Zoom:0.00}×");
    }

    private sealed record ZoomOption(string DisplayText);
}

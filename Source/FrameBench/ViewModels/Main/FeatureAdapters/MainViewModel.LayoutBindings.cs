namespace FrameBench.ViewModels;

internal sealed partial class MainViewModel
{
    /// <summary>모의 환경에서 장비에 의존하는 기존 화면 값을 기본 상태로 표시한다.</summary>
    private void InitDesignDefaults()
    {
        foreach (string name in new[]
        {
            "ActiveAiCount", "ActiveFireCount", "AiAlertStatusText", "AiConnectionStatusText",
            "AiDisplayConfidenceThresholdText", "AiMappingConfidenceText", "AiMappingIouText", "AiPowerStatusText",
            "AiSettingStatusText", "ControlAgentConnectionStatusText", "ControlLockMessage", "ControlLockTitle",
            "CurrentControlPowerText", "CurrentEoFocusText", "CurrentEoPowerText", "CurrentEoZoomText",
            "CurrentGpsPowerText", "CurrentGpsRateDisplay", "CurrentIrFocusText", "CurrentIrPowerText",
            "CurrentIrZoomText", "CurrentLaPresetSnapshotText", "CurrentPanText", "CurrentPresetSnapshotText",
            "CurrentRpyDisplay", "CurrentRpyOffsetDisplay", "CurrentRpyRateDisplay", "CurrentStatusEquipmentText",
            "CurrentTiltText", "DeviceControlConnectionStatusText", "DeviceId", "DevicePowerFreshnessText",
            "EnvironmentEoFocusStatusText", "EnvironmentEoZoomStatusText", "EnvironmentIrFocusStatusText", "EnvironmentIrZoomStatusText",
            "EoAutoFocusStatusText", "EoConnectionStatusText", "EoPowerControlStatusText", "EoStatusText",
            "EquipmentTemperatureText", "EventAlertHeaderText", "FireAlertStatusText", "FireDiagnosticPathText",
            "FirePowerStatusText", "FocusPositionValue", "GpsAutoTxRateInput", "GpsCoordinatesDisplay",
            "GpsHeadingReferenceDisplay", "GpsMotionDisplay", "GpsQualityDisplay", "GpsRateStatusText",
            "GpsRxTimeDisplay", "GpsStatusText", "HomeControlHeaderText", "HomeZeroStatusText",
            "InputText", "IrAutoFocusStatusText", "IrConnectionStatusText", "IrPowerControlStatusText",
            "IrStatusText", "LaPresetCommandStatusText", "LastAiEventTimeText", "LastFireEventTimeText",
            "Name", "PanAbsoluteRangeLabel", "PanAbsoluteValue", "PanTiltCoordinateRangeText",
            "PanTiltSpeedDisplayText", "PanTiltZeroRouteText", "PcLocalDateTimeText", "PcUtcDateTimeText",
            "PresetCommandStatusText", "RangeText", "RooftopEoFocusStatusText", "RooftopEoZoomStatusText",
            "RooftopIrFocusStatusText", "RooftopIrZoomStatusText", "RpyAutoTxRateInput", "RpyOffsetStatusText",
            "RpyPitchOffsetInput", "RpyRateStatusText", "RpyRollOffsetInput", "RpyYawOffsetInput",
            "SelectedLaPresetDetailText", "SelectedPanoramaCaptureSummary", "SelectedPresetDetailText", "SelectedZoomSyncLevelText",
            "ServerIdentity", "SmokeDiagnosticPathText", "SmokePowerStatusText", "SpecialFeatureSummary",
            "StateText", "StatusText", "SystemDateTimeStatusText", "TiltAbsoluteRangeLabel",
            "TiltAbsoluteValue", "WebAgentBuildStatusText", "WebAgentFovSyncStatusText", "WebAgentLocalDateTimeText",
            "WebAgentUtcDateTimeText", "WiperReportedText", "WiperRequestText", "WiperSecondsText",
            "ZoneStatusText", "ZoomOpticalRangeText", "ZoomOpticalStandardText", "ZoomPositionValue",
            "ZoomRatioValue", "ZoomSyncStatusText"
        })
        {
            Set(name, "—");
        }

        foreach (string name in new[]
        {
            "AiAlertHeaderBrush", "AiConnectionStatusColor", "AiDetectionEvents", "AiOnnxList",
            "AiRtsp0OnnxIndex", "AiRtsp1OnnxIndex", "Cameras", "Channel",
            "ControlAgentConnectionStatusColor", "ControlAgentProfiles", "Controls", "CrosshairBrush",
            "CurrentEoPowerStatusColor", "CurrentIrPowerStatusColor", "EoConnectionStatusColor", "EoRtspSourceOptions",
            "EoSpecialFeatures", "EventAlertHeaderBrush", "FireAlertHeaderBrush", "FireDetectionEvents",
            "IrConnectionStatusColor", "IrRtspSourceOptions", "IrSpecialFeatures", "LaPresetPoints",
            "LaPresetScanDelay", "LaPresetScanSpeed", "LaPresetSlotNumber", "LaPresetSlotOptions",
            "Options", "PanoramaCaptureRangeOptions", "PresetPoints", "PresetScanDelay",
            "PresetScanSpeed", "PresetScanValueOptions", "PresetSlotNumber", "PresetSlotOptions",
            "Profile", "Profiles", "SelectedAiEoRtspSource", "SelectedAiIrRtspSource",
            "SelectedCamera", "SelectedControlAgentProfile", "SelectedEoRtspSource", "SelectedIrRtspSource",
            "SelectedLaPresetPoint", "SelectedOption", "SelectedPresetPoint", "SelectedZoomSyncLevel",
            "ThermalBlackHotButtonForeground", "ThermalRainbowButtonForeground", "ThermalWhiteHotButtonForeground", "ZoomSyncLevelOptions"
        })
        {
            Set(name, null);
        }

        foreach (string name in new[]
        {
            "AiConnectionStatusDetail", "ApplyLabel", "AutoTrackingStatusText", "Bitrate",
            "Camera", "CameraPowerStateHelpText", "Confidence", "Constraints",
            "DetectedTimeShortText", "DetectionType", "Enabled", "EventId",
            "HasOptions", "Height", "Mode", "PixelSizeCompactText",
            "ProtocolLabel", "SmokeBoxMode1Background", "SmokeBoxMode2Background", "Status",
            "ThermalBlackHotButtonBackground", "ThermalColorPaletteButtonText", "ThermalFireBoxMode1Background", "ThermalFireBoxMode2Background",
            "ThermalRainbowButtonBackground", "ThermalWhiteHotButtonBackground", "Type", "ValueText",
            "Width", "Writable"
        })
        {
            Set(name, "");
        }

        foreach (string name in new[]
        {
            "AiDisplayConfidenceThreshold", "AiMappingConfidence", "AiMappingIou", "EffectivePanTiltSpeedLevel",
            "EventAccentBrush", "EventActiveBackground", "PanTiltSpeedLevel", "SmokeChangeThresholdRatio",
            "SmokeMinimumAreaRatio", "ThermalHotThresholdRatio", "ThermalMinimumAreaRatio", "ZoneDetailText"
        })
        {
            Set(name, 0d);
        }

        foreach (string name in new[]
        {
            "CanApplyZoomSync", "CanEdit", "CanOperate",
            "IsAiEoRtspDirectInput", "IsAiIrRtspDirectInput", "IsAutoFocusPanelVisible", "IsAutoTrackingEnabled",
            "IsBoolean", "IsContextPanelsVisible", "IsControlAgentDirectInput", "IsCrosshairVisible",
            "IsEnvironmentStatusSelected", "IsEoFireWarningVisible", "IsEoPowerOffEnabled", "IsEoPowerOnEnabled",
            "IsEoSmokeWarningVisible", "IsEventAlertControlEnabled", "IsFireDiagnosticEnabled",
            "IsGpsTabVisible", "IsHomeZeroVisible", "IsImportedFromCsv", "IsImuRpyTabVisible",
            "IsIrFireWarningVisible", "IsIrPowerOffEnabled", "IsIrPowerOnEnabled",
            "IsIrSmokeWarningVisible", "IsMainControlEnabled", "IsNumeric", "IsOperationCommandEnabled",
            "IsOperationLockOverlayVisible", "IsOperationTabNavigationEnabled", "IsPanTiltSpeedControlEnabled", "IsPanTiltZeroCommandEnabled",
            "IsPanTiltZeroVisible", "IsPanTurnShortMode", "IsPanTurnViaZeroMode", "IsPanoramaCaptureRunning",
            "IsPanoramaPresetRunning", "IsPresetNearestOrderMode", "IsPresetSavedOrderMode", "IsPresetScanControlLocked",
            "IsRooftopStatusSelected", "IsSelectedControlAgentLaAgent", "IsSelectedControlAgentWebAgent", "IsServerIdentityConfirmed",
            "IsSmokeDetectionEnabled", "IsSmokeDiagnosticEnabled", "IsSystemDateTimeTabVisible", "IsThermalFireDetectionEnabled",
            "IsWebAgentFocusControlEnabled", "IsWebAgentFovSyncOn"
        })
        {
            Set(name, false);
        }

        foreach (string name in new[]
        {
            "FireDetectionSourceIndex", "FireSensitivityIndex", "SelectedCommunicationSettingsTabIndex", "SelectedEventAlertTabIndex",
            "SelectedOperationControlTabIndex", "SelectedPanoramaCaptureOptionIndex", "SelectedRightPanelTabIndex", "SmokeDetectionSourceIndex",
            "SmokeSensitivityIndex"
        })
        {
            Set(name, 0);
        }
    }
}

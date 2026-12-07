using FrameBench.Models;

namespace FrameBench.ViewModels;

internal sealed partial class MainViewModel
{
    /// <summary>선택 프리셋 슬롯에 현재 모의 카메라 자세를 보관한다.</summary>
    private async Task SavePresetAsync()
    {
        if (!IsControlAvailable(_channel))
        {
            return;
        }

        await StopAsync();
        string name = $"PRESET {Number("PresetSlotNumber", 1):00}";
        var preset = new Preset(_channel, name, await Camera.ReadPoseAsync(_channel, Session));
        Preset? existing = _workspace.Presets.FirstOrDefault(point => point.Channel == _channel && point.Name == name);
        if (existing is null)
        {
            _workspace.Presets.Add(preset);
        }
        else
        {
            _workspace.Presets[_workspace.Presets.IndexOf(existing)] = preset;
        }

        Set("SelectedPresetPoint", preset);
        Status($"{preset.Label} 등록");
        Save();
    }

    /// <summary>프리셋에서 저장한 모의 채널과 자세를 복원한다.</summary>
    private async Task RecallPresetAsync()
    {
        if (Read<Preset?>("SelectedPresetPoint", null) is Preset point)
        {
            await SetPoseAsync(point.Channel, _ => point.Pose);
            Status($"{point.Label} 이동");
        }
    }

    /// <summary>현재 선택한 프리셋이나 확인한 전체 프리셋을 삭제한다.</summary>
    private async Task DeletePresetAsync(bool all)
    {
        await StopAsync();
        if (all)
        {
            if (_workspace.Presets.Count != 0 && _interaction.ConfirmPresetDeletion())
            {
                _workspace.Presets.Clear();
                Save();
            }

            return;
        }

        if (Read<Preset?>("SelectedPresetPoint", null) is Preset point)
        {
            _workspace.Presets.Remove(point);
            Save();
            Set("SelectedPresetPoint", null);
        }
    }

    /// <summary>선택 채널의 등록 위치를 순차 방문하도록 설정한다.</summary>
    private async Task StartScanAsync()
    {
        if (!IsControlAvailable(_channel))
        {
            return;
        }

        await StopAsync();
        _scan = _workspace.Presets.Where(point => point.Channel == _channel).ToArray();
        if (_scan.Length == 0)
        {
            Status("등록된 프리셋이 없습니다.");
            return;
        }

        if (Read("IsPresetNearestOrderMode", false))
        {
            double pan = (await Camera.ReadPoseAsync(_channel, Session)).Pan;
            _scan = _scan.OrderBy(point => Math.Abs(point.Pose.Pan - pan)).ToArray();
        }

        _scanIndex = 0;
        _nextScan = DateTime.UtcNow;
        Set("IsPresetScanControlLocked", true);
        Set("ControlLockTitle", "AUTO SCAN");
    }
}

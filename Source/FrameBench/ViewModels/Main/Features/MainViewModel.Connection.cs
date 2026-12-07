using FrameBench.Models;
using System.Windows.Media;

namespace FrameBench.ViewModels;

internal sealed partial class MainViewModel
{
    /// <summary>원래 연결 버튼을 통해 독립 시뮬레이터의 EO·IR 화면을 켠다.</summary>
    private Task ConnectAsync()
    {
        _connected = true;
        Set("ControlAgentConnectionStatusText", "Connected");
        Set("DeviceControlConnectionStatusText", "Connected");
        Set("ControlAgentConnectionStatusColor", Brushes.LightGreen);
        Set("CurrentControlPowerText", "ON");
        Set("IsContextPanelsVisible", true);
        SetVideoPower(Channel.Visible, true);
        SetVideoPower(Channel.Thermal, true);
        return Task.CompletedTask;
    }

    /// <summary>모의 카메라를 정지하고 원래 대기 화면을 표시한다.</summary>
    private async Task DisconnectAsync()
    {
        await StopAsync();
        await Camera.StopAsync(Channel.Visible, Session);
        await Camera.StopAsync(Channel.Thermal, Session);
        _connected = false;
        Set("ControlAgentConnectionStatusText", "Disconnected");
        Set("DeviceControlConnectionStatusText", "Disconnected");
        Set("ControlAgentConnectionStatusColor", Brushes.IndianRed);
        Set("CurrentControlPowerText", "OFF");
        Set("IsContextPanelsVisible", false);
        SetVideoPower(Channel.Visible, false);
        SetVideoPower(Channel.Thermal, false);
    }

    /// <summary>기존 POWER 버튼의 채널별 전원 상태를 모의 화면에 적용한다.</summary>
    private void SetVideoPower(Channel channel, bool on)
    {
        string prefix = channel == Channel.Visible ? "Eo" : "Ir";
        _inputs[channel] = on ? VideoInput.Simulated : VideoInput.Off;
        VideoInputChanged?.Invoke(channel, _inputs[channel]);

        Set(prefix + "ConnectionStatusText", on ? "Connected" : "Disconnected");
        Set(prefix + "ConnectionStatusColor", on ? Brushes.LightGreen : Brushes.IndianRed);
        Set(prefix + "StatusText", $"[{ChannelNames.Get(channel)}] {(on ? "Connected" : "Disconnected")}");
        Set("Current" + prefix + "PowerText", on ? "ON" : "OFF");
        Set("Current" + prefix + "PowerStatusColor", on ? Brushes.LightGreen : Brushes.Khaki);
        Set("Is" + prefix + "PowerOnEnabled", !on && _connected);
        Set("Is" + prefix + "PowerOffEnabled", on && _connected);
    }

    /// <summary>연결된 모의 카메라의 채널 전원을 전환한다.</summary>
    private Task PowerAsync(Channel channel, bool on)
    {
        if (_connected)
        {
            SetVideoPower(channel, on);
        }

        return Task.CompletedTask;
    }


}

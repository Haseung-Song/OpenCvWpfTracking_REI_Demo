using System.Windows.Media;

namespace FrameBench.ViewModels;

internal sealed partial class MainViewModel
{
    /// <summary>원래 AI 설정 UI의 입력을 준비하고 검증 명령을 연결한다.</summary>
    private void InitAiSettings()
    {
        Set("AiControlAgentIp", "");
        Set("AiAgentPort", "");
        var manual = new VideoOption("직접 입력");
        Set("AiInputSourceOptions", new[] { manual });
        Set("SelectedAiEoRtspSource", manual);
        Set("SelectedAiIrRtspSource", manual);
        Set("IsAiEoRtspDirectInput", true);
        Set("IsAiIrRtspDirectInput", true);
        Set("AiRtsp0Address", "");
        Set("AiRtsp1Address", "");
        ShowAiStatus("Disconnected", Brushes.IndianRed, "AI 서버 주소와 포트를 입력하세요.");
        Set("AiPowerStatusText", "OFF");
        Set("FirePowerStatusText", "OFF");
        Set("SmokePowerStatusText", "OFF");
        Command("ConnectAiAgentCommand", PrepareAiEndpointAsync);
        Command("DisconnectAiAgentCommand", ClearAiEndpointStatusAsync);
    }

    /// <summary>AI 서버에 사용할 주소와 포트의 형식을 검증한다.</summary>
    private Task PrepareAiEndpointAsync()
    {
        string host = Read("AiControlAgentIp", "").Trim();
        string port = Read("AiAgentPort", "").Trim();

        if (Uri.CheckHostName(host) == UriHostNameType.Unknown ||
            !int.TryParse(port, out int number) || number is < 1 or > 65535)
        {
            ShowAiStatus("입력 확인", Brushes.Goldenrod, "AI 서버 주소와 포트(1~65535)를 확인하세요.");
            return Task.CompletedTask;
        }

        ShowAiStatus("설정 준비", Brushes.LightSkyBlue, "주소 형식을 확인했습니다. AI 서버 연동 구현 후 연결할 수 있습니다.");
        return Task.CompletedTask;
    }

    /// <summary>AI 주소 확인 표시를 초기 상태로 되돌린다.</summary>
    private Task ClearAiEndpointStatusAsync()
    {
        ShowAiStatus("Disconnected", Brushes.IndianRed, "AI 서버 주소와 포트를 입력하세요.");
        return Task.CompletedTask;
    }

    /// <summary>연결 상태 카드와 상세 설정 안내에 동일한 확인 결과를 반영한다.</summary>
    private void ShowAiStatus(string status, Brush color, string detail)
    {
        Set("AiConnectionStatusText", status);
        Set("AiConnectionStatusColor", color);
        Set("AiConnectionStatusDetail", detail);
        Set("AiSettingStatusText", detail);
    }
}

namespace FrameBench.Models;

public static class ChannelNames
{
    /// <summary>채널에 해당하는 EO 또는 IR 표시 이름을 반환한다.</summary>
    public static string Get(Channel channel) => channel == Channel.Thermal ? "IR" : "EO";
}

namespace FrameBench.Models;

public sealed record Preset(Channel Channel, string Name, CameraPose Pose)
{
    public string Label => $"{Name} · {ChannelNames.Get(Channel)}";

    public bool IsValid => Enum.IsDefined(Channel) &&
                           !string.IsNullOrWhiteSpace(Name) && Pose.IsFinite;
}

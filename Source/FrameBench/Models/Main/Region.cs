namespace FrameBench.Models;

public sealed record Region(
    Channel Channel, string Name, double X, double Y, double Width, double Height, CameraPose? ScenePose = null, string Kind = "주의", string Target = "BOTH")
{
    public string Label => $"{Name} · {ChannelNames.Get(Channel)}";

    public bool IsValid =>
        Enum.IsDefined(Channel) &&
        !string.IsNullOrWhiteSpace(Name) &&
        (ScenePose is null || ScenePose.Value.IsFinite) &&
        double.IsFinite(X) && double.IsFinite(Y) &&
        Width >= .01 && Height >= .01 &&
        X >= 0 && Y >= 0 && X + Width <= 1.000001 && Y + Height <= 1.000001;
}

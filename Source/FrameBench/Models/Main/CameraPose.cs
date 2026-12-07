namespace FrameBench.Models;

public readonly record struct CameraPose(double Pan, double Tilt, double Zoom, double Focus = 0)
{
    public static CameraPose Home => new(0, 0, 1);

    /// <summary>
    /// 화면 조작에서 사용할 수 있는 범위로 카메라 자세를 제한한다.
    /// </summary>
    public CameraPose Clamp() => new(
        Math.Clamp(Pan, -90, 90),
        Math.Clamp(Tilt, -32, 32),
        Math.Clamp(Zoom, 1, 3),
        Math.Clamp(Focus, -4, 4));

    public bool IsFinite => double.IsFinite(Pan) &&
                            double.IsFinite(Tilt) &&
                            double.IsFinite(Zoom) &&
                            double.IsFinite(Focus);
}

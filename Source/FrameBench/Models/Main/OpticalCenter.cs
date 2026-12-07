namespace FrameBench.Models;

/// <summary>영상 폭과 높이에 대한 보정 중심의 비율을 저장한다.</summary>
public readonly record struct OpticalCenter(double X, double Y)
{
    public static OpticalCenter Default => new(.5, .5);

    public bool IsValid => X is >= 0 and <= 1 && Y is >= 0 and <= 1;

    /// <summary>낮은 줌과 높은 줌에서 얻은 같은 기준물 두 쌍의 교점을 계산한다.</summary>
    internal static bool TryIntersect(OpticalCenter firstA, OpticalCenter firstB, OpticalCenter secondA,
        OpticalCenter secondB, out OpticalCenter center)
    {
        double ax = secondA.X - firstA.X;
        double ay = secondA.Y - firstA.Y;
        double bx = secondB.X - firstB.X;
        double by = secondB.Y - firstB.Y;
        double cross = ax * by - ay * bx;
        if (Math.Abs(cross) < .0001)
        {
            center = default;
            return false;
        }

        double distance = ((firstB.X - firstA.X) * by - (firstB.Y - firstA.Y) * bx) / cross;
        center = new OpticalCenter(firstA.X + distance * ax, firstA.Y + distance * ay);
        return center.IsValid;
    }
}

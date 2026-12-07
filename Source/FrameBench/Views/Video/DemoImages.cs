using System.Windows;
using System.Windows.Media.Imaging;

namespace FrameBench.Views;

/// <summary>회사 자료와 무관한 기본 장면에서 각 뷰포트에 사용할 이미지를 제공한다.</summary>
internal static class DemoImages
{
    private static readonly BitmapImage Sheet = new(new Uri(
        "pack://application:,,,/FrameBench;component/Images/Demo/OfflineSite.png", UriKind.Absolute));

    internal static BitmapSource Visible { get; } = Tile(0, 0, true);

    internal static BitmapSource Thermal { get; } = Tile(1, 0, true);

    internal static BitmapSource Panorama { get; } = Tile(0, 1, false);

    internal static BitmapSource Map { get; } = Tile(1, 1, true);

    /// <summary>합성 시트에서 채널 영역이나 파노라마 띠를 추출한다.</summary>
    private static BitmapSource Tile(int column, int row, bool full)
    {
        int width = Sheet.PixelWidth / 2;
        int height = Sheet.PixelHeight / 2;
        int offset = full ? 0 : height * 3 / 8;
        int selectedHeight = full ? height : height * 2 / 5;
        var tile = new CroppedBitmap(Sheet,
            new Int32Rect(column * width, row * height + offset, width, selectedHeight));
        tile.Freeze();
        return tile;
    }
}
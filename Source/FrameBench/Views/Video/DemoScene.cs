using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FrameBench.Models;

namespace FrameBench.Views;

/// <summary>기본 사진에서 모의 카메라의 방향과 배율, 파노라마를 표시한다.</summary>
public sealed class DemoScene : FrameworkElement
{
    public const int FrameWidth = 640;

    public const int FrameHeight = 360;

    private CameraPose _pose = CameraPose.Home;

    public Channel Channel { get; set; }

    /// <summary>카메라 자세가 바뀌면 현재 모의 영상의 뷰포트를 갱신한다.</summary>
    public void SetPose(CameraPose pose)
    {
        if (_pose != pose)
        {
            _pose = pose;
            InvalidateVisual();
        }
    }

    /// <summary>채널 사진의 방향과 확대를 계산해 화면 안에 렌더링한다.</summary>
    protected override void OnRender(DrawingContext context)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
        {
            return;
        }

        var viewport = new Rect(0, 0, ActualWidth, ActualHeight);
        double width = ActualWidth * 1.18 * _pose.Zoom;
        double height = ActualHeight * 1.18 * _pose.Zoom;
        double left = Math.Clamp((ActualWidth - width) / 2 - _pose.Pan * ActualWidth / 360, ActualWidth - width, 0);
        double top = Math.Clamp((ActualHeight - height) / 2 + _pose.Tilt * ActualHeight / 140, ActualHeight - height, 0);

        context.PushClip(new RectangleGeometry(viewport));
        context.DrawImage(Channel == Channel.Visible ? DemoImages.Visible : DemoImages.Thermal,
            new Rect(left, top, width, height));
        context.Pop();
    }

    /// <summary>기본 파노라마를 선택 범위의 모의 프레임으로 나누어 합치고 진행률을 보고한다.</summary>
    internal static async Task<BitmapSource> CreateSweepAsync(Channel channel, int rows, Action<int> progress, CancellationToken token)
    {
        const int width = 600;
        const int height = 120;
        BitmapSource source = channel == Channel.Thermal
            ? new FormatConvertedBitmap(DemoImages.Panorama, PixelFormats.Gray8, null, 0)
            : DemoImages.Panorama;

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        int sourceHeight = Math.Max(rows, source.PixelHeight * rows / 5);
        int sourceTop = (source.PixelHeight - sourceHeight) / 2;
        const int columns = 36;

        for (int row = 0; row < rows; row++)
        {
            await Task.Delay(180, token);
            int top = sourceTop + row * sourceHeight / rows;
            int bottom = sourceTop + (row + 1) * sourceHeight / rows;
            var visual = new DrawingVisual();
            using (DrawingContext context = visual.RenderOpen())
            {
                for (int column = 0; column < columns; column++)
                {
                    int left = column * source.PixelWidth / columns;
                    int right = (column + 1) * source.PixelWidth / columns;
                    var frame = new CroppedBitmap(source, new Int32Rect(left, top, right - left, bottom - top));
                    int x = column * width / columns;
                    int y = row * height / rows;
                    context.DrawImage(frame, new Rect(x, y, (column + 1) * width / columns - x, (row + 1) * height / rows - y));
                }
            }

            bitmap.Render(visual);
            progress((row + 1) * columns);
        }

        bitmap.Freeze();
        return bitmap;
    }
}
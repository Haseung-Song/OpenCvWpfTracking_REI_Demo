using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Rectangle = System.Windows.Shapes.Rectangle;
using FrameBench.Models;

namespace FrameBench.Views;

/// <summary>
/// 16:9 뷰포트에서 모의 영상이나 로컬 영상과 구역 표시를 합성한다.
/// </summary>
public partial class MonitorPane : UserControl
{
    private static readonly Brush RegionFill = new SolidColorBrush(Color.FromArgb(35, 33, 231, 197));
    private static readonly Brush RegionLine = new SolidColorBrush(Color.FromRgb(80, 240, 206));

    private Point? _anchor;
    private Rectangle? _preview;

    public Channel Channel { get; private set; }

    public bool IsDemo { get; private set; } = true;

    public bool IsEditing { get; set; }

    public event Action<Channel, Rect>? RegionDrawn;

    public event Action<string>? MediaStatusChanged;

    /// <summary>영상과 구역 표시용 뷰포트를 초기화한다.</summary>
    public MonitorPane()
    {
        InitializeComponent();
    }

    /// <summary>
    /// 뷰포트에 사용할 채널과 모의 색상 표현을 지정한다.
    /// </summary>
    public void Configure(Channel channel)
    {
        Channel = channel;
        Scene.Channel = channel;
        Scene.InvalidateVisual();
    }

    /// <summary>
    /// 사용자가 선택한 로컬 영상으로 전환하고 재생을 시작한다.
    /// </summary>
    public void OpenVideo(string path)
    {
        Player.Close();
        Player.Source = new Uri(Path.GetFullPath(path), UriKind.Absolute);
        Player.Visibility = Visibility.Visible;
        Scene.Visibility = Visibility.Collapsed;
        IsDemo = false;
        Player.Play();
    }

    /// <summary>
    /// 로컬 영상을 정리하고 내장 모의 화면으로 전환한다.
    /// </summary>
    public void UseDemo()
    {
        Player.Close();
        Player.Source = null;
        Player.Visibility = Visibility.Collapsed;
        Scene.Visibility = Visibility.Visible;
        IsDemo = true;
    }

    /// <summary>로컬 영상이 선택된 경우 재생을 시작한다.</summary>
    public void Play() { if (!IsDemo) Player.Play(); }

    /// <summary>로컬 영상의 현재 위치에서 일시 정지한다.</summary>
    public void Pause() { if (!IsDemo) Player.Pause(); }

    /// <summary>로컬 영상을 정지하고 처음 위치로 되돌린다.</summary>
    public void StopVideo() { if (!IsDemo) Player.Stop(); }

    /// <summary>영상 비율 좌표를 지정한 화면 컨테이너의 위치로 변환한다.</summary>
    internal Point GetVideoPoint(OpticalCenter center, UIElement container) =>
        Scene.TranslatePoint(new Point(Scene.ActualWidth * center.X, Scene.ActualHeight * center.Y), container);

    /// <summary>영상 밖 여백을 제외하고 클릭 위치를 중심 기준 좌표로 변환한다.</summary>
    internal bool TryGetVideoOffset(Point point, out Point offset)
    {
        Point local = TranslatePoint(point, Scene);
        var bounds = new Rect(0, 0, Scene.ActualWidth, Scene.ActualHeight);
        if (bounds.Width > 0 && bounds.Height > 0 && bounds.Contains(local))
        {
            offset = new Point(local.X / bounds.Width - .5, .5 - local.Y / bounds.Height);
            return true;
        }

        offset = default;
        return false;
    }

    /// <summary>
    /// 시점과 초점 거리의 변화를 모의 화면에 표시한다.
    /// </summary>
    public void UpdatePose(CameraPose pose)
    {
        Scene.SetPose(pose);
        double radius = Math.Abs(pose.Focus) * 2;

        if (radius == 0)
        {
            Scene.Effect = null;
        }
        else if (Scene.Effect is not BlurEffect blur || blur.Radius != radius)
        {
            Scene.Effect = new BlurEffect { Radius = radius };
        }
    }

    /// <summary>
    /// 채널에 저장된 정규화 좌표를 뷰포트 좌표로 변환한다.
    /// </summary>
    public void DisplayRegions(IEnumerable<Region> regions, bool visible)
    {
        AbortRegion();
        Overlay.Children.Clear();

        if (!visible)
        {
            return;
        }

        foreach (Region region in regions.Where(item => item.Channel == Channel))
        {
            AddOutline(new Rect(
                region.X * DemoScene.FrameWidth,
                region.Y * DemoScene.FrameHeight,
                region.Width * DemoScene.FrameWidth,
                region.Height * DemoScene.FrameHeight));

            var label = new TextBlock
            {
                Text = region.Name,
                Background = Brushes.Black,
                Foreground = RegionLine,
                Padding = new Thickness(5, 1, 5, 1),
                FontSize = 14,
                IsHitTestVisible = false
            };

            Canvas.SetLeft(label, region.X * DemoScene.FrameWidth);
            Canvas.SetTop(label, Math.Max(0, region.Y * DemoScene.FrameHeight - 22));
            Overlay.Children.Add(label);
        }
    }

    /// <summary>주어진 뷰포트 좌표에 사각형을 만들고 반환한다.</summary>
    private Rectangle AddOutline(Rect bounds)
    {
        var outline = new Rectangle
        {
            Fill = RegionFill,
            Stroke = RegionLine,
            StrokeThickness = 2,
            IsHitTestVisible = false
        };

        PlaceOutline(outline, bounds);
        Overlay.Children.Add(outline);

        return outline;
    }

    /// <summary>사각형의 위치와 크기를 새 좌표에 맞춘다.</summary>
    private static void PlaceOutline(Rectangle outline, Rect bounds)
    {
        Canvas.SetLeft(outline, bounds.X);
        Canvas.SetTop(outline, bounds.Y);
        outline.Width = bounds.Width;
        outline.Height = bounds.Height;
    }

    /// <summary>편집 중 마우스 누름 위치를 사각형의 시작점으로 저장한다.</summary>
    private void BeginRegion(object sender, MouseButtonEventArgs e)
    {
        if (!IsEditing)
        {
            return;
        }

        _anchor = Constrain(e.GetPosition(Overlay));
        _preview = AddOutline(new Rect(_anchor.Value, _anchor.Value));
        Overlay.CaptureMouse();
        e.Handled = true;
    }

    /// <summary>포인터 이동에 따라 편집 중인 사각형을 갱신한다.</summary>
    private void PreviewRegion(object sender, MouseEventArgs e)
    {
        if (_anchor is Point start && _preview is not null)
        {
            PlaceOutline(_preview, new Rect(start, Constrain(e.GetPosition(Overlay))));
        }
    }

    /// <summary>유효한 드래그 영역을 정규화해 구역 이벤트로 전달한다.</summary>
    private void CommitRegion(object sender, MouseButtonEventArgs e)
    {
        if (_anchor is not Point start)
        {
            return;
        }

        Rect bounds = new(start, Constrain(e.GetPosition(Overlay)));
        AbortRegion();

        if (bounds.Width < 8 || bounds.Height < 8)
        {
            return;
        }

        var normalized = new Rect(
            bounds.X / DemoScene.FrameWidth,
            bounds.Y / DemoScene.FrameHeight,
            bounds.Width / DemoScene.FrameWidth,
            bounds.Height / DemoScene.FrameHeight);

        RegionDrawn?.Invoke(Channel, normalized);
    }

    /// <summary>포인터 캡처가 해제되면 진행 중인 드래그를 취소한다.</summary>
    private void OnCaptureLost(object sender, MouseEventArgs e) => AbortRegion();

    /// <summary>편집 미리보기와 포인터 캡처를 정리한다.</summary>
    private void AbortRegion()
    {
        _anchor = null;

        if (_preview is not null)
        {
            Overlay.Children.Remove(_preview);
            _preview = null;
        }

        if (Overlay.IsMouseCaptured)
        {
            Overlay.ReleaseMouseCapture();
        }
    }

    /// <summary>포인터 좌표를 영상 프레임의 범위 안에 둔다.</summary>
    private static Point Constrain(Point point) => new(
        Math.Clamp(point.X, 0, DemoScene.FrameWidth),
        Math.Clamp(point.Y, 0, DemoScene.FrameHeight));

    /// <summary>로컬 영상 오류에서 모의 화면으로 복귀한다.</summary>
    private void OnMediaFailed(object sender, ExceptionRoutedEventArgs e)
    {
        UseDemo();
        MediaStatusChanged?.Invoke("영상을 열 수 없어 모의 화면으로 전환했습니다.");
    }

    /// <summary>로컬 영상 준비가 끝나면 재생 상태를 알린다.</summary>
    private void OnMediaOpened(object sender, RoutedEventArgs e) => MediaStatusChanged?.Invoke("로컬 영상 재생 중");

    /// <summary>로컬 영상의 재생이 끝났음을 알린다.</summary>
    private void OnMediaEnded(object sender, RoutedEventArgs e) => MediaStatusChanged?.Invoke("영상 재생 완료");
}

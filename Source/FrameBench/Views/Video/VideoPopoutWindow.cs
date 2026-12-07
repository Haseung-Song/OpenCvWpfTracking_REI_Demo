using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;

namespace FrameBench.Views;

/// <summary>영상의 표시 크기와 클릭한 위치를 유지하는 EO·IR 분리 창이다.</summary>
internal sealed class VideoPopoutWindow : Window
{
    internal VideoPopoutWindow()
    {
        MinWidth = 320;
        MinHeight = 180;
        WindowStartupLocation = WindowStartupLocation.Manual;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.CanResize;
        Background = Brushes.Black;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        WindowChrome.SetWindowChrome(this, new WindowChrome
        {
            CaptionHeight = 0,
            ResizeBorderThickness = new Thickness(6),
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false
        });
    }

    /// <summary>메인 화면에서 실제 렌더링된 영상의 크기와 위치로 분리 창을 시작한다.</summary>
    internal void BeginTearOff(Rect sourceBounds, Point anchor, Point pointer)
    {
        WindowState = WindowState.Normal;
        double aspectRatio = sourceBounds.Width / sourceBounds.Height;
        Width = Math.Max(Math.Max(MinWidth, MinHeight * aspectRatio), sourceBounds.Width);
        Height = Width / aspectRatio;
        MoveWithPointer(pointer, anchor);
        if (!IsVisible)
        {
            ShowActivated = false;
            Show();
        }
    }

    /// <summary>메인 창이 마우스를 놓을 때까지 누른 영상 지점과 포인터를 일치시킨다.</summary>
    internal void MoveWithPointer(Point pointer, Point anchor)
    {
        Left = pointer.X - Width * anchor.X;
        Top = pointer.Y - Height * anchor.Y;
    }

    /// <summary>버튼을 계속 누르고 있으면 누른 영상 지점을 커서 아래에 놓고 창 이동을 이어받는다.</summary>
    internal void FollowPointer(Point normalizedAnchor)
    {
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (Mouse.LeftButton != MouseButtonState.Pressed || !IsVisible)
            {
                return;
            }

            Point pointer = ToScreenDip(this, Mouse.GetPosition(this));
            Left = pointer.X - ActualWidth * normalizedAnchor.X;
            Top = pointer.Y - ActualHeight * normalizedAnchor.Y;
            try
            {
                DragMove();
            }
            catch (InvalidOperationException) when (Mouse.LeftButton != MouseButtonState.Pressed)
            {
            }
        });
    }

    /// <summary>분리 창 더블클릭 시 기존 크기와 전체 화면을 전환한다.</summary>
    internal void ToggleFullScreen() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    /// <summary>렌더링 변환과 DPI를 반영하여 영상의 실제 화면 경계를 구한다.</summary>
    internal static Rect GetDisplayedBounds(FrameworkElement video) =>
        new(ToScreenDip(video, new Point()), ToScreenDip(video, new Point(video.ActualWidth, video.ActualHeight)));

    internal static Point ToScreenDip(Visual visual, Point local)
    {
        Point pixels = visual.PointToScreen(local);
        return PresentationSource.FromVisual(visual)?.CompositionTarget is { } target
            ? target.TransformFromDevice.Transform(pixels) : pixels;
    }

}

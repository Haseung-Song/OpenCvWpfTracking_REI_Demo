using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using FrameBench.Models;

namespace FrameBench.Views;

public partial class MainWindow
{
    private readonly HashSet<Key> _directionKeys = [];
    private Channel _primaryChannel;
    private Key? _lensKey;
    private (Border Source, Channel Channel, Point Anchor)? _videoPress;
    private (VideoPopoutWindow Window, Point Anchor)? _tearOff;
    private readonly Dictionary<Channel, (VideoPopoutWindow Window, MonitorPane Pane, Control Crosshair)> _videoWindows = [];

    /// <summary>활성 영상 또는 포인터 아래 영상에 원래 키 조작을 전달한다.</summary>
    private async void WindowKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None || Keyboard.FocusedElement is TextBoxBase or ComboBox
            || Keyboard.FocusedElement is Slider && IsDirectionKey(e.Key))
        {
            return;
        }

        if (e.Key == Key.Escape && sender is VideoPopoutWindow detachedWindow)
        {
            e.Handled = true;
            detachedWindow.Close();
            return;
        }

        Channel channel = sender is Window popup && popup != this && popup.Tag is Channel detached
            ? detached : IrVideoBorder.IsMouseOver ? Channel.Thermal : EoVideoBorder.IsMouseOver ? Channel.Visible : _primaryChannel;
        e.Handled = await ApplyShortcutAsync(e.Key, channel, e.IsRepeat);
    }

    /// <summary>방향과 렌즈 키의 해제를 전달해 남은 방향만 유지한다.</summary>
    private async void WindowKeyUp(object sender, KeyEventArgs e) => e.Handled = await ReleaseShortcutAsync(e.Key);

    /// <summary>지원하는 키를 모의 제어로 변환하고 처리 여부를 반환한다.</summary>
    private async Task<bool> ApplyShortcutAsync(Key key, Channel channel, bool repeat)
    {
        if (key == Key.Escape)
        {
            _panoramaCapture?.Cancel();
            EndCalibration("보정 취소");
            await ResetShortcutsAsync();
            await _model.StopAsync();
            return true;
        }

        bool direction = IsDirectionKey(key);
        bool lens = key is Key.W or Key.S or Key.A or Key.D;
        if (!direction && !lens && key is not (Key.R or Key.T or Key.Z or Key.C))
        {
            return false;
        }

        if (_model.IsManualInputLocked)
        {
            return true;
        }

        if (key is Key.Z or Key.C)
        {
            _model.StepShortcutSpeed(key == Key.Z ? -1 : 1);
            if (_directionKeys.Count != 0)
            {
                await UpdateShortcutDirectionAsync();
            }
        }
        else if (key is Key.R or Key.T)
        {
            if (!repeat)
            {
                await SetPrimaryVideoAsync(key == Key.R ? Channel.Visible : Channel.Thermal);
            }
        }
        else if (!repeat && direction && _model.IsConnected)
        {
            if (_directionKeys.Count == 0)
            {
                await _model.SelectChannelAsync(channel);
            }

            _directionKeys.Add(key);
            await UpdateShortcutDirectionAsync();
        }
        else if (!repeat && lens && _lensKey is null && _model.IsConnected)
        {
            int zoom = key is Key.W ? 1 : key is Key.S ? -1 : 0;
            int focus = key is Key.A ? -1 : key is Key.D ? 1 : 0;
            if (channel == Channel.Thermal)
            {
                focus = -focus;
            }

            _lensKey = key;
            _model.StartShortcutLens(channel, zoom, focus);
        }

        return true;
    }

    /// <summary>해제된 키만 제거하고 마지막 방향 또는 렌즈 입력이면 해당 축을 멈춘다.</summary>
    private async Task<bool> ReleaseShortcutAsync(Key key)
    {
        if (_directionKeys.Remove(key))
        {
            if (_directionKeys.Count == 0)
            {
                await _model.StopDirectionalMoveAsync();
            }
            else if (!_model.IsManualInputLocked)
            {
                await UpdateShortcutDirectionAsync();
            }

            return true;
        }

        if (_lensKey == key)
        {
            _lensKey = null;
            _model.StopShortcutLens();
            return true;
        }

        return false;
    }

    /// <summary>두 축에서 남은 키 조합을 계산해 이동 방향을 갱신한다.</summary>
    private Task UpdateShortcutDirectionAsync()
    {
        int pan = (_directionKeys.Contains(Key.Right) ? 1 : 0) - (_directionKeys.Contains(Key.Left) ? 1 : 0);
        int tilt = (_directionKeys.Contains(Key.Up) ? 1 : 0) - (_directionKeys.Contains(Key.Down) ? 1 : 0);
        return _model.BeginDirectionalMoveAsync(pan, tilt);
    }

    /// <summary>화면 변경이나 포커스 해제 시 누르고 있던 입력을 정리한다.</summary>
    private async Task ResetShortcutsAsync()
    {
        _lensKey = null;
        _model.StopShortcutLens();
        if (_directionKeys.Count != 0)
        {
            _directionKeys.Clear();
            await _model.StopDirectionalMoveAsync();
        }
    }

    private static bool IsDirectionKey(Key key) => key is Key.Left or Key.Right or Key.Up or Key.Down;

    /// <summary>EO·IR 슬롯의 위치와 높이를 함께 바꿔 주 화면을 전환한다.</summary>
    private async Task SetPrimaryVideoAsync(Channel channel)
    {
        await ResetShortcutsAsync();
        await _model.SelectChannelAsync(channel);
        EndCalibration("주 화면 전환 · 보정 종료");
        _primaryChannel = channel;
        SetVideoSlot(EoVideoBorder, channel == Channel.Visible);
        SetVideoSlot(IrVideoContainer, channel == Channel.Thermal);
        FitIrSlot();
    }

    /// <summary>채널 컨테이너를 원래 주 영상 또는 보조 영상 위치에 배치한다.</summary>
    private static void SetVideoSlot(FrameworkElement frame, bool primary)
    {
        Grid.SetColumn(frame, primary ? 0 : 1);
        frame.Height = primary ? 522 : 345;
        frame.Margin = primary ? new Thickness(5, 5, 10, 0) : new Thickness(0, 5, 10, 0);
    }

    /// <summary>메인 영상에 포인터가 진입하면 클릭 없이 제어 기준 채널을 전환한다.</summary>
    private async void VideoMouseEnter(object sender, MouseEventArgs e) =>
        await UpdateVideoFocusAsync(ReferenceEquals(sender, IrVideoBorder) ? Channel.Thermal : Channel.Visible);

    /// <summary>키보드 포커스가 해당 영상이나 영상 도구에 들어오면 채널을 선택한다.</summary>
    private async void VideoKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) =>
        await UpdateVideoFocusAsync(ReferenceEquals(sender, IrVideoBorder) ? Channel.Thermal : Channel.Visible);

    /// <summary>영상 밖으로 이동하면 다른 영상이나 현재 주화면을 기준으로 돌아간다.</summary>
    private void VideoMouseLeave(object sender, MouseEventArgs e) =>
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, async () =>
        {
            if (IsActive)
            {
                await UpdateVideoFocusAsync(IrVideoBorder.IsMouseOver ? Channel.Thermal
                    : EoVideoBorder.IsMouseOver ? Channel.Visible : _primaryChannel);
            }
        });

    /// <summary>탭 또는 분리 창에도 같은 활성 채널 표시를 적용한다.</summary>
    private async Task UpdateVideoFocusAsync(Channel channel)
    {
        if (_closing || _videoPress is not null || _calibration is not null || _model.IsManualInputLocked || _model.ActiveChannel == channel)
        {
            return;
        }

        await ResetShortcutsAsync();
        await _model.SelectChannelAsync(channel);
    }

    /// <summary>영상 표면에서 누르기 시작한 위치를 기록하고 영상 도구의 입력은 통과시킨다.</summary>
    private void BeginVideoPress(object sender, MouseButtonEventArgs e)
    {
        var border = (Border)sender;
        for (var target = e.OriginalSource as DependencyObject; target is Visual && target != border;
            target = VisualTreeHelper.GetParent(target))
        {
            if (target is ButtonBase or Expander || target is FrameworkElement { Tag: "VideoTools" })
            {
                return;
            }
        }

        Channel channel = border.Tag is MonitorPane detached ? detached.Channel : Equals(border.Tag, "IR") ? Channel.Thermal : Channel.Visible;
        if (e.ClickCount > 1)
        {
            if (Window.GetWindow(border) is VideoPopoutWindow popup && _calibration?.Channel != channel)
            {
                ClearVideoPress();
                popup.ToggleFullScreen();
            }

            e.Handled = true;
            return;
        }

        border.Focus();
        _videoPress = (border, channel, e.GetPosition(border));
        border.CaptureMouse();
        e.Handled = true;
    }

    /// <summary>이동 거리가 Windows 드래그 기준을 넘으면 해당 채널 분리 창을 연다.</summary>
    private void DragVideo(object sender, MouseEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed && _videoPress is { } press && _calibration?.Channel != press.Channel)
        {
            TrackVideoDrag(e.GetPosition(press.Source));
        }
    }

    /// <summary>영상 드래그 기준과 클릭을 구분하고 커서 위치에 분리 창을 표시한다.</summary>
    private void TrackVideoDrag(Point point)
    {
        if (_videoPress is not { } press)
        {
            return;
        }

        if (_tearOff is { } moving)
        {
            moving.Window.MoveWithPointer(VideoPopoutWindow.ToScreenDip(press.Source, point), moving.Anchor);
            return;
        }

        if (Math.Abs(point.X - press.Anchor.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(point.Y - press.Anchor.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        Point anchor = new(Math.Clamp(press.Anchor.X / press.Source.ActualWidth, 0, 1),
            Math.Clamp(press.Anchor.Y / press.Source.ActualHeight, 0, 1));
        if (Window.GetWindow(press.Source) is VideoPopoutWindow detached)
        {
            ClearVideoPress();
            if (detached.WindowState == WindowState.Normal)
            {
                detached.FollowPointer(anchor);
            }

            return;
        }

        VideoPopoutWindow popup = GetVideoWindow(press.Channel);
        _tearOff = (popup, anchor);
        popup.BeginTearOff(VideoPopoutWindow.GetDisplayedBounds(press.Source), anchor,
            VideoPopoutWindow.ToScreenDip(press.Source, point));
    }

    /// <summary>드래그가 없었던 클릭을 기존 선택 지점 중심 이동으로 보낸다.</summary>
    private async void EndVideoPress(object sender, MouseButtonEventArgs e)
    {
        if (_videoPress is not { } press)
        {
            return;
        }

        if (_tearOff is not null)
        {
            FinishTearOff(e.GetPosition(press.Source));
            e.Handled = true;
            return;
        }

        ClearVideoPress();
        if (!press.Source.IsMouseOver || _model.IsManualInputLocked)
        {
            return;
        }

        MonitorPane pane = press.Source.Tag is MonitorPane detached ? detached : Pane(press.Channel);
        if (pane.TryGetVideoOffset(e.GetPosition(pane), out Point offset))
        {
            if (_calibration?.Channel == press.Channel)
            {
                await RecordCalibrationPointAsync(new OpticalCenter(offset.X + .5, .5 - offset.Y));
            }
            else
            {
                await ResetShortcutsAsync();
                await _model.SelectChannelAsync(press.Channel);
                await _model.CenterAsync(offset.X, offset.Y);
            }
        }

        e.Handled = true;
    }

    /// <summary>마우스를 놓은 위치를 확정한 뒤 분리 창으로 포커스를 옮긴다.</summary>
    private void FinishTearOff(Point point)
    {
        if (_videoPress is not { } press || _tearOff is not { } moving)
        {
            return;
        }

        moving.Window.MoveWithPointer(VideoPopoutWindow.ToScreenDip(press.Source, point), moving.Anchor);
        ClearVideoPress();
        moving.Window.Activate();
        moving.Window.Focus();
    }

    /// <summary>마우스 캡처를 해제하고 다음 클릭을 받을 수 있게 한다.</summary>
    private void ClearVideoPress()
    {
        Border? source = _videoPress?.Source;
        _videoPress = null;
        _tearOff = null;
        source?.ReleaseMouseCapture();
    }

    /// <summary>창 포커스 전환으로 캡처가 끝나면 미완료 클릭을 버린다.</summary>
    private void CancelVideoPress(object sender, MouseEventArgs e)
    {
        _videoPress = null;
        _tearOff = null;
    }

    /// <summary>EO·IR 영상을 별도 창으로 표시하고 같은 단축키와 조작 상태를 공유한다.</summary>
    private VideoPopoutWindow GetVideoWindow(Channel channel)
    {
        if (_videoWindows.TryGetValue(channel, out var existing))
        {
            return existing.Window;
        }

        var pane = new MonitorPane();
        pane.Configure(channel);
        pane.DisplayRegions(_model.Regions, _model.ShowRegions);
        var video = new Grid { Background = Brushes.Black };
        video.Children.Add(pane);
        var crosshair = new Control
        {
            Template = (ControlTemplate)FindResource("CenterCrosshairTemplate"),
            Foreground = VideoColor(channel == Channel.Thermal),
            IsHitTestVisible = false,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        crosshair.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("IsCrosshairVisible")
            { Converter = new BooleanToVisibilityConverter() });
        var state = new TextBlock
        {
            Foreground = VideoColor(channel == Channel.Thermal),
            FontSize = 15.5,
            FontWeight = FontWeights.Bold,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 8, 2),
            IsHitTestVisible = false
        };
        state.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(channel == Channel.Thermal ? "IrStatusText" : "EoStatusText"));
        Panel.SetZIndex(state, 100);
        video.Children.Add(state);
        Panel.SetZIndex(crosshair, 95);
        video.Children.Add(crosshair);
        var border = new Border { Child = video, DataContext = _model, Focusable = true, FocusVisualStyle = null };
        border.PreviewMouseLeftButtonDown += (_, e) => BeginVideoPress(border, e);
        border.PreviewMouseMove += DragVideo;
        border.PreviewMouseLeftButtonUp += EndVideoPress;
        border.LostMouseCapture += CancelVideoPress;
        border.Tag = pane;
        AddVideoTools(border, channel == Channel.Thermal);
        var popup = new VideoPopoutWindow
        {
            Title = $"{ChannelNames.Get(channel)} VIDEO",
            Owner = this,
            Tag = channel,
            Content = border
        };

        _videoWindows.Add(channel, (popup, pane, crosshair));
        popup.PreviewKeyDown += WindowKeyDown;
        popup.PreviewKeyUp += WindowKeyUp;
        popup.Deactivated += OnDeactivated;
        popup.Activated += async (_, _) => await UpdateVideoFocusAsync(channel);
        popup.Closed += (_, _) => _videoWindows.Remove(channel);
        return popup;
    }
}

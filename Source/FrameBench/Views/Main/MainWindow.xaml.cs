using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using FrameBench.Models;
using FrameBench.ViewModels;

namespace FrameBench.Views;

/// <summary>원본 관제 화면의 입력을 ViewModel에 전달하고 영상과 대화상자를 표시한다.</summary>
public partial class MainWindow : Window
{
    private readonly MainViewModel _model;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(75) };

    private Button? _heldButton;
    private bool _closing;
    private bool _showMarkers;

    /// <summary>관제 화면의 런타임 컨트롤과 ViewModel을 연결한다.</summary>
    public MainWindow()
    {
        InitializeComponent();
        _model = App.CreateMainViewModel(new MainWindowInteraction(this));

        EoPane.Configure(Channel.Visible);
        IrPane.Configure(Channel.Thermal);
        EoPane.MediaStatusChanged += text => _model.UpdateMediaStatus(Channel.Visible, EoPane.IsDemo, text);
        IrPane.MediaStatusChanged += text => _model.UpdateMediaStatus(Channel.Thermal, IrPane.IsDemo, text);
        _model.VideoInputChanged += RenderInput;
        _timer.Tick += RefreshDisplay;

        AddRuntimeControls();
        DataContext = _model;
    }

    /// <summary>사용자 설정을 복원하고 실제 입력이 들어오기 전의 예시 이미지를 표시한다.</summary>
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _model.Load();
        UpdateRegions();
        PositionClock();
        EoPane.Visibility = Visibility.Visible;
        IrPane.Visibility = Visibility.Visible;
        EoDefaultFrame.Child = new Image { Source = DemoImages.Visible, Stretch = Stretch.Uniform };
        IrDefaultFrame.Child = new Image { Source = DemoImages.Thermal, Stretch = Stretch.Uniform };
        CenterPanel.Child = new Image { Source = DemoImages.Map, Stretch = Stretch.UniformToFill };
        var preview = new Image { Source = DemoImages.Panorama, Stretch = Stretch.Uniform, IsHitTestVisible = false };
        var host = (Grid)PanoramaImage.Parent;
        host.Children.Insert(0, preview);
        PanoramaEmptyText.Visibility = Visibility.Collapsed;
        _timer.Start();
    }

    /// <summary>렌더링을 끝내고 ViewModel의 카메라 세션을 정리한다.</summary>
    private async void OnClosed(object? sender, EventArgs e)
    {
        _closing = true;
        _timer.Stop();
        _panoramaCapture?.Cancel();
        ClearVideoPress();
        _model.VideoInputChanged -= RenderInput;
        EoPane.UseDemo();
        IrPane.UseDemo();
        await _model.CloseAsync();
    }

    /// <summary>EO·IR의 갱신된 자세와 로컬 시각을 화면에 표시한다.</summary>
    private async void RefreshDisplay(object? sender, EventArgs e)
    {
        if (await _model.RefreshAsync() is { } pose && !_closing)
        {
            EoPane.UpdatePose(pose.Visible);
            IrPane.UpdatePose(pose.Thermal);
            UpdateOpticalMarkers();
            foreach (var (channel, (_, pane, _)) in _videoWindows)
            {
                pane.UpdatePose(channel == Channel.Visible ? pose.Visible : pose.Thermal);
            }
            PcTitleBarClockText.Text = $"PC TIME  {DateTime.Now:yyyy-MM-dd HH:mm:ss}";
        }
    }

    /// <summary>채널에 해당하는 영상 뷰포트를 반환한다.</summary>
    private MonitorPane Pane(Channel channel) => channel == Channel.Visible ? EoPane : IrPane;

    /// <summary>모의 입력과 연결 해제의 경우 채널의 기본 사진을 표시한다.</summary>
    private void RenderInput(Channel channel, VideoInput input)
    {
        if (input == VideoInput.Off)
        {
            _panoramaCapture?.Cancel();
            EndCalibration("영상 연결이 끊어졌습니다.");
        }

        if (input != VideoInput.LocalFile)
        {
            Pane(channel).UseDemo();
            Pane(channel).Visibility = Visibility.Visible;
        }

        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, FitIrSlot);
    }

    /// <summary>렌즈 버튼에서 지정한 채널과 조작을 ViewModel로 전달한다.</summary>
    private async void AdjustLens(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && tag.Length > 2)
        {
            Channel channel = tag.StartsWith("Ir", StringComparison.Ordinal) ? Channel.Thermal : Channel.Visible;
            string action = tag[2..];
            if (action is "DigitalZoomOn" or "DigitalZoomOff")
            {
                await _model.SetDigitalZoomAsync(channel, action == "DigitalZoomOn");
            }
            else
            {
                await _model.AdjustLensAsync(channel, action);
            }
        }
    }

    /// <summary>선택한 채널에 자동 초점 명령을 전달한다.</summary>
    private async void AdjustFocus(object sender, RoutedEventArgs e)
    {
        if (sender is Button button)
        {
            Channel channel = Equals(button.Tag, "IR") ? Channel.Thermal : Channel.Visible;
            string caption = button.Content?.ToString() ?? "";
            await _model.AdjustFocusAsync(channel, caption.EndsWith("상태 조회", StringComparison.Ordinal),
                caption.EndsWith("OFF", StringComparison.Ordinal));
        }
    }

    /// <summary>두 모의 렌즈의 배율을 맞추도록 요청한다.</summary>
    private async void ApplySync(object sender, RoutedEventArgs e) => await _model.SyncAsync();

    /// <summary>현재 동기화 상태 초기화를 요청한다.</summary>
    private async void ResetSync(object sender, RoutedEventArgs e) => await _model.ResetSyncAsync();

    /// <summary>구역 편집 ViewModel과 연결된 소유 창을 열고 저장 여부를 전달한다.</summary>
    private async void OpenRegions(object sender, RoutedEventArgs e)
    {
        var editor = await _model.CreateZoneEditorAsync();

        var dialog = new FireSmokeZoneWindow(editor, _model.ShowRegions) { Owner = this };
        dialog.OverlayChanged += enabled =>
        {
            _model.ShowRegions = enabled;
            UpdateRegions();
        };

        if (dialog.ShowDialog() == true)
        {
            _model.SaveRegions(editor.Regions);
            UpdateRegions();
        }
    }

    /// <summary>기존 설정 보호 화면에 동일 작업 공간의 백업 상태를 연결한다.</summary>
    private void OpenSettings(object sender, RoutedEventArgs e)
    {
        var dialog = new ProtectedSettingsWindow(_model.CreateSettings()) { Owner = this };
        dialog.ShowDialog();
        UpdateRegions();
    }

    /// <summary>창 크기 변경이 끝난 뒤 시계 배지를 다시 정렬한다.</summary>
    private void SyncTitleClock(object sender, SizeChangedEventArgs e) => Dispatcher.BeginInvoke(new Action(PositionClock));

    /// <summary>정해진 로고 자리 중심에 제목줄 시계를 배치한다.</summary>
    private void PositionClock()
    {
        if (TitlePanelAnchor.ActualWidth <= 0 || TitleBarWindowButtons.ActualWidth <= 0)
        {
            return;
        }

        var root = TitleBarClockHost;
        double desired = RightControlFrame.TranslatePoint(new Point(RightControlFrame.ActualWidth / 2, 0), root).X;
        double right = TitleBarWindowButtons.TranslatePoint(new Point(), root).X - 6;
        double width = Math.Min(210, Math.Max(110, 2 * (right - desired)));
        double left = Math.Clamp(desired - width / 2, 0, Math.Max(0, right - width));

        TitleBarProgramTitle.MaxWidth = Math.Max(1, left - 20);
        PcTitleBarClockBadge.Width = width;
        PcTitleBarClockBadge.Margin = new Thickness(left, 0, 0, 0);
    }

}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using FrameBench.Models;

namespace FrameBench.Views;

public partial class MainWindow
{
    private static readonly Brush EoVideoBrush = VideoBrush(0xC9, 0xE9, 0x87);
    private static readonly Brush IrVideoBrush = VideoBrush(0xC4, 0xAF, 0xF3);

    /// <summary>원본 안내, 상태, 십자선의 EO·IR 채널색을 공통으로 반환한다.</summary>
    private static Brush VideoColor(bool ir) => ir ? IrVideoBrush : EoVideoBrush;

    /// <summary>안내 색상을 여러 영상에서 사용할 수 있는 브러시로 만든다.</summary>
    private static Brush VideoBrush(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }

    /// <summary>영상 왼쪽 위에 원본 색과 크기를 사용하는 채널별 단축키 안내를 배치한다.</summary>
    private void AddShortcutGuide(Grid host, bool ir)
    {
        var lines = new StackPanel();
        foreach (var (text, color, size, bold) in new[]
        {
            ($"{(ir ? "IR" : "EO")} CAMERA / SHORTCUT CONTROL", VideoColor(ir), 18, true),
            ("R : EO MAIN    T : IR MAIN", VideoBrush(0xFF, 0xD1, 0x66), 13, true),
            ("ARROW KEYS : PAN / TILT CONTROL", VideoBrush(0x9F, 0xE8, 0x70), 13, true),
            ("Z : PT SPEED −    C : PT SPEED +  (HOLD)", VideoBrush(0xE5, 0xB7, 0xFF), 13, true),
            ("W : ZOOM IN    S : ZOOM OUT", VideoBrush(0x8F, 0xD3, 0xFF), 13, true),
            ("A : FOCUS NEAR    D : FOCUS FAR", VideoBrush(0xFF, 0xBC, 0x8A), 13, true),
            ("키를 떼면 해당 입력이 정지합니다.", VideoBrush(0xD0, 0xD0, 0xD0), 12, false)
        })
        {
            lines.Children.Add(new TextBlock
            {
                Text = text,
                Foreground = color,
                FontSize = size,
                FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                Margin = new Thickness(0, lines.Children.Count == 0 ? 0 : 4, 0, 0)
            });
        }

        var warning = new TextBlock
        {
            Text = "자동 운용 / 잠금 중에는 수동 제어가 제한됩니다.",
            Foreground = Brushes.Salmon,
            FontSize = 13,
            Margin = new Thickness(0, 7, 0, 0)
        };
        var warningStyle = new Style(typeof(TextBlock));
        warningStyle.Setters.Add(new Setter(VisibilityProperty, Visibility.Collapsed));
        foreach (string lockState in new[] { "IsOperationLockOverlayVisible", "IsPresetScanControlLocked" })
        {
            var trigger = new DataTrigger { Binding = new Binding(lockState), Value = true };
            trigger.Setters.Add(new Setter(VisibilityProperty, Visibility.Visible));
            warningStyle.Triggers.Add(trigger);
        }

        warning.Style = warningStyle;
        lines.Children.Add(warning);
        var scale = new ScaleTransform();
        var guide = new Expander
        {
            Tag = "VideoTools",
            Template = (ControlTemplate)FindResource("VideoShortcutGuideTemplate"),
            Content = lines,
            Foreground = VideoColor(ir),
            LayoutTransform = scale,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(14)
        };
        void ScaleGuide()
        {
            double ratio = Math.Max(.4, Math.Min(1.15, Math.Min(host.ActualWidth / 1280, host.ActualHeight / 720)));
            scale.ScaleX = ratio;
            scale.ScaleY = ratio;
        }

        host.SizeChanged += (_, _) => ScaleGuide();
        guide.Loaded += (_, _) => ScaleGuide();
        Panel.SetZIndex(guide, 102);
        host.Children.Add(guide);
    }

    /// <summary>클릭 이동이 켜져 있고 영상이 연결되어 있으면 화면 모서리의 방향 안내를 표시한다.</summary>
    private static void AddVideoDirections(Grid host, bool ir)
    {
        var directions = new Grid { IsHitTestVisible = false };
        var style = new Style(typeof(Grid));
        style.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed));
        var active = new MultiDataTrigger();
        active.Conditions.Add(new Condition(new Binding(ir ? "IrConnectionStatusText" : "EoConnectionStatusText"), "Connected"));
        active.Conditions.Add(new Condition(new Binding("IsVideoClickCenterEnabled"), true));
        active.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible));
        style.Triggers.Add(active);
        directions.Style = style;
        foreach (var (symbol, horizontal, vertical) in new[]
        {
            ("◀", HorizontalAlignment.Left, VerticalAlignment.Center),
            ("▶", HorizontalAlignment.Right, VerticalAlignment.Center),
            ("▲", HorizontalAlignment.Center, VerticalAlignment.Top),
            ("▼", HorizontalAlignment.Center, VerticalAlignment.Bottom)
        })
        {
            directions.Children.Add(new TextBlock
            {
                Text = symbol,
                FontSize = 20,
                Foreground = Brushes.LightSkyBlue,
                Opacity = .55,
                HorizontalAlignment = horizontal,
                VerticalAlignment = vertical,
                Margin = new Thickness(8)
            });
        }

        Panel.SetZIndex(directions, 96);
        host.Children.Add(directions);
    }

    /// <summary>십자선 버튼을 열면 표시 선택과 원본 보정 항목을 보여 준다.</summary>
    private Border CreateCrosshairSettings(ToggleButton toggle, bool ir)
    {
        var options = new StackPanel();
        var show = new CheckBox
        {
            Content = (ir ? "IR" : "EO") + " 십자선 표시",
            Foreground = Brushes.White,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(3, 2, 3, 2)
        };
        show.SetBinding(ToggleButton.IsCheckedProperty, new Binding("IsCrosshairVisible") { Mode = BindingMode.TwoWay });
        options.Children.Add(show);

        var status = new TextBlock { Foreground = Brushes.White, FontSize = 10, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(3, 2, 3, 2) };
        var statusStyle = new Style(typeof(TextBlock));
        var noStatus = new DataTrigger { Binding = new Binding(nameof(TextBlock.Text)) { RelativeSource = RelativeSource.Self }, Value = "" };
        noStatus.Setters.Add(new Setter(VisibilityProperty, Visibility.Collapsed));
        statusStyle.Triggers.Add(noStatus);
        status.Style = statusStyle;

        var buttons = new Grid();
        buttons.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.45, GridUnitType.Star) });
        buttons.ColumnDefinitions.Add(new ColumnDefinition());
        buttons.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        buttons.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var calculate = new Button { Content = "수동 계산(4점)" };
        Channel channel = ir ? Channel.Thermal : Channel.Visible;
        var save = new Button { Content = "저장", Visibility = Visibility.Collapsed };
        var cancel = new Button { Content = "취소", Visibility = Visibility.Collapsed };
        calculate.Click += async (_, _) => await StartCalibrationAsync(channel, status, save, cancel);
        save.Click += async (_, _) => await SaveCalibrationAsync();
        cancel.Click += (_, _) => EndCalibration("보정 취소");
        var reset = new Button { Content = "기본 중심" };
        reset.Click += (_, _) =>
        {
            show.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
            EndCalibration("보정 종료");
            status.Text = _model.SaveOpticalCenter(channel, OpticalCenter.Default) ? "기본 중심 복원" : "중심 저장 실패";
            UpdateOpticalMarkers();
        };
        foreach (Button button in new[] { calculate, reset, save, cancel })
        {
            button.Padding = new Thickness(3, 2, 3, 2);
            button.Margin = new Thickness(2);
            buttons.Children.Add(button);
        }

        Grid.SetColumn(reset, 1);
        Grid.SetRow(save, 1);
        Grid.SetRow(cancel, 1);
        Grid.SetColumn(cancel, 1);
        options.Children.Add(buttons);
        options.Children.Add(status);

        var panel = new Border
        {
            Tag = "VideoTools",
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom,
            Background = new SolidColorBrush(Color.FromArgb(242, 27, 34, 41)),
            BorderBrush = toggle.Foreground,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(3),
            Child = new ScrollViewer
            {
                Content = options,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            }
        };
        panel.SetBinding(VisibilityProperty, new Binding(nameof(ToggleButton.IsChecked))
            { Source = toggle, Converter = new BooleanToVisibilityConverter() });
        return panel;
    }
}

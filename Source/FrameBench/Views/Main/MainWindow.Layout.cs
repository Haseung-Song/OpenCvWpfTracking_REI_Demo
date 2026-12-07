using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using FrameBench.Models;

namespace FrameBench.Views;

public partial class MainWindow
{
    /// <summary>원래 실행 시 부착되는 속도 옵션과 영상 모서리 조작을 구성한다.</summary>
    private void AddRuntimeControls()
    {
        var speed = LogicalDescendants(SpeedCardHost).OfType<Slider>().FirstOrDefault();
        if (speed?.Parent is Border { Parent: Grid group })
        {
            speed.Ticks = new DoubleCollection(Enumerable.Range(1, 12).Select(x => x * 5d));
            speed.LargeChange = 5;
            group.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var options = new WrapPanel();
            options.Children.Add(OutputOption("클릭 이동", "IsVideoClickCenterEnabled", Brushes.LightSkyBlue));
            options.Children.Add(OutputOption("화각 비례 감속", "IsFovSpeedEnabled", Brushes.Turquoise));
            var rows = new StackPanel();
            rows.Children.Add(options);
            rows.Children.Add(CreateTuningEditor());
            var card = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(68, 79, 88)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(126, 148, 161)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Margin = new Thickness(7, 3, 7, 2),
                Padding = new Thickness(5, 3, 5, 3),
                Child = rows
            };

            Grid.SetRow(card, group.RowDefinitions.Count - 1);
            group.Children.Add(card);
        }

        AddVideoTools(EoVideoBorder, false);
        AddVideoTools(IrVideoBorder, true);

        if (CommunicationSettingsTabControl.Items.OfType<TabItem>().FirstOrDefault(item => Equals(item.Header, "RTSP"))?.Content is ScrollViewer scroll)
        {
            scroll.Padding = new Thickness(0);
            if (scroll.Content is FrameworkElement panel)
            {
                panel.Margin = new Thickness(5, 3, 5, 3);
            }

            foreach (FrameworkElement item in LogicalDescendants(scroll).OfType<FrameworkElement>())
            {
                var margin = item.Margin;
                if (margin.Top > 4 || margin.Bottom > 4)
                {
                    item.Margin = new Thickness(margin.Left, Math.Min(4, margin.Top), margin.Right, Math.Min(4, margin.Bottom));
                }

                if (item is Border { Height: 1 })
                {
                    item.Margin = new Thickness(margin.Left, 6, margin.Right, 6);
                }
            }
        }

        IrVideoContainer.SizeChanged += (_, _) => FitIrSlot();
    }

    /// <summary>원래 속도 옵션 체크박스를 기존 표시 위치에 놓는다.</summary>
    private static CheckBox OutputOption(string caption, string path, Brush foreground)
    {
        var checkBox = new CheckBox { Content = caption, Foreground = foreground, Margin = new Thickness(0, 0, 10, 0) };
        checkBox.SetBinding(ToggleButton.IsCheckedProperty, new Binding(path) { Mode = BindingMode.TwoWay });
        return checkBox;
    }

    /// <summary>EO·IR 감속 강도와 최소 속도를 조정하는 기존 접이식 입력란을 만든다.</summary>
    private Expander CreateTuningEditor()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 4) };
        foreach (string camera in new[] { "Eo", "Ir" })
        {
            row.Children.Add(new TextBlock { Text = camera.ToUpperInvariant() + " 강도", FontSize = 10,
                Foreground = camera == "Eo" ? Brushes.Cyan : Brushes.Plum, VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(TuningInput(camera + "SpeedExponent", 32));
            row.Children.Add(new TextBlock { Text = "최소", FontSize = 10, Foreground = Brushes.LightGray,
                VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(TuningInput(camera + "MinimumSpeed", 28));
        }

        var grid = new DockPanel();
        var apply = new Button { Content = "적용", Width = 42, Height = 24, FontSize = 10 };
        apply.Click += (_, _) =>
        {
            foreach (TextBox item in row.Children.OfType<TextBox>())
            {
                item.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            }
        };
        DockPanel.SetDock(apply, Dock.Right);
        grid.Children.Add(apply);
        grid.Children.Add(new Viewbox { Child = row, StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Left });

        return new Expander
        {
            Header = "감속 설정 · 강도 1~4 / 최소 1~60",
            Content = grid, Foreground = Brushes.LightSkyBlue, Margin = new Thickness(8, 2, 0, 0)
        };
    }

    /// <summary>해당 채널에 연결한 모의 감속 설정 값을 편집한다.</summary>
    private static TextBox TuningInput(string path, double width)
    {
        var input = new TextBox { Width = width, FontSize = 10, Margin = new Thickness(3, 0, 6, 0), Padding = new Thickness(2, 0, 2, 0) };
        input.SetBinding(TextBox.TextProperty, new Binding(path) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.LostFocus });
        return input;
    }

    /// <summary>영상 모서리에서 십자선과 배율 표시를 전환할 수 있게 한다.</summary>
    private void AddVideoTools(Border border, bool ir)
    {
        if (border.Child is not Grid grid)
        {
            return;
        }

        Brush color = VideoColor(ir);
        var crosshair = new ToggleButton
        {
            Width = 76, Height = 22, Content = "십자선 ⚙", FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
            FontWeight = FontWeights.Bold, Background = new SolidColorBrush(Color.FromArgb(230, 27, 34, 41)),
            Foreground = color, BorderBrush = new SolidColorBrush(Color.FromRgb(83, 97, 109)),
            Template = (ControlTemplate)FindResource("VideoToolToggle")
        };
        var settings = CreateCrosshairSettings(crosshair, ir);
        var ratioRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Bottom
        };
        ratioRow.SetBinding(VisibilityProperty, new Binding("IsContextPanelsVisible")
            { Converter = new BooleanToVisibilityConverter() });
        var ratioToggle = new ToggleButton
        {
            Content = "배율", Width = 36, Height = 22, FontSize = 11, FontWeight = FontWeights.Bold,
            Foreground = color, Background = crosshair.Background, BorderBrush = crosshair.BorderBrush,
            Template = crosshair.Template
        };
        ratioToggle.SetBinding(ToggleButton.IsCheckedProperty,
            new Binding("IsZoomRatioOverlayVisible") { Mode = BindingMode.TwoWay });
        ratioRow.Children.Add(ratioToggle);
        var ratio = new TextBlock { Foreground = color, FontSize = 14, Margin = new Thickness(3, 0, 0, 0) };
        ratio.SetBinding(TextBlock.TextProperty, new Binding(ir ? "IrZoomRatioOverlayText" : "EoZoomRatioOverlayText"));
        ratio.SetBinding(VisibilityProperty, new Binding("IsZoomRatioOverlayVisible") { Converter = new BooleanToVisibilityConverter() });
        ratioRow.Children.Add(ratio);
        Panel.SetZIndex(ratioRow, 101);
        Panel.SetZIndex(crosshair, 101);
        Panel.SetZIndex(settings, 102);
        grid.Children.Add(ratioRow);
        grid.Children.Add(crosshair);
        grid.Children.Add(settings);

        void PlaceTools()
        {
            double scale = Math.Min(grid.ActualWidth / DemoScene.FrameWidth, grid.ActualHeight / DemoScene.FrameHeight);
            double frameWidth = DemoScene.FrameWidth * scale;
            double frameHeight = DemoScene.FrameHeight * scale;
            if (frameWidth <= 16 || frameHeight <= 67)
            {
                return;
            }

            double left = (grid.ActualWidth - frameWidth) / 2 + 8;
            double bottom = (grid.ActualHeight - frameHeight) / 2;
            ratioRow.Margin = new Thickness(left, 0, 0, bottom + 1);
            crosshair.Margin = new Thickness(left, 0, 0, bottom + 33);
            settings.Margin = new Thickness(left, 0, 0, bottom + 59);
            settings.Width = Math.Min(Math.Clamp(frameWidth * .36, 174, 238), frameWidth - 16);
            settings.MaxHeight = Math.Min(frameHeight * .36, frameHeight - 67);
            System.Windows.Documents.TextElement.SetFontSize(settings, frameWidth < 400 ? 10 : 11);
        }

        grid.Loaded += (_, _) => PlaceTools();
        grid.SizeChanged += (_, _) => PlaceTools();
        AddShortcutGuide(grid, ir);
        AddVideoDirections(grid, ir);
    }

    /// <summary>원래 IR 영역의 가로세로비와 하단 빈 프레임 높이를 유지한다.</summary>
    private void FitIrSlot()
    {
        if (Grid.GetColumn(IrVideoContainer) != 1)
        {
            CenterPanel.Height = 295;
            return;
        }

        double width = IrVideoContainer.ActualWidth;
        if (width <= 4)
        {
            return;
        }

        double aspect = _model.Read("IrConnectionStatusText", "") == "Connected"
            ? (double)DemoImages.Thermal.PixelWidth / DemoImages.Thermal.PixelHeight : 4d / 3;
        double height = Math.Max(120, Math.Min(522, (width - 4) / aspect + 4));
        if (Math.Abs(IrVideoContainer.Height - height) > .1)
        {
            IrVideoContainer.Height = height;
        }

        CenterPanel.Height = 295 + 345 - height;
    }

    /// <summary>WPF 논리 트리에서 런타임에 삽입할 컨트롤의 부모를 찾는다.</summary>
    private static IEnumerable<DependencyObject> LogicalDescendants(DependencyObject? root)
    {
        if (root is null)
        {
            yield break;
        }

        foreach (DependencyObject child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (DependencyObject descendant in LogicalDescendants(child))
            {
                yield return descendant;
            }
        }
    }
}
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FrameBench.Models;
using FrameBench.Services;
using Microsoft.Win32;

namespace FrameBench.Views;

public partial class MainWindow
{
    /// <summary>포커스가 다른 창에 넘어가면 누르고 있던 방향 버튼을 해제한다.</summary>
    private async void OnDeactivated(object? sender, EventArgs e)
    {
        if (_closing)
        {
            return;
        }

        ClearVideoPress();
        await ResetShortcutsAsync();
        if (_heldButton is Button button)
        {
            await ReleaseAsync(button);
        }
    }

    /// <summary>원본 제목줄의 더블클릭과 창 끌기를 처리한다.</summary>
    private void TitleBarDown(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject source)
        {
            while (source is Visual && source != sender)
            {
                if (source is Button)
                {
                    return;
                }

                source = VisualTreeHelper.GetParent(source);
            }
        }

        if (e.ClickCount == 2)
        {
            ToggleMaximize(sender, e);
        }
        else if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    /// <summary>현재 창을 작업 표시줄로 최소화한다.</summary>
    private void MinimizeWindow(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    /// <summary>원래 창 크기와 최대화 표시를 전환한다.</summary>
    private void ToggleMaximize(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        MaximizeWindowGlyph.Visibility = WindowState == WindowState.Maximized ? Visibility.Collapsed : Visibility.Visible;
        RestoreWindowGlyph.Visibility = WindowState == WindowState.Maximized ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>현재 화면을 닫는다.</summary>
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();

    /// <summary>카메라 조작 중 포인터를 누르면 연속 방향 이동을 시작한다.</summary>
    private async void BeginMove(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        await ResetShortcutsAsync();
        ((Button)sender).Focus();
        _heldButton = (Button)sender;
        await _model.BeginDirectionAsync(_heldButton.Tag as string);
    }

    /// <summary>방향 버튼에서 포인터를 놓으면 이동을 정지한다.</summary>
    private async void EndMove(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        await ReleaseAsync((Button)sender);
    }

    /// <summary>누른 버튼 영역 밖에서는 연속 이동을 정지한다.</summary>
    private async void LeaveMove(object sender, MouseEventArgs e) => await ReleaseAsync((Button)sender);

    /// <summary>선택한 방향 버튼에 Space나 Enter를 누르면 이동을 시작한다.</summary>
    private async void BeginKeyboardMove(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Space or Key.Enter)
        {
            e.Handled = true;
            if (!e.IsRepeat)
            {
                _heldButton = (Button)sender;
                await _model.BeginDirectionAsync(_heldButton.Tag as string);
            }
        }
    }

    /// <summary>키를 놓으면 선택 방향의 이동을 멈춘다.</summary>
    private async void EndKeyboardMove(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Space or Key.Enter)
        {
            e.Handled = true;
            await ReleaseAsync((Button)sender);
        }
    }

    /// <summary>실제로 눌린 버튼에 대한 해제 동작만 반영한다.</summary>
    private async Task ReleaseAsync(Button button)
    {
        if (_heldButton == button && !_closing)
        {
            _heldButton = null;
            await _model.StopAsync();
        }
    }

    /// <summary>사용자가 선택한 로컬 파노라마 이미지를 읽는다.</summary>
    private async void LoadPanorama(object sender, RoutedEventArgs e)
    {
        if (_panoramaCapture is not null || _model.IsManualInputLocked)
        {
            return;
        }

        var dialog = new OpenFileDialog
        {
            Title = "파노라마 또는 겹치는 사진 선택",
            Filter = "이미지 파일|*.png;*.jpg;*.jpeg;*.bmp",
            Multiselect = true
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        LoadPanoramaImageButton.IsEnabled = false;
        NewPanoramaButton.IsEnabled = false;
        try
        {
            if (dialog.FileNames.Length == 1)
            {
                using var image = File.OpenRead(dialog.FileName);
                SetPanorama(BitmapFrame.Create(image, BitmapCreateOptions.None, BitmapCacheOption.OnLoad), Path.GetFileName(dialog.FileName));
            }
            else
            {
                await StitchPanoramaAsync(dialog.FileNames);
            }
        }
        catch (InvalidDataException ex)
        {
            PanoramaFileNameText.Text = ex.Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or OpenCvSharp.OpenCVException or DllNotFoundException)
        {
            PanoramaFileNameText.Text = "사진을 읽거나 정합할 수 없습니다.";
        }
        finally
        {
            PanoramaLoadingOverlay.Visibility = Visibility.Collapsed;
            LoadPanoramaImageButton.IsEnabled = true;
            NewPanoramaButton.IsEnabled = true;
        }
    }

    /// <summary>독립 사진 정합을 백그라운드에서 실행하고 결과를 기존 파노라마 영역에 표시한다.</summary>
    private async Task StitchPanoramaAsync(string[] paths)
    {
        if (paths.Length is < 2 or > 12)
        {
            throw new InvalidDataException("겹치는 사진을 2~12장 선택하세요.");
        }

        PanoramaLoadingText.Text = "파노라마 사진 정합 중";
        PanoramaLoadingOverlay.Visibility = Visibility.Visible;
        byte[] png = await Task.Run(() => PanoramaStitcher.Stitch(paths));
        if (!_closing)
        {
            using var image = new MemoryStream(png);
            SetPanorama(BitmapFrame.Create(image, BitmapCreateOptions.None, BitmapCacheOption.OnLoad),
                $"파노라마 사진 정합 · {paths.Length}장");
            PanoramaImage.SetCurrentValue(VisibilityProperty, Visibility.Visible);
        }
    }

    /// <summary>파노라마와 파일 표시명을 교체한다.</summary>
    private void SetPanorama(BitmapSource image, string caption)
    {
        if (PanoramaImage.Parent is Grid host && host.Children[0] is Image preview && preview != PanoramaImage)
        {
            preview.Visibility = Visibility.Collapsed;
        }

        PanoramaImage.Source = image;
        PanoramaEmptyText.Visibility = Visibility.Collapsed;
        PanoramaFileNameText.Text = caption;
    }

    /// <summary>연결 버튼으로 파노라마 위의 프리셋 위치를 표시하거나 숨긴다.</summary>
    private void TogglePanoramaMarkers(object sender, RoutedEventArgs e)
    {
        _showMarkers = !_showMarkers;
        PanoramaPresetHost.Children.Clear();
        if (!_showMarkers)
        {
            PanoramaPresetStatusText.Text = "PRESET COORDINATES HIDDEN";
            return;
        }

        foreach (Preset point in _model.PanoramaPresets)
        {
            var marker = new Border
            {
                Background = Brushes.DarkSlateBlue,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(PanoramaPresetHost.ActualWidth * Math.Clamp((point.Pose.Pan + 72) / 144, 0, .95), 0, 0, 0),
                Child = new TextBlock { Text = point.Name, Foreground = Brushes.White, Padding = new Thickness(3) }
            };
            PanoramaPresetHost.Children.Add(marker);
        }

        PanoramaPresetStatusText.Text = $"PRESETS · {PanoramaPresetHost.Children.Count}";
    }

    /// <summary>파노라마를 더블클릭하면 원본 위치에서 별도 확대 창을 연다.</summary>
    private void ExpandPanorama(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && PanoramaImage.Source is ImageSource image)
        {
            new Window
            {
                Title = "PANORAMA", Owner = this, Width = 1000, Height = 520, Background = Brushes.Black,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new Image { Source = image, Stretch = Stretch.Uniform }
            }.ShowDialog();
        }
    }

    /// <summary>두 영상의 구역 표시 여부를 적용한다.</summary>
    private void UpdateRegions()
    {
        EoPane.DisplayRegions(_model.Regions, _model.ShowRegions);
        IrPane.DisplayRegions(_model.Regions, _model.ShowRegions);
        foreach (var (_, pane, _) in _videoWindows.Values)
        {
            pane.DisplayRegions(_model.Regions, _model.ShowRegions);
        }
    }
}

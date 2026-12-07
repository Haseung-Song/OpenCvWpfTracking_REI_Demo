using System.Windows;
using FrameBench.Models;

namespace FrameBench.Views;

public partial class MainWindow
{
    private CancellationTokenSource? _panoramaCapture;

    /// <summary>선택 각도에 맞춰 모의 프레임을 구성하고 오른쪽 장비 제어 영역에 진행 상태를 표시한다.</summary>
    private async void CreatePanorama(object sender, RoutedEventArgs e)
    {
        if (_panoramaCapture is not null || _model.IsManualInputLocked || !_model.IsControlAvailable(_model.ActiveChannel))
        {
            return;
        }

        using var capture = new CancellationTokenSource();
        _panoramaCapture = capture;
        var channel = _model.ActiveChannel;
        int rows = _model.PanoramaRows;
        NewPanoramaButton.IsEnabled = false;
        try
        {
            await ResetShortcutsAsync();
            await _model.StartPanoramaCaptureAsync();
            PanoramaLoadingOverlay.Visibility = Visibility.Visible;
            var panorama = await DemoScene.CreateSweepAsync(channel, rows, frames =>
            {
                PanoramaLoadingText.Text = $"모의 파노라마 촬영 중 · {frames} / {rows * 36}";
                _model.UpdatePanoramaMessage(PanoramaLoadingText.Text);
            }, capture.Token);
            SetPanorama(panorama, $"{ChannelNames.Get(channel)} 모의 파노라마 · {rows * 12}°");
        }
        catch (OperationCanceledException) when (capture.IsCancellationRequested)
        {
        }
        finally
        {
            _model.EndPanoramaCapture();
            _panoramaCapture = null;
            PanoramaLoadingOverlay.Visibility = Visibility.Collapsed;
            NewPanoramaButton.IsEnabled = true;
        }
    }

    /// <summary>선택한 각도와 프레임 수를 파노라마 제목 아래에 표시한다.</summary>
    private void SelectCaptureRange(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_model is not null && sender is System.Windows.Controls.ComboBox { SelectedIndex: >= 0 } selector)
        {
            _model.UpdateCaptureRange(selector.SelectedIndex);
        }
    }
}

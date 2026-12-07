using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using FrameBench.Models;

namespace FrameBench.Views;

public partial class MainWindow
{
    private sealed class Calibration(Channel channel, CameraPose origin, TextBlock status, Button save, Button cancel)
    {
        public Channel Channel { get; } = channel;
        public CameraPose Origin { get; } = origin;
        public TextBlock Status { get; } = status;
        public Button Save { get; } = save;
        public Button Cancel { get; } = cancel;
        public List<(OpticalCenter Center, double Zoom)> Points { get; } = [];
        public OpticalCenter? Candidate { get; set; }
    }

    private Calibration? _calibration;

    /// <summary>현재 팬·틸트 자세를 기준으로 네 지점을 선택하기 시작한다.</summary>
    private async Task StartCalibrationAsync(Channel channel, TextBlock status, Button save, Button cancel)
    {
        EndCalibration("보정 종료");
        if (_model.IsManualInputLocked || !_model.IsControlAvailable(channel))
        {
            status.Text = "모의 카메라를 연결한 뒤 시작하세요.";
            return;
        }

        await ResetShortcutsAsync();
        await _model.SelectChannelAsync(channel);
        CameraPose pose = await _model.ReadCalibrationPoseAsync(channel);
        _calibration = new Calibration(channel, pose, status, save, cancel);
        cancel.Visibility = Visibility.Visible;
        status.Text = "1/4 · 낮은 줌에서 기준물 A 클릭";
    }

    /// <summary>두 줌 단계의 기준물 위치를 확인하고 교점을 십자선에 미리 표시한다.</summary>
    private async Task RecordCalibrationPointAsync(OpticalCenter selected)
    {
        if (_calibration is not { Candidate: null } session)
        {
            return;
        }

        CameraPose pose = await _model.ReadCalibrationPoseAsync(session.Channel);
        if (Math.Abs(pose.Pan - session.Origin.Pan) > .01 || Math.Abs(pose.Tilt - session.Origin.Tilt) > .01)
        {
            EndCalibration("PAN/TILT가 변경되었습니다. 다시 시작하세요.");
            return;
        }

        const double sameZoomTolerance = .04;
        bool validZoom = session.Points.Count switch
        {
            1 => Math.Abs(pose.Zoom - session.Points[0].Zoom) <= sameZoomTolerance,
            2 => pose.Zoom - session.Points[0].Zoom >= .15,
            3 => Math.Abs(pose.Zoom - session.Points[2].Zoom) <= sameZoomTolerance,
            _ => true
        };
        if (!validZoom)
        {
            session.Status.Text = session.Points.Count == 2 ? "줌을 더 높인 뒤 기준물 A를 클릭하세요." : "같은 줌에서 기준물 B를 클릭하세요.";
            return;
        }

        session.Points.Add((selected, pose.Zoom));
        if (session.Points.Count < 4)
        {
            session.Status.Text = session.Points.Count switch
            {
                1 => "2/4 · 같은 낮은 줌에서 기준물 B 클릭",
                2 => "3/4 · 줌을 높인 뒤 같은 기준물 A 클릭",
                _ => "4/4 · 같은 높은 줌에서 기준물 B 클릭"
            };
            return;
        }

        var p = session.Points;
        if (!OpticalCenter.TryIntersect(p[0].Center, p[1].Center, p[2].Center, p[3].Center, out OpticalCenter center))
        {
            EndCalibration("교점을 계산할 수 없습니다. 다른 기준점을 선택하세요.");
            return;
        }

        session.Candidate = center;
        session.Save.Visibility = Visibility.Visible;
        _model.Set("IsCrosshairVisible", true);
        session.Status.Text = "교점 계산 완료 · 십자선 확인 후 저장";
        UpdateOpticalMarkers();
    }

    /// <summary>보정 교점을 저장하고 취소하거나 실패했을 때 이전 저장값을 유지한다.</summary>
    private async Task SaveCalibrationAsync()
    {
        if (_calibration is { Candidate: { } candidate } session)
        {
            CameraPose pose = await _model.ReadCalibrationPoseAsync(session.Channel);
            if (Math.Abs(pose.Pan - session.Origin.Pan) > .01 || Math.Abs(pose.Tilt - session.Origin.Tilt) > .01 ||
                Math.Abs(pose.Zoom - session.Points[3].Zoom) > .04)
            {
                EndCalibration("위치나 줌이 변경되었습니다. 다시 시작하세요.");
                return;
            }

            EndCalibration(_model.SaveOpticalCenter(session.Channel, candidate) ? "십자선 중심 저장 완료" : "십자선 중심 저장 실패");
        }
    }

    /// <summary>점 선택을 종료하고 일시적인 미리보기를 제거한다.</summary>
    private void EndCalibration(string status)
    {
        if (_calibration is { } session)
        {
            _calibration = null;
            session.Status.Text = status;
            session.Save.Visibility = Visibility.Collapsed;
            session.Cancel.Visibility = Visibility.Collapsed;
            UpdateOpticalMarkers();
        }
    }

    /// <summary>각 영상에서 렌더링된 영역의 보정 좌표로 십자선을 이동한다.</summary>
    private void UpdateOpticalMarkers()
    {
        PositionMarker(EoPane, EoCrosshairMarker);
        PositionMarker(IrPane, IrCrosshairMarker);
        foreach (var (_, pane, crosshair) in _videoWindows.Values)
        {
            PositionMarker(pane, crosshair);
        }
    }

    /// <summary>작업 공간의 채널별 저장값 또는 미리보기 좌표를 표시한다.</summary>
    private void PositionMarker(MonitorPane pane, Control marker)
    {
        if (marker.Parent is not Grid host || pane.ActualWidth <= 0 || pane.ActualHeight <= 0)
        {
            return;
        }

        OpticalCenter center = _calibration is { Candidate: { } candidate } session && session.Channel == pane.Channel
            ? candidate : _model.GetOpticalCenter(pane.Channel);
        Point target = pane.GetVideoPoint(center, host);
        double x = target.X - host.ActualWidth / 2;
        double y = target.Y - host.ActualHeight / 2;
        if (marker.RenderTransform is not TranslateTransform transform || transform.X != x || transform.Y != y)
        {
            marker.RenderTransform = new TranslateTransform(x, y);
        }
    }
}

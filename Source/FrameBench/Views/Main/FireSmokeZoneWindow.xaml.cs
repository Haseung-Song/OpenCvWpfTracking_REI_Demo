using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FrameBench.Models;
using FrameBench.ViewModels;

namespace FrameBench.Views;

/// <summary>EO·IR 장면을 현재 시점이나 프리셋 시점에서 구역과 함께 편집한다.</summary>
public partial class FireSmokeZoneWindow : Window
{
    private readonly ZoneEditorViewModel _model;

    public event Action<bool>? OverlayChanged;

    /// <summary>기존 구역 편집 화면에 채널별 장면 ViewModel을 연결한다.</summary>
    public FireSmokeZoneWindow(ZoneEditorViewModel model, bool overlayEnabled)
    {
        _model = model;

        InitializeComponent();
        DataContext = model;
        ShowOverlay.IsChecked = overlayEnabled;
        Preview.RegionDrawn += AddScene;
        LoadChannel(model.Channel);
    }

    /// <summary>표시 옵션을 구역 저장과 독립적으로 메인 창에 알린다.</summary>
    private void ChangeOverlay(object sender, RoutedEventArgs e) =>
        OverlayChanged?.Invoke(ShowOverlay.IsChecked == true);

    /// <summary>선택한 영상 채널의 저장 장면을 불러온다.</summary>
    private void SelectChannel(object sender, RoutedEventArgs e) =>
        LoadChannel(Equals(((Button)sender).Tag, "IR") ? Channel.Thermal : Channel.Visible);

    /// <summary>선택 채널의 화면과 목록에 현재 자세 및 기존 장면을 표시한다.</summary>
    private void LoadChannel(Channel channel)
    {
        _model.SelectChannel(channel);
        ChooseEo.Background = channel == Channel.Visible ? Brushes.SteelBlue : Brushes.DarkSlateGray;
        ChooseIr.Background = channel == Channel.Thermal ? Brushes.SteelBlue : Brushes.DarkSlateGray;
        ChannelHeading.Text = $"{ChannelNames.Get(channel)} / REFERENCE SNAPSHOT";
        Preview.Configure(channel);
        DetailPreview.Configure(channel);
        ScenePresets.ItemsSource = _model.ChannelPresets.ToArray();
        ScenePresets.SelectedIndex = 0;
        RefreshScenes();
        ShowSnapshot(null);
    }

    /// <summary>선택한 프리셋 자세로 모의 참고 장면을 변경한다.</summary>
    private void CapturePreset(object sender, RoutedEventArgs e)
    {
        if (ScenePresets.SelectedItem is Preset point)
        {
            Scenes.SelectedIndex = -1;
            _model.CapturePreset(point);
            ShowSnapshot(null);
            CaptureHint.Text = $"{point.Name} 모의 시점으로 캡처";
        }
    }

    /// <summary>모의 참고 영상에서 새 구역을 그리도록 전환한다.</summary>
    private void StartDrawing(object sender, RoutedEventArgs e)
    {
        _model.BeginDrawing(Scenes.SelectedItem as Region, redraw: false);
        Scenes.SelectedIndex = -1;
        Preview.UpdatePose(_model.CapturePose);
        Preview.DisplayRegions([], false);
        Preview.IsEditing = true;
        Hint.Text = "영상에서 사각형을 그리세요.";
    }

    /// <summary>현재 저장 장면의 영역을 새 좌표로 바꾼다.</summary>
    private void StartRedraw(object sender, RoutedEventArgs e)
    {
        if (Scenes.SelectedItem is not Region scene)
        {
            Hint.Text = "먼저 저장 장면을 선택하세요.";
            return;
        }

        _model.BeginDrawing(scene, redraw: true);
        Scenes.SelectedIndex = -1;
        Preview.UpdatePose(_model.CapturePose);
        Preview.DisplayRegions([], false);
        Preview.IsEditing = true;
        Hint.Text = "영상에서 사각형을 그리세요.";
    }

    /// <summary>영상 좌표를 정규화한 구역과 모의 촬영 자세를 저장 후보에 반영한다.</summary>
    private void AddScene(Channel channel, Rect bounds)
    {
        if (_model.AddScene(channel, bounds, SelectedText(ZoneKind), SelectedText(ZoneTarget)) is Region region)
        {
            RefreshScenes();
            Scenes.SelectedItem = region;
            Hint.Text = "저장을 눌러 장면을 적용하세요.";
        }
    }

    /// <summary>선택한 장면을 두 미리보기에 함께 표시한다.</summary>
    private void ShowScene(object sender, SelectionChangedEventArgs e) => ShowSnapshot(Scenes.SelectedItem as Region);

    /// <summary>저장 장면의 위치와 구역을 화면에 복원한다.</summary>
    private void ShowSnapshot(Region? scene)
    {
        if (Preview is null || DetailPreview is null)
        {
            return;
        }

        Preview.IsEditing = false;
        CameraPose pose = scene?.ScenePose ?? _model.CapturePose;
        Preview.UpdatePose(pose);
        Preview.DisplayRegions(scene is null ? [] : [scene], scene is not null);
        CaptureStatus.Text = $"{ChannelNames.Get(_model.Channel)}\nSIM\n{pose.Pan:0.0}° / {pose.Tilt:0.0}°\n{pose.Zoom:0.00}×\n{(scene is null ? "현재 시점" : "저장 장면")}\n모의 카메라";
        DetailPreview.Visibility = scene is null ? Visibility.Collapsed : Visibility.Visible;
        ZoneCaption.Text = scene is null ? "저장된 구역 없음" : $"{scene.Name} / {scene.Kind} / {scene.Target}";
        if (scene is not null)
        {
            DetailPreview.UpdatePose(pose);
            DetailPreview.DisplayRegions([scene], true);
            ZoneKind.SelectedIndex = scene.Kind == "경고" ? 1 : 0;
            ZoneTarget.SelectedIndex = scene.Target == "FIRE" ? 1 : scene.Target == "SMOKE" ? 2 : 0;
        }
    }

    /// <summary>장면의 경계 좌표와 이름을 기존 화면의 상세 동작으로 표시한다.</summary>
    private void ShowDetails(object sender, RoutedEventArgs e)
    {
        if (Scenes.SelectedItem is Region region)
        {
            MessageBox.Show(this, $"{region.Label}\n{region.Kind} / {region.Target}\n위치 {region.X:P0}, {region.Y:P0}\n크기 {region.Width:P0} × {region.Height:P0}",
                "장면 상세", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    /// <summary>선택한 구역의 유형과 탐지 대상을 편집한다.</summary>
    private void EditZone(object sender, RoutedEventArgs e)
    {
        if (Scenes.SelectedItem is Region scene)
        {
            Region edited = _model.Edit(scene, SelectedText(ZoneKind), SelectedText(ZoneTarget));
            RefreshScenes();
            Scenes.SelectedItem = edited;
        }
    }

    /// <summary>선택한 장면과 해당 구역을 편집 목록에서 삭제한다.</summary>
    private void DeleteScene(object sender, RoutedEventArgs e)
    {
        if (Scenes.SelectedItem is Region region)
        {
            _model.Delete(region);
            RefreshScenes();
            Hint.Text = "장면을 삭제했습니다. 저장을 눌러 적용하세요.";
        }
    }

    /// <summary>콤보박스에서 선택한 설정 이름을 읽는다.</summary>
    private static string SelectedText(ComboBox combo) => (combo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? "";

    /// <summary>현재 채널의 장면 목록을 갱신한다.</summary>
    private void RefreshScenes() => Scenes.ItemsSource = _model.ChannelScenes.ToArray();

    /// <summary>메인 화면에 편집 결과를 반환한다.</summary>
    private void Save(object sender, RoutedEventArgs e) => DialogResult = true;
}
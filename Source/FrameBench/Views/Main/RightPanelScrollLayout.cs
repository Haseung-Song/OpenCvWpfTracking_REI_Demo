using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace FrameBench.Views
{
    /// <summary>오른쪽 패널의 스크롤 양 끝에서 걸친 문구와 조작 행을 정리하고, 중간 위치에서도 슬라이더 행을 보호한다.</summary>
    public static class RightPanelScrollLayout
    {
        public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
            "IsEnabled", typeof(bool), typeof(RightPanelScrollLayout), new PropertyMetadata(false, OnIsEnabledChanged));

        private static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached(
            "State", typeof(EndpointLayout), typeof(RightPanelScrollLayout));

        /// <summary>지정한 스크롤 영역에 경계 정렬이 적용되는지 반환한다.</summary>
        public static bool GetIsEnabled(DependencyObject element)
        {
            return (bool)element.GetValue(IsEnabledProperty);
        }

        /// <summary>지정한 스크롤 영역에 경계 정렬을 적용하거나 해제한다.</summary>
        public static void SetIsEnabled(DependencyObject element, bool value)
        {
            element.SetValue(IsEnabledProperty, value);
        }

        /// <summary>스크롤 영역의 경계 정렬 이벤트를 변경된 설정에 맞춰 연결한다.</summary>
        private static void OnIsEnabledChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
        {
            if (!(element is ScrollViewer viewer))
            {
                return;
            }

            if ((bool)e.NewValue)
            {
                viewer.SetValue(StateProperty, new EndpointLayout(viewer));
            }
            else if (viewer.GetValue(StateProperty) is EndpointLayout state)
            {
                state.Detach();
                viewer.ClearValue(StateProperty);
            }
        }

        private sealed class EndpointLayout
        {
            private const double EdgeTolerance = 0.1;

            private readonly ScrollViewer _viewer;

            private ScrollContentPresenter? _viewport;

            private RectangleGeometry? _edgeClip;

            private DispatcherOperation? _update;

            private bool IsAtScrollableEndpoint =>
                _viewer.ScrollableHeight > EdgeTolerance &&
                (_viewer.VerticalOffset <= EdgeTolerance ||
                 _viewer.ScrollableHeight - _viewer.VerticalOffset <= EdgeTolerance);

            /// <summary>스크롤 위치와 크기가 바뀔 때 실제 보이는 영역의 두 경계를 다시 계산한다.</summary>
            internal EndpointLayout(ScrollViewer viewer)
            {
                _viewer = viewer;
                _viewer.ScrollChanged += OnScrollChanged;
                _viewer.SizeChanged += OnSizeChanged;
                QueueUpdate();
            }

            /// <summary>예약한 갱신과 이벤트를 해제하고 스크롤 영역의 원래 표시를 복원한다.</summary>
            internal void Detach()
            {
                _viewer.ScrollChanged -= OnScrollChanged;
                _viewer.SizeChanged -= OnSizeChanged;
                _update?.Abort();
                ClearEdgeClip();
            }

            /// <summary>오른쪽 패널 스크롤 자체가 이동하거나 내용 높이가 바뀐 경우 갱신을 예약한다.</summary>
            private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
            {
                if (ReferenceEquals(e.OriginalSource, _viewer))
                {
                    QueueUpdate();
                }
            }

            /// <summary>창 크기 변경으로 달라진 뷰포트의 표시 범위를 계산하도록 예약한다.</summary>
            private void OnSizeChanged(object sender, SizeChangedEventArgs e)
            {
                QueueUpdate();
            }

            /// <summary>같은 레이아웃 단계에서 발생한 갱신 요청을 한 번으로 합친다.</summary>
            private void QueueUpdate()
            {
                if (_viewer.ScrollableHeight <= EdgeTolerance)
                {
                    ClearEdgeClip();
                    return;
                }

                if (_update == null && !_viewer.Dispatcher.HasShutdownStarted)
                {
                    _update = _viewer.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(UpdateViewportClip));
                }
            }

            /// <summary>현재 스크롤 위치에서 경계에 걸친 항목을 제외할 표시 범위를 적용한다.</summary>
            private void UpdateViewportClip()
            {
                _update = null;

                if (_viewer.ScrollableHeight <= EdgeTolerance)
                {
                    ClearEdgeClip();
                    return;
                }

                var viewport = _viewer.Template?.FindName("PART_ScrollContentPresenter", _viewer) as ScrollContentPresenter;
                if (!ReferenceEquals(viewport, _viewport))
                {
                    ClearEdgeClip();
                    _viewport = viewport;
                }

                if (viewport == null || viewport.ActualHeight <= 0 || viewport.ActualWidth <= 0 ||
                    (viewport.Clip != null && !ReferenceEquals(viewport.Clip, _edgeClip)))
                {
                    return;
                }

                var rows = new List<Rect>();
                CollectRows(viewport, viewport, rows, includeAllRows: IsAtScrollableEndpoint);

                // 위·아래에서 행 가운데를 자르는 경우에만 가장 가까운 행 경계까지 표시 범위를 줄인다.
                // Clip만 적용해 원래 스크롤 범위, 입력 위치와 기본 화면의 높이를 유지한다.
                double top = 0;
                rows.Sort((left, right) => left.Top.CompareTo(right.Top));
                foreach (Rect row in rows)
                {
                    if (row.Top < top - EdgeTolerance && row.Bottom > top + EdgeTolerance)
                    {
                        top = row.Bottom;
                    }
                }

                double height = viewport.ActualHeight;
                double bottom = height;
                rows.Sort((left, right) => right.Bottom.CompareTo(left.Bottom));
                foreach (Rect row in rows)
                {
                    if (row.Bottom > bottom + EdgeTolerance && row.Top < bottom - EdgeTolerance)
                    {
                        bottom = row.Top;
                    }
                }

                if (bottom <= top || (top == 0 && bottom == height))
                {
                    ClearEdgeClip();
                    return;
                }

                var bounds = new Rect(0, top, viewport.ActualWidth, bottom - top);
                if (_edgeClip == null)
                {
                    _edgeClip = new RectangleGeometry(bounds);
                    viewport.SetCurrentValue(UIElement.ClipProperty, _edgeClip);
                }
                else if (_edgeClip.Rect != bounds)
                {
                    _edgeClip.Rect = bounds;
                }
            }

            /// <summary>뷰포트 좌표에서 문구와 개별 입력 컨트롤의 배치 범위를 수집한다.</summary>
            private static void CollectRows(DependencyObject node, ScrollContentPresenter viewport, List<Rect> rows, bool includeAllRows)
            {
                if (node is FrameworkElement element)
                {
                    if (element.Visibility != Visibility.Visible || element.ActualHeight <= 0 || element.ActualWidth <= 0)
                    {
                        return;
                    }

                    if (element is Slider || includeAllRows && (element is TextBlock || element is ButtonBase ||
                        element is TextBoxBase || element is ComboBox || element is Label))
                    {
                        if (!(element is TextBlock text) || !string.IsNullOrWhiteSpace(text.Text))
                        {
                            Rect bounds = element.TransformToAncestor(viewport).TransformBounds(new Rect(element.RenderSize));
                            if (bounds.Bottom > 0 && bounds.Top < viewport.ActualHeight &&
                                bounds.Left < viewport.ActualWidth && bounds.Right > 0)
                            {
                                rows.Add(bounds);
                            }
                        }

                        if (element is Slider || element is TextBlock)
                        {
                            return;
                        }
                    }
                }

                for (int index = 0; index < VisualTreeHelper.GetChildrenCount(node); index++)
                {
                    CollectRows(VisualTreeHelper.GetChild(node, index), viewport, rows, includeAllRows);
                }
            }

            /// <summary>경계에서 만든 클립만 제거하고 템플릿의 기본 표시 범위를 복원한다.</summary>
            private void ClearEdgeClip()
            {
                if (_edgeClip != null && ReferenceEquals(_viewport?.Clip, _edgeClip))
                {
                    _viewport?.ClearValue(UIElement.ClipProperty);
                }

                _edgeClip = null;
            }
        }
    }
}

using Microsoft.Win32;
using OpenCvSharp;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CvPoint = OpenCvSharp.Point;
using CvRect = OpenCvSharp.Rect;
using CvSize = OpenCvSharp.Size;

namespace FireCandidateValidator
{
    public partial class MainWindow : System.Windows.Window
    {
        private readonly FireCandidateAnalyzer _analyzer;

        private readonly SmokeCandidateAnalyzer _smokeAnalyzer;

        private readonly DispatcherTimer _videoTimer;

        private VideoCapture _videoCapture;

        private Mat _currentSource;

        private Mat _currentRendered;

        private bool _isVideoMode;

        private bool _loadedVideo;

        private VideoWriter _videoWriter;

        // 2026-08-14: 0=BLACK HOT, 1=WHITE HOT, 2=RAINBOW. 장비와 무관한 화면 표시 상태다.
        // 표시용 팔레트 10종은 실제 장비 팔레트와 독립적으로 순환한다.
        private const int DisplayPaletteCount = 10;

        // 2026-10-06: -1은 팔레트를 적용하지 않는 EO 원본 컬러 표시 모드이다.
        private int _displayPaletteIndex = -1;

        // 2026-08-14: 1=전체 단일 BBox, 2=화염별 분리 BBox.
        private int _fireBoxGroupingMode = 2;

        private readonly List<StableCandidateTrack> _stableCandidateTracks = new List<StableCandidateTrack>();

        // 2026-08-31: TEST FIRE/SMOKE도 Viewer와 동일한 기준으로 최초 확정 V.SCORE를 계산한다.
        private readonly Dictionary<string, List<TestVisionScoreTrack>> _testVisionScoreTracks = new Dictionary<string, List<TestVisionScoreTrack>>(StringComparer.OrdinalIgnoreCase);

        // 2026-09-03: TEST 전용 진단 출력. 기본 OFF이며 Viewer 탐지 로직에는 관여하지 않는다.
        private StreamWriter _smokeDiagnosticWriter;

        private string _smokeDiagnosticDirectory;

        private int _smokeDiagnosticFrameIndex;

        private StreamWriter _fireDiagnosticWriter;

        private string _fireDiagnosticDirectory;

        private int _fireDiagnosticFrameIndex;

        /// <summary>
        /// MainWindow 화면의 컨트롤·이벤트와 전달받은 데이터 문맥을 초기화한다.
        /// </summary>
        public MainWindow()
        {
            InitializeComponent();

            _analyzer = new FireCandidateAnalyzer();

            _smokeAnalyzer = new SmokeCandidateAnalyzer();

            _videoTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Background, VideoTimer_Tick, Dispatcher);

            _videoTimer.Stop();

            UpdateSettingText();
        }

        /// <summary>
        /// 시험 이미지 파일을 선택해 불러오고 현재 탐지 설정으로 분석한다.
        /// </summary>
        private void OpenImage_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog
            {
                Title = "EO/IR 시험 이미지 선택",
                Filter = "Image files|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff|All files|*.*"
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            try
            {
                StopVideo();

                /*
                 * OpenCV ImRead는 Windows의 한글 파일명 / 폴더 경로에서
                 * 영상을 읽지 못하는 경우가 있다.
                 *
                 * 파일 접근은 Unicode 경로를 지원하는 .NET으로 수행하고,
                 * 임시 영문 경로에서 OpenCV가 JPG / PNG를 디코딩하도록 한다.
                 */
                string extension = Path.GetExtension(dialog.FileName);

                string temporaryImagePath = Path.Combine(Path.GetTempPath(), "FireCandidateValidator_" + Guid.NewGuid().ToString("N") + extension);

                Mat image;

                try
                {
                    File.Copy(dialog.FileName, temporaryImagePath, true);

                    image = Cv2.ImRead(temporaryImagePath, ImreadModes.Color);
                }
                finally
                {
                    if (File.Exists(temporaryImagePath))
                    {
                        File.Delete(temporaryImagePath);
                    }
                }

                if (image == null || image.Empty())
                {
                    image?.Dispose();

                    StatusText.Text = "이미지를 해석할 수 없습니다. JPG / PNG 파일을 확인하십시오.";
                    StatusText.Foreground = Brushes.OrangeRed;

                    return;
                }

                ReplaceCurrentSource(image);

                _isVideoMode = false;
                _loadedVideo = false;

                _analyzer.Reset();

                ProcessCurrentFrame(true);
            }
            catch (Exception ex)
            {
                StatusText.Text = "이미지 열기 실패: " + ex.Message;

                StatusText.Foreground = Brushes.OrangeRed;
            }
        }

        /// <summary>
        /// 시험 동영상 파일을 열고 프레임 분석 재생을 시작한다.
        /// </summary>
        private void OpenVideo_Click(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog
            {
                Title = "IR 시험 동영상 선택",
                Filter = "Video files|*.mp4;*.avi;*.mkv;*.mov;*.wmv|All files|*.*"
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            StopVideo();

            _videoCapture = new VideoCapture(dialog.FileName);

            if (!_videoCapture.IsOpened())
            {
                _videoCapture.Dispose();

                _videoCapture = null;

                StatusText.Text = "동영상 파일을 열 수 없습니다.";

                return;
            }

            _isVideoMode = true;
            _loadedVideo = true;

            _analyzer.Reset();

            double fps = _videoCapture.Fps;

            double interval = fps > 1.0 ? 1000.0 / fps : 33.0;

            _videoTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(15.0, interval));

            _videoTimer.Start();
        }

        /// <summary>
        /// 탐지 동작을 확인할 합성 시험 영상을 만든다.
        /// </summary>
        private void CreateTestPattern_Click(object sender, RoutedEventArgs e)
        {
            StopVideo();

            Mat testPattern = new Mat(new CvSize(1280, 720), MatType.CV_8UC3, new Scalar(35, 25, 20));

            Cv2.Rectangle(testPattern, new CvRect(80, 80, 1120, 560), new Scalar(75, 65, 55), -1);

            Cv2.Line(testPattern, new CvPoint(100, 520), new CvPoint(1180, 520), new Scalar(120, 110, 100), 12);

            // 고온 팔레트 영상에서 화염으로 표현될 수 있는 국부 적색/주황 시험 영역
            Cv2.Ellipse(testPattern, new CvPoint(720, 390), new CvSize(75, 140), 0, 0, 360, new Scalar(0, 80, 255), -1);

            Cv2.Ellipse(testPattern, new CvPoint(670, 430), new CvSize(45, 90), 0, 0, 360, new Scalar(0, 180, 255), -1);

            Cv2.Circle(testPattern, new CvPoint(750, 300), 35, new Scalar(40, 220, 255), -1);

            ReplaceCurrentSource(testPattern);

            _isVideoMode = false;
            _loadedVideo = false;

            _analyzer.Reset();

            ProcessCurrentFrame(true);
        }

        /// <summary>
        /// 선택한 10/15/20/30 px 크기의 국부 화염 패턴을 생성하여
        /// Small Fire 최소 검출 크기를 동일 조건에서 반복 시험한다.
        /// </summary>
        private void CreateSmallFireTest_Click(object sender, RoutedEventArgs e)
        {
            ComboBoxItem selectedItem = SmallFireSizeCombo.SelectedItem as ComboBoxItem;

            int pixelSize = 10;

            if (selectedItem != null)
            {
                int.TryParse(selectedItem.Tag?.ToString(), out pixelSize);
            }

            pixelSize = Math.Max(10, Math.Min(30, pixelSize));

            StopVideo();

            Mat testPattern = new Mat(new CvSize(1280, 720), MatType.CV_8UC3, new Scalar(48, 48, 48));

            Cv2.Rectangle(testPattern, new CvRect(80, 80, 1120, 560), new Scalar(72, 72, 72), -1);

            CvPoint center = new CvPoint(640, 360);

            Cv2.Ellipse(testPattern, center, new CvSize(Math.Max(3, pixelSize / 2), Math.Max(4, pixelSize / 2)), 0, 0, 360, new Scalar(0, 90, 255), -1);

            Cv2.Circle(testPattern, new CvPoint(center.X, center.Y - pixelSize / 4), Math.Max(2, pixelSize / 4), new Scalar(30, 220, 255), -1);

            ReplaceCurrentSource(testPattern);

            _isVideoMode = false;
            _loadedVideo = false;

            _analyzer.Reset();

            ProcessCurrentFrame(true);

            StatusText.Text += " / SYNTHETIC TARGET=" + pixelSize + " px";
        }

        /// <summary>
        /// 시험 재생·저장·진단을 중지하고 입력 영상과 탐지 결과를 초기화한다.
        /// </summary>
        private void Reset_Click(object sender, RoutedEventArgs e)
        {
            StopVideo();

            StopVideoWriter();

            _analyzer.Reset();

            _smokeAnalyzer.Reset();

            _loadedVideo = false;

            ReplaceCurrentSource(null);

            ReplaceRendered(null);

            ResultImage.Source = null;

            MaskImage.Source = null;

            StatusText.Text = "초기화 완료 - 이미지 또는 IR 영상을 불러오십시오.";
            StatusText.Foreground = Brushes.LightGreen;
        }

        /// <summary>
        /// 현재 탐지 결과 영상을 선택한 이미지 파일로 저장한다.
        /// </summary>
        private void SaveResult_Click(object sender, RoutedEventArgs e)
        {
            if (_currentRendered == null || _currentRendered.Empty())
            {
                StatusText.Text = "저장할 결과 영상이 없습니다.";

                return;
            }

            SaveFileDialog dialog = new SaveFileDialog
            {
                Title = "검출 결과 저장",
                Filter = "PNG image|*.png|JPEG image|*.jpg",
                FileName = "FireCandidate_Result_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".png"
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            Cv2.ImWrite(dialog.FileName, _currentRendered);

            StatusText.Text = "결과 저장 완료: " + Path.GetFileName(dialog.FileName);
        }

        /// <summary>
        /// 시험 결과 동영상의 저장을 시작하거나 진행 중인 저장을 종료한다.
        /// </summary>
        private void SaveVideo_Click(object sender, RoutedEventArgs e)
        {
            if (!_loadedVideo || _videoCapture == null)
            {
                StatusText.Text = "영상을 먼저 불러오십시오.";

                return;
            }

            if (_videoWriter != null)
            {
                StopVideoWriter();

                StatusText.Text = "검출 영상 저장을 완료했습니다.";

                return;
            }

            SaveFileDialog dialog = new SaveFileDialog
            {
                Title = "검출 영상 저장",
                Filter = "AVI video|*.avi",
                FileName = "FireCandidate_Result_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".avi"
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            double fps = _videoCapture.Fps > 1 ? _videoCapture.Fps : 30;

            _videoWriter = new VideoWriter(dialog.FileName, FourCC.MJPG, fps, new CvSize(_videoCapture.FrameWidth, _videoCapture.FrameHeight));

            if (!_videoWriter.IsOpened())
            {
                StopVideoWriter();

                StatusText.Text = "영상 저장기를 열 수 없습니다.";

                return;
            }

            SaveVideoButton.Content = "영상 저장 종료";

            StatusText.Text = "검출 영상 저장 중";
        }

        /// <summary>
        /// 검증 설정 수치가 바뀌면 안내를 갱신하고 정지 영상은 다시 분석한다.
        /// </summary>
        private void Setting_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded)
            {
                return;
            }

            UpdateSettingText();

            if (!_isVideoMode && _currentSource != null)
            {
                _analyzer.Reset();

                ProcessCurrentFrame(true);
            }
        }

        /// <summary>
        /// 시험 동영상의 다음 프레임을 읽어 분석하고 끝에 도달하면 재생을 정리한다.
        /// </summary>
        private void VideoTimer_Tick(object sender, EventArgs e)
        {
            if (_videoCapture == null)
            {
                return;
            }

            Mat frame = new Mat();

            if (!_videoCapture.Read(frame) || frame.Empty())
            {
                frame.Dispose();

                StopVideo();

                StatusText.Text = "동영상 검증 완료";

                return;
            }

            ReplaceCurrentSource(frame);

            ProcessCurrentFrame(false);
        }

        /// <summary>
        /// 현재 시험 영상을 선택한 화재·연기 설정으로 분석하고 결과 영상·상태를 갱신한다.
        /// </summary>
        private void ProcessCurrentFrame(bool singleFrame)
        {
            if (_currentSource == null || _currentSource.Empty())
            {
                return;
            }

            int confirmationFrames = singleFrame ? 1 : Math.Max(1, (int)Math.Round(ConfirmationSlider.Value));

            bool analyzeFire = DetectionModeCombo == null || DetectionModeCombo.SelectedIndex != 2;

            bool analyzeSmoke = DetectionModeCombo != null && DetectionModeCombo.SelectedIndex != 1;

            bool isInfrared = SourceHintCombo != null && SourceHintCombo.SelectedIndex == 2;

            try
            {
                using (SmokeDiagnosticCapture smokeDiagnostic = CreateSmokeDiagnosticCapture(analyzeSmoke))
                using (FireCandidateAnalysis fireAnalysis = analyzeFire ? _analyzer.Analyze(_currentSource, ThresholdSlider.Value, AreaSlider.Value, confirmationFrames, _fireBoxGroupingMode) : FireCandidateAnalysis.Empty)
                using (SmokeCandidateAnalysis smokeAnalysis = analyzeSmoke ? _smokeAnalyzer.Analyze(_currentSource, isInfrared, SmokeAreaSlider.Value, SmokeChangeSlider.Value, confirmationFrames, false, smokeDiagnostic) : SmokeCandidateAnalysis.Empty())
                {
                    if (smokeDiagnostic != null)
                    {
                        smokeDiagnostic.CaptureStage("RAW", _currentSource);

                        WriteSmokeDiagnosticFrame(smokeDiagnostic, isInfrared);
                    }

                    try
                    {
                        WriteFireDiagnosticFrame(fireAnalysis, isInfrared, analyzeFire);
                    }
                    catch (Exception diagnosticException)
                    {
                        StopFireDiagnostic();

                        FireDiagnosticCheckBox.IsChecked = false;

                        Console.Error.WriteLine("[FIRE DIAGNOSTIC ERROR] " + diagnosticException);
                    }

                    IList<CvRect> fireCandidates = UpdateStableCandidateTracks(fireAnalysis.Candidates, fireAnalysis.IsConfirmed);

                    IList<CvRect> smokeCandidates = smokeAnalysis.IsConfirmed ? ApplySmokeGroupingMode(smokeAnalysis.Candidates) : new List<CvRect>();

                    // 2026-08-27: AUTO/EO 입력의 저채도 연기·구름을 FIRE로 중복 판정하지 않는다.
                    // IR을 명시한 경우에는 기존 고온 후보 판정을 그대로 유지한다.
                    if (!isInfrared && smokeCandidates.Count > 0 && !HasVisibleFlameColorEvidence(_currentSource))
                    {
                        fireCandidates = new List<CvRect>();
                    }

                    // 2026-08-27: 동일 위치에서 FIRE와 IR 연기 후보가 겹치면
                    // 고온 화염 판정을 우선하여 중복 SMOKE 표기와 이벤트를 억제한다.
                    if (isInfrared && fireCandidates.Count > 0 && smokeCandidates.Count > 0)
                    {
                        smokeCandidates = RemoveFireOverlappingSmokeCandidates(fireCandidates, smokeCandidates);
                    }

                    IList<double> fireVisionScores = UpdateTestVisionScores("FIRE", fireCandidates, _currentSource.Width, _currentSource.Height, isInfrared);

                    IList<double> smokeVisionScores = UpdateTestVisionScores("SMOKE", smokeCandidates, _currentSource.Width, _currentSource.Height, isInfrared);

                    using (Mat displaySource = ApplySelectedPalette(_currentSource))
                    {
                        Mat rendered = displaySource.Clone();

                        double displayScale = Math.Max(1.0, Math.Max(rendered.Width / 1280.0, rendered.Height / 720.0));

                        List<CvRect> occupiedLabelRects = new List<CvRect>();

                        DrawValidatorCandidates(rendered, fireCandidates, fireVisionScores, "FIRE", new Scalar(255, 0, 255), displayScale, occupiedLabelRects);

                        DrawValidatorCandidates(rendered, smokeCandidates, smokeVisionScores, isInfrared ? "IR SMOKE CANDIDATE" : "SMOKE", isInfrared ? new Scalar(0, 215, 255) : new Scalar(255, 255, 0), displayScale, occupiedLabelRects);

                        // 2026-09-21: 본 프로그램과 동일하게 테스트 영상 상단 중앙에
                        // FIRE/SMOKE 실시간 경고 배너를 표시한다.
                        DrawAlarmBanner(rendered, fireCandidates.Count > 0, smokeCandidates.Count > 0, isInfrared, displayScale);

                        ReplaceRendered(rendered);
                    }

                    if (_videoWriter != null && _videoWriter.IsOpened())
                    {
                        _videoWriter.Write(_currentRendered);
                    }

                    ResultImage.Source = ToBitmapSource(_currentRendered);

                    bool showSmokeMask = MaskModeCombo != null && (MaskModeCombo.SelectedIndex == 2 || (MaskModeCombo.SelectedIndex == 0 && smokeCandidates.Count > 0));

                    MaskImage.Source = ToBitmapSource(showSmokeMask ? smokeAnalysis.Mask : fireAnalysis.Mask);

                    StatusText.Text = "FIRE " + fireCandidates.Count + " / SMOKE " + smokeCandidates.Count + " / FIRE FRAME " + fireAnalysis.ContinuousFrames + " / SMOKE FRAME " + smokeAnalysis.ContinuousFrames + " / SOURCE " + (isInfrared ? "IR SUPPORT" : "EO/AUTO");

                    StatusText.Foreground = fireCandidates.Count > 0 ? Brushes.OrangeRed : smokeCandidates.Count > 0 ? Brushes.Cyan : Brushes.LightGreen;
                }
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine("[FIRE/SMOKE TEST ERROR] Frame processing failed / " + exception);

                StatusText.Text = "FIRE / SMOKE 분석 오류 : " + exception.Message;

                StatusText.Foreground = Brushes.OrangeRed;
            }
        }

        /// <summary>
        /// 2026-09-21: 검출 박스와 별도로 영상 상단 중앙에 FIRE/SMOKE 경고를 표시한다.
        /// 저장 이미지와 저장 영상에도 동일한 배너가 포함된다.
        /// </summary>
        private static void DrawAlarmBanner(Mat rendered, bool fireDetected, bool smokeDetected, bool isInfrared, double displayScale)
        {
            if (rendered == null || rendered.Empty() || (!fireDetected && !smokeDetected))
            {
                return;
            }

            string channel = isInfrared ? "IR" : "EO";

            List<string> messages = new List<string>();

            if (fireDetected)
            {
                messages.Add("FIRE DETECTED / " + channel);
            }

            if (smokeDetected)
            {
                messages.Add("SMOKE DETECTED / " + channel);
            }

            double fontScale = Math.Max(0.8, 0.9 * displayScale);

            int thickness = Math.Max(2, (int)Math.Round(2.0 * displayScale));

            int paddingX = Math.Max(12, (int)Math.Round(18.0 * displayScale));

            int paddingY = Math.Max(8, (int)Math.Round(10.0 * displayScale));

            int gap = Math.Max(4, (int)Math.Round(5.0 * displayScale));

            int y = Math.Max(0, (int)Math.Round(12.0 * displayScale));

            foreach (string message in messages)
            {
                int baseline;

                CvSize textSize = Cv2.GetTextSize(message, HersheyFonts.HersheySimplex, fontScale, thickness, out baseline);

                int width = Math.Min(rendered.Width, textSize.Width + paddingX * 2);

                int height = Math.Min(rendered.Height - y, textSize.Height + baseline + paddingY * 2);

                if (width <= 0 || height <= 0)
                {
                    return;
                }

                int x = Math.Max(0, (rendered.Width - width) / 2);

                Scalar background = message.StartsWith("FIRE", StringComparison.Ordinal) ? new Scalar(0, 0, 210) : new Scalar(0, 150, 220);

                Cv2.Rectangle(rendered, new CvRect(x, y, width, height), background, -1);

                Cv2.PutText(rendered, message, new CvPoint(x + Math.Max(4, (width - textSize.Width) / 2), y + paddingY + textSize.Height), HersheyFonts.HersheySimplex, fontScale, Scalar.White, thickness, LineTypes.AntiAlias);

                y += height + gap;
            }
        }

        /// <summary>
        /// 2026-08-27: FIRE와 동일한 구분 방식 선택을 SMOKE 후보에도 적용한다.
        /// 방식 1은 연기 후보 전체를 하나의 박스로, 방식 2는 후보별로 표시한다.
        /// </summary>
        private IList<CvRect> ApplySmokeGroupingMode(IList<CvRect> candidates)
        {
            if (_fireBoxGroupingMode != 1 || candidates == null || candidates.Count <= 1)
            {
                return candidates ?? new List<CvRect>();
            }

            int left = candidates.Min(item => item.Left);

            int top = candidates.Min(item => item.Top);

            int right = candidates.Max(item => item.Right);

            int bottom = candidates.Max(item => item.Bottom);

            return new List<CvRect>
            {
                new CvRect(left, top, right - left, bottom - top)
            };
        }

        /// <summary>
        /// 2026-08-27: IR 영상에서 FIRE 후보와 중심 또는 면적이 겹치는 연기 후보를 제거한다.
        /// 화염의 밝은 핵과 주변 변화가 IR 연기로 중복 집계되는 현상을 방지한다.
        /// </summary>
        private static IList<CvRect> RemoveFireOverlappingSmokeCandidates(IList<CvRect> fireCandidates, IList<CvRect> smokeCandidates)
        {
            List<CvRect> filteredCandidates = new List<CvRect>();

            foreach (CvRect smokeCandidate in smokeCandidates)
            {
                bool overlapsFire = fireCandidates.Any(fireCandidate =>
                {
                    CvRect intersection = fireCandidate & smokeCandidate;

                    double intersectionArea = Math.Max(0, intersection.Width) * Math.Max(0, intersection.Height);

                    double smallerArea = Math.Max(1.0, Math.Min(fireCandidate.Width * fireCandidate.Height, smokeCandidate.Width * smokeCandidate.Height));

                    CvPoint smokeCenter = new CvPoint(smokeCandidate.X + smokeCandidate.Width / 2, smokeCandidate.Y + smokeCandidate.Height / 2);

                    return intersectionArea / smallerArea >= 0.25 || fireCandidate.Contains(smokeCenter);
                });

                if (!overlapsFire)
                {
                    filteredCandidates.Add(smokeCandidate);
                }
            }

            return filteredCandidates;
        }

        /// <summary>
        /// 2026-08-27: FIRE와 SMOKE 후보를 서로 다른 색과 순번으로 표시한다.
        /// </summary>
        private static void DrawValidatorCandidates(Mat rendered, IList<CvRect> candidates, IList<double> visionScores, string label, Scalar color, double displayScale, IList<CvRect> occupiedLabelRects)
        {
            int lineThickness = Math.Max(3, (int)Math.Round(2.0 * displayScale));

            for (int index = 0; index < candidates.Count; index++)
            {
                CvRect displayRect = CreateVisibleDetectionRect(candidates[index], rendered.Width, rendered.Height, displayScale);

                Cv2.Rectangle(rendered, displayRect, color, lineThickness);

                string displayName = string.Equals(label, "FIRE", StringComparison.OrdinalIgnoreCase) ? "Fire" : string.Equals(label, "SMOKE", StringComparison.OrdinalIgnoreCase) ? "Smoke" : "IR Smoke Candidate";

                string displayLabel = "VP #" + (index + 1) + " | " + displayName + " " + (index < visionScores.Count ? visionScores[index] : 0.0).ToString("F1", CultureInfo.InvariantCulture) + "%";

                int baseline;

                // 2026-09-02 V17: Viewer AI Overlay와 같은 시각 크기로 통일한다.
                double fontScale = Math.Max(0.72, 0.72 * displayScale);

                int fontThickness = Math.Max(2, (int)Math.Round(displayScale));

                CvSize labelSize = Cv2.GetTextSize(displayLabel, HersheyFonts.HersheySimplex, fontScale, fontThickness, out baseline);

                int labelX = Math.Max(0, Math.Min(displayRect.X, rendered.Width - labelSize.Width - 6));

                int labelY = Math.Max(labelSize.Height + 6, Math.Min(displayRect.Y - 7, rendered.Height - baseline - 2));

                int labelTop = Math.Max(0, labelY - labelSize.Height - 5);

                int labelHeight = labelSize.Height + baseline + 7;

                CvRect labelRect = new CvRect(labelX, labelTop, Math.Min(labelSize.Width + 6, rendered.Width - labelX), Math.Min(labelHeight, rendered.Height - labelTop));

                while (occupiedLabelRects.Any(existing => (existing & labelRect) != CvRect.Empty) && labelRect.Y > labelHeight + 3)
                {
                    labelRect.Y -= labelHeight + 3;
                }

                occupiedLabelRects.Add(labelRect);

                labelTop = labelRect.Y;

                labelY = labelTop + labelSize.Height + 5;

                Cv2.Rectangle(rendered, labelRect, new Scalar(24, 24, 24), -1);

                Cv2.PutText(rendered, displayLabel, new CvPoint(labelX + 3, labelY), HersheyFonts.HersheySimplex, fontScale, color, fontThickness);
            }
        }

        /// <summary>
        /// 프레임 간 후보를 같은 화염으로 추적하여 BBox 위치를 완만하게 보정하고,
        /// 일시적인 미검출은 8프레임까지 유지해 깜빡임을 줄인다.
        /// </summary>
        private IList<CvRect> UpdateStableCandidateTracks(IList<CvRect> candidates, bool isConfirmed)
        {
            bool[] matched = new bool[_stableCandidateTracks.Count];

            foreach (CvRect candidate in candidates)
            {
                int bestIndex = -1;

                double bestScore = 0.0;

                for (int index = 0; index < _stableCandidateTracks.Count; index++)
                {
                    if (matched[index])
                    {
                        continue;
                    }

                    double score = CalculateMatchScore(_stableCandidateTracks[index].Rectangle, candidate);

                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestIndex = index;
                    }
                }

                if (bestIndex >= 0 && bestScore >= 0.20)
                {
                    StableCandidateTrack track = _stableCandidateTracks[bestIndex];

                    track.Rectangle = SmoothRectangle(track.Rectangle, candidate, 0.35);

                    track.MissingFrames = 0;

                    track.SeenFrames++;

                    track.IsVisible = track.IsVisible || (isConfirmed && track.SeenFrames >= 2);

                    matched[bestIndex] = true;
                }
                else
                {
                    _stableCandidateTracks.Add(new StableCandidateTrack { Rectangle = candidate, IsVisible = isConfirmed && !_isVideoMode, SeenFrames = 1 });

                    Array.Resize(ref matched, _stableCandidateTracks.Count);

                    matched[matched.Length - 1] = true;
                }
            }

            for (int index = _stableCandidateTracks.Count - 1; index >= 0; index--)
            {
                if (index >= matched.Length || !matched[index])
                {
                    _stableCandidateTracks[index].MissingFrames++;
                }

                if (_stableCandidateTracks[index].MissingFrames > 8)
                {
                    _stableCandidateTracks.RemoveAt(index);
                }
            }

            return _stableCandidateTracks.Where(track => track.IsVisible).Select(track => track.Rectangle).ToList();
        }

        /// <summary>
        /// 두 BBox의 겹침과 중심 거리로 동일 화염 여부 점수를 계산한다.
        /// </summary>
        private static double CalculateMatchScore(CvRect first, CvRect second)
        {
            int intersectionWidth = Math.Max(0, Math.Min(first.Right, second.Right) - Math.Max(first.Left, second.Left));

            int intersectionHeight = Math.Max(0, Math.Min(first.Bottom, second.Bottom) - Math.Max(first.Top, second.Top));

            double intersection = intersectionWidth * intersectionHeight;

            double union = Math.Max(1.0, first.Width * first.Height + second.Width * second.Height - intersection);

            double iou = intersection / union;

            double centerDistance = Math.Sqrt(Math.Pow(first.X + first.Width / 2.0 - second.X - second.Width / 2.0, 2) + Math.Pow(first.Y + first.Height / 2.0 - second.Y - second.Height / 2.0, 2));

            double allowedDistance = Math.Max(12.0, Math.Max(first.Width, first.Height) * 0.8);

            double proximity = Math.Max(0.0, 1.0 - centerDistance / allowedDistance);

            return Math.Max(iou, proximity * 0.8);
        }

        /// <summary>
        /// 현재 측정값 일부만 반영하여 화염 BBox의 급격한 위치·크기 변화를 억제한다.
        /// </summary>
        private static CvRect SmoothRectangle(CvRect previous, CvRect current, double currentWeight)
        {
            double previousWeight = 1.0 - currentWeight;

            return new CvRect((int)Math.Round(previous.X * previousWeight + current.X * currentWeight), (int)Math.Round(previous.Y * previousWeight + current.Y * currentWeight), Math.Max(1, (int)Math.Round(previous.Width * previousWeight + current.Width * currentWeight)), Math.Max(1, (int)Math.Round(previous.Height * previousWeight + current.Height * currentWeight)));
        }

        /// <summary>
        /// 2026-08-31: Viewer의 FIRE/SMOKE 시공간 증거식을 TEST 후보에도 적용한다.
        /// 점수는 확률이 아니라 면적·지속·상향 이동·확산·형상 변화의 합성 지표다.
        /// </summary>
        private IList<double> UpdateTestVisionScores(string detectionType, IList<CvRect> candidates, int frameWidth, int frameHeight, bool isInfrared)
        {
            if (!_testVisionScoreTracks.TryGetValue(detectionType, out List<TestVisionScoreTrack> tracks))
            {
                tracks = new List<TestVisionScoreTrack>();

                _testVisionScoreTracks[detectionType] = tracks;
            }

            DateTime nowUtc = DateTime.UtcNow;

            foreach (TestVisionScoreTrack track in tracks)
            {
                track.Matched = false;
            }

            List<double> scores = new List<double>();

            foreach (CvRect candidate in candidates)
            {
                TestVisionScoreTrack matched = null;

                double bestMatch = 0.0;

                foreach (TestVisionScoreTrack track in tracks)
                {
                    if (track.Matched)
                    {
                        continue;
                    }

                    double match = CalculateMatchScore(track.Rectangle, candidate);

                    if (match > bestMatch)
                    {
                        bestMatch = match;
                        matched = track;
                    }
                }

                if (matched == null || bestMatch < 0.25)
                {
                    matched = new TestVisionScoreTrack
                    {
                        InitialRectangle = candidate,
                        Rectangle = candidate,
                        FirstSeenUtc = nowUtc
                    };

                    tracks.Add(matched);
                }

                double elapsedSeconds = Math.Max(0.0, (nowUtc - matched.FirstSeenUtc).TotalSeconds);

                if (!matched.IsScoreFinalized)
                {
                    // 2026-09-02 V17: TEST FIRE/SMOKE 모두 Viewer와 동일한
                    // BBox Track별 1.5초 시공간 증거식을 사용한다.
                    matched.Score = CalculateTestVisionScore(matched, candidate, frameWidth, frameHeight, isInfrared, elapsedSeconds);

                    if (elapsedSeconds >= 1.5)
                    {
                        matched.IsScoreFinalized = true;

                        Console.WriteLine("[TEST V.SCORE] " + detectionType + " finalized / SCORE=" + matched.Score.ToString("F1") + " / BBOX=" + candidate.Width + "x" + candidate.Height);
                    }
                }

                matched.Rectangle = candidate;
                matched.Matched = true;

                scores.Add(matched.Score);
            }

            tracks.RemoveAll(track => !track.Matched);

            return scores;
        }

        /// <summary>
        /// 후보의 지속성·변화·크기 등 영상 근거를 합산해 탐지 점수를 계산한다.
        /// </summary>
        private static double CalculateTestVisionScore(TestVisionScoreTrack track, CvRect candidate, int frameWidth, int frameHeight, bool isInfrared, double elapsedSeconds)
        {
            double frameArea = Math.Max(1.0, frameWidth * (double)frameHeight);

            double areaRatio = candidate.Width * candidate.Height / frameArea;

            double verticality = candidate.Height / (double)Math.Max(1, candidate.Width + candidate.Height);

            double aspectBalance = Math.Min(candidate.Width, candidate.Height) / (double)Math.Max(1, Math.Max(candidate.Width, candidate.Height));

            double initialArea = Math.Max(1.0, track.InitialRectangle.Width * (double)track.InitialRectangle.Height);

            double currentArea = Math.Max(1.0, candidate.Width * (double)candidate.Height);

            double expansionRatio = currentArea / initialArea - 1.0;

            double initialCenterX = track.InitialRectangle.X + track.InitialRectangle.Width / 2.0;

            double initialCenterY = track.InitialRectangle.Y + track.InitialRectangle.Height / 2.0;

            double currentCenterX = candidate.X + candidate.Width / 2.0;

            double currentCenterY = candidate.Y + candidate.Height / 2.0;

            double deltaX = currentCenterX - initialCenterX;

            double deltaY = currentCenterY - initialCenterY;

            double frameDiagonal = Math.Max(1.0, Math.Sqrt(frameWidth * (double)frameWidth + frameHeight * (double)frameHeight));

            double motionRatio = Math.Sqrt(deltaX * deltaX + deltaY * deltaY) / frameDiagonal;

            double upwardRatio = Math.Max(0.0, initialCenterY - currentCenterY) / Math.Max(1.0, frameHeight);

            double initialAspect = track.InitialRectangle.Width / (double)Math.Max(1, track.InitialRectangle.Height);

            double currentAspect = candidate.Width / (double)Math.Max(1, candidate.Height);

            double shapeChange = Math.Abs(currentAspect - initialAspect) / Math.Max(0.25, initialAspect);

            double score = 50.0 + Math.Min(12.0, Math.Sqrt(Math.Max(0.0, areaRatio)) * 46.0) + Math.Min(4.0, verticality * 7.0) + Math.Min(3.0, aspectBalance * 3.0) + Math.Min(20.0, elapsedSeconds / 1.5 * 20.0) + Math.Min(8.0, upwardRatio * 160.0) + Math.Min(10.0, Math.Max(0.0, expansionRatio) * 12.0) + Math.Min(5.0, motionRatio * 100.0) + Math.Min(5.0, shapeChange * 8.0);

            // 2026-09-08 Viewer와 동일한 초기 지속성 감점.
            double persistenceRatio = Math.Min(1.0, elapsedSeconds / 1.5);

            score -= (1.0 - persistenceRatio) * 30.0;

            if (elapsedSeconds >= 0.5 && motionRatio < 0.006 && Math.Abs(expansionRatio) < 0.10 && shapeChange < 0.10)
            {
                score -= 15.0;
            }

            return Math.Max(15.0, Math.Min(95.0, score));
        }

        /// <summary>
        /// 2026-08-27: EO 영상에서 실제 화염 계열 색상 픽셀이 존재하는지 확인한다.
        /// 저채도 연기가 밝기 기반 FIRE 마스크에 중복 검출되는 현상을 억제한다.
        /// </summary>
        private static bool HasVisibleFlameColorEvidence(Mat source)
        {
            if (source == null || source.Empty() || source.Channels() == 1)
            {
                return false;
            }

            using (Mat bgr = new Mat())
            using (Mat hsv = new Mat())
            using (Mat flameMask = new Mat())
            {
                if (source.Channels() == 4)
                {
                    Cv2.CvtColor(source, bgr, ColorConversionCodes.BGRA2BGR);
                }
                else
                {
                    source.CopyTo(bgr);
                }

                Cv2.CvtColor(bgr, hsv, ColorConversionCodes.BGR2HSV);

                Cv2.InRange(hsv, new Scalar(0, 70, 150), new Scalar(45, 255, 255), flameMask);

                double frameArea = Math.Max(1.0, source.Width * source.Height);

                return Cv2.CountNonZero(flameMask) / frameArea >= 0.00002;
            }
        }

        /// <summary>
        /// 작은 후보의 실제 크기는 유지하면서 축소 화면에서도 확인할 수 있는
        /// 최소 표시 영역을 계산한다.
        /// </summary>
        private static CvRect CreateVisibleDetectionRect(CvRect source, int frameWidth, int frameHeight, double displayScale)
        {
            int minimumSide = Math.Max(28, (int)Math.Round(24 * displayScale));

            int targetWidth = Math.Max(source.Width, minimumSide);

            int targetHeight = Math.Max(source.Height, minimumSide);

            int centerX = source.X + source.Width / 2;

            int centerY = source.Y + source.Height / 2;

            int x = Math.Max(0, centerX - targetWidth / 2);

            int y = Math.Max(0, centerY - targetHeight / 2);

            targetWidth = Math.Min(targetWidth, frameWidth - x);

            targetHeight = Math.Min(targetHeight, frameHeight - y);

            return new CvRect(x, y, targetWidth, targetHeight);
        }

        /// <summary>
        /// 모든 화재 후보를 하나로 묶어 표시하는 방식을 선택한다.
        /// </summary>
        private void FireBoxMode1_Click(object sender, RoutedEventArgs e)
        {
            SetFireBoxGroupingMode(1);
        }

        /// <summary>
        /// 인접한 화재 후보를 구분해 묶는 표시 방식을 선택한다.
        /// </summary>
        private void FireBoxMode2_Click(object sender, RoutedEventArgs e)
        {
            SetFireBoxGroupingMode(2);
        }

        /// <summary>
        /// 화재 후보 묶음 표시 방식을 설정하고 현재 결과를 다시 표시한다.
        /// </summary>
        private void SetFireBoxGroupingMode(int mode)
        {
            _fireBoxGroupingMode = mode == 1 ? 1 : 2;

            FireBoxMode1Button.Background = new SolidColorBrush(_fireBoxGroupingMode == 1 ? Color.FromRgb(42, 111, 151) : Color.FromRgb(62, 81, 94));

            FireBoxMode2Button.Background = new SolidColorBrush(_fireBoxGroupingMode == 2 ? Color.FromRgb(42, 111, 151) : Color.FromRgb(62, 81, 94));

            ProcessCurrentFrame(_isVideoMode ? false : true);
        }

        // 2026-08-14: 콤보박스 대신 메인 Viewer와 같은 직접/상대 팔레트 버튼을 사용한다.
        private void BlackHotPalette_Click(object sender, RoutedEventArgs e)
        {
            SetDisplayPalette(0);
        }

        /// <summary>
        /// IR 팔레트를 White Hot으로 전환한다.
        /// </summary>
        private void WhiteHotPalette_Click(object sender, RoutedEventArgs e)
        {
            SetDisplayPalette(1);
        }

        /// <summary>
        /// EO 원본 영상 표시로 전환한다.
        /// </summary>
        private void EoOriginal_Click(object sender, RoutedEventArgs e)
        {
            SetDisplayPalette(-1);
        }

        /// <summary>
        /// 색상 팔레트를 순서대로 바꾸고 선택 버튼을 강조한다.
        /// </summary>
        private void RandomPalette_Click(object sender, RoutedEventArgs e)
        {
            // 2026-08-14: RANDOM은 장비와 동일하게 다음 팔레트를 1회 선택한다.
            SetDisplayPalette((_displayPaletteIndex + 1) % DisplayPaletteCount);

            HighlightRandomPaletteButton();
        }

        /// <summary>
        /// 시험 영상 팔레트를 이전 항목으로 바꾼다.
        /// </summary>
        private void PreviousPalette_Click(object sender, RoutedEventArgs e)
        {
            SetDisplayPalette((_displayPaletteIndex - 1 + DisplayPaletteCount) % DisplayPaletteCount);
        }

        /// <summary>
        /// 시험 영상 팔레트를 다음 항목으로 바꾼다.
        /// </summary>
        private void NextPalette_Click(object sender, RoutedEventArgs e)
        {
            SetDisplayPalette((_displayPaletteIndex + 1) % DisplayPaletteCount);
        }

        /// <summary>
        /// 시험 영상의 표시 팔레트를 변경하고 필요한 경우 재분석한다.
        /// </summary>
        private void SetDisplayPalette(int paletteIndex)
        {
            _displayPaletteIndex = paletteIndex;

            UpdatePaletteButtonVisuals();

            if (IsLoaded && !_isVideoMode && _currentSource != null)
            {
                _analyzer.Reset();

                ProcessCurrentFrame(true);
            }
        }

        /// <summary>
        /// 시험 영상에 선택한 원본·Black Hot·White Hot·색상 팔레트를 적용한다.
        /// </summary>
        private Mat ApplySelectedPalette(Mat source)
        {
            // 2026-10-06: EO ORIGINAL은 입력 컬러를 변경하지 않고 그대로 표시한다.
            // 검출은 이 메서드 호출 전부터 항상 _currentSource 원본으로 수행된다.
            if (_displayPaletteIndex < 0)
            {
                return source.Clone();
            }

            Mat gray = new Mat();

            if (source.Channels() == 1)
            {
                source.CopyTo(gray);
            }
            else
            {
                Cv2.CvtColor(source, gray, ColorConversionCodes.BGR2GRAY);
            }

            int index = _displayPaletteIndex;

            if (index == 0)
            {
                Mat blackHot = new Mat();

                Cv2.CvtColor(gray, blackHot, ColorConversionCodes.GRAY2BGR);

                gray.Dispose();

                return blackHot;
            }

            if (index == 1)
            {
                // 흰색 고온 표시는 검정 고온 표시를 반전한 것이다.
                Cv2.BitwiseNot(gray, gray);

                Mat whiteHot = new Mat();

                Cv2.CvtColor(gray, whiteHot, ColorConversionCodes.GRAY2BGR);

                gray.Dispose();

                return whiteHot;
            }

            ColormapTypes[] maps =
            {
                ColormapTypes.Inferno,
                ColormapTypes.Jet,
                ColormapTypes.Hot,
                ColormapTypes.Plasma,
                ColormapTypes.Magma,
                ColormapTypes.Ocean,
                ColormapTypes.Winter,
                ColormapTypes.Rainbow
            };

            Mat colored = new Mat();

            Cv2.ApplyColorMap(gray, colored, maps[Math.Min(maps.Length - 1, index - 2)]);

            gray.Dispose();

            return colored;
        }

        // 초기에는 중립 상태이며 사용자가 팔레트를 선택한 뒤에만 색상을 표시한다.
        /// <summary>
        /// 현재 팔레트 선택에 맞춰 버튼 색상과 강조 표시를 갱신한다.
        /// </summary>
        private void UpdatePaletteButtonVisuals()
        {
            SolidColorBrush neutral = new SolidColorBrush(Color.FromRgb(244, 244, 244));

            SolidColorBrush darkText = new SolidColorBrush(Color.FromRgb(32, 38, 45));

            EoOriginalButton.Background = neutral;
            EoOriginalButton.Foreground = darkText;

            BlackHotPaletteButton.Background = neutral;
            BlackHotPaletteButton.Foreground = darkText;

            WhiteHotPaletteButton.Background = neutral;
            WhiteHotPaletteButton.Foreground = darkText;

            RandomPaletteButton.Background = neutral;
            RandomPaletteButton.Foreground = darkText;

            if (_displayPaletteIndex < 0)
            {
                EoOriginalButton.Background = new SolidColorBrush(Color.FromRgb(47, 111, 88));

                EoOriginalButton.Foreground = Brushes.White;
            }
            else if (_displayPaletteIndex == 0)
            {
                BlackHotPaletteButton.Background = Brushes.Black;
                BlackHotPaletteButton.Foreground = Brushes.White;
            }
            else if (_displayPaletteIndex == 1)
            {
                WhiteHotPaletteButton.Background = Brushes.White;
            }
            else if (_displayPaletteIndex == 9)
            {
                HighlightRandomPaletteButton();
            }
        }

        /// <summary>
        /// 색상 팔레트 선택 버튼에 무지개 강조 표시를 구성한다.
        /// </summary>
        private void HighlightRandomPaletteButton()
        {
            LinearGradientBrush rainbow = new LinearGradientBrush
            {
                StartPoint = new System.Windows.Point(0, 0),
                EndPoint = new System.Windows.Point(1, 0)
            };

            rainbow.GradientStops.Add(new GradientStop(Colors.Red, 0));

            rainbow.GradientStops.Add(new GradientStop(Colors.Yellow, 0.35));

            rainbow.GradientStops.Add(new GradientStop(Colors.LimeGreen, 0.60));

            rainbow.GradientStops.Add(new GradientStop(Colors.DodgerBlue, 0.82));

            rainbow.GradientStops.Add(new GradientStop(Colors.MediumPurple, 1));

            RandomPaletteButton.Background = rainbow;
            RandomPaletteButton.Foreground = Brushes.White;
        }

        /// <summary>
        /// 탐지 임계값·면적·확정 프레임 등 설정 수치를 안내 문구에 반영한다.
        /// </summary>
        private void UpdateSettingText()
        {
            if (ThresholdText == null || AreaText == null || ConfirmationText == null || SmokeChangeText == null || SmokeAreaText == null)
            {
                return;
            }

            ThresholdText.Text = ThresholdSlider.Value.ToString("0.00");

            AreaText.Text = AreaSlider.Value.ToString("0.0000");

            ConfirmationText.Text = Math.Round(ConfirmationSlider.Value) + " frames";

            SmokeChangeText.Text = "CHANGE " + SmokeChangeSlider.Value.ToString("0.000");

            SmokeAreaText.Text = "AREA " + SmokeAreaSlider.Value.ToString("0.0000");
        }

        /// <summary>
        /// 2026-09-03: 진단 체크 시에만 프레임별 후보 판정 자료를 수집한다.
        /// CSV는 모든 후보를 기록하고, PNG는 I/O 부하를 줄이기 위해 15프레임마다 저장한다.
        /// </summary>
        private SmokeDiagnosticCapture CreateSmokeDiagnosticCapture(bool analyzeSmoke)
        {
            if (!analyzeSmoke || SmokeDiagnosticCheckBox == null || SmokeDiagnosticCheckBox.IsChecked != true)
            {
                return null;
            }

            EnsureSmokeDiagnosticSession();

            _smokeDiagnosticFrameIndex++;

            return new SmokeDiagnosticCapture();
        }

        /// <summary>
        /// 연기 진단 기록을 저장할 세션과 출력 경로를 준비한다.
        /// </summary>
        private void EnsureSmokeDiagnosticSession()
        {
            if (_smokeDiagnosticWriter != null)
            {
                return;
            }

            string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "SmokeDiagnostics");

            _smokeDiagnosticDirectory = Path.Combine(root, DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture));

            Directory.CreateDirectory(_smokeDiagnosticDirectory);

            string csvPath = Path.Combine(_smokeDiagnosticDirectory, "smoke_candidates.csv");

            _smokeDiagnosticWriter = new StreamWriter(csvPath, false, new System.Text.UTF8Encoding(true));

            _smokeDiagnosticWriter.WriteLine("FRAME,INPUT,STAGE,CANDIDATE,X,Y,WIDTH,HEIGHT,AREA,FILL,ASPECT,EDGE_DENSITY," + "SEEN,MISSING,DYNAMIC,UPWARD,EXPANSION,DEFORMATION,STATIONARY,RESULT,REJECT_REASON");

            if (SmokeDiagnosticPathText != null)
            {
                SmokeDiagnosticPathText.Text = _smokeDiagnosticDirectory;
            }

            Console.WriteLine("[SMOKE DIAGNOSTIC] START / " + _smokeDiagnosticDirectory);
        }

        /// <summary>
        /// 현재 프레임의 연기 분석 결과와 진단 이미지를 기록한다.
        /// </summary>
        private void WriteSmokeDiagnosticFrame(SmokeDiagnosticCapture diagnostic, bool isInfrared)
        {
            if (_smokeDiagnosticWriter == null || diagnostic == null)
            {
                return;
            }

            int candidateIndex = 0;

            foreach (SmokeDiagnosticRecord record in diagnostic.Records)
            {
                candidateIndex++;

                CvRect rectangle = record.Rectangle;

                _smokeDiagnosticWriter.WriteLine(string.Join(",", new[] { _smokeDiagnosticFrameIndex.ToString(CultureInfo.InvariantCulture), isInfrared ? "IR" : "EO", record.Stage, candidateIndex.ToString(CultureInfo.InvariantCulture), rectangle.X.ToString(CultureInfo.InvariantCulture), rectangle.Y.ToString(CultureInfo.InvariantCulture), rectangle.Width.ToString(CultureInfo.InvariantCulture), rectangle.Height.ToString(CultureInfo.InvariantCulture), record.Area.ToString("0.###", CultureInfo.InvariantCulture), record.FillRatio.ToString("0.####", CultureInfo.InvariantCulture), record.AspectRatio.ToString("0.####", CultureInfo.InvariantCulture), record.EdgeDensity.ToString("0.####", CultureInfo.InvariantCulture), record.SeenFrames.ToString(CultureInfo.InvariantCulture), record.MissingFrames.ToString(CultureInfo.InvariantCulture), record.DynamicSamples.ToString(CultureInfo.InvariantCulture), record.UpwardSamples.ToString(CultureInfo.InvariantCulture), record.ExpansionSamples.ToString(CultureInfo.InvariantCulture), record.DeformationSamples.ToString(CultureInfo.InvariantCulture), record.StationaryFrames.ToString(CultureInfo.InvariantCulture), record.Result, record.Reason }));
            }

            if (_smokeDiagnosticFrameIndex == 1 || _smokeDiagnosticFrameIndex % 15 == 0)
            {
                string frameDirectory = Path.Combine(_smokeDiagnosticDirectory, "frame_" + _smokeDiagnosticFrameIndex.ToString("D6", CultureInfo.InvariantCulture));

                Directory.CreateDirectory(frameDirectory);

                foreach (KeyValuePair<string, Mat> stage in diagnostic.StageMasks)
                {
                    Cv2.ImWrite(Path.Combine(frameDirectory, stage.Key + ".png"), stage.Value);
                }
            }

            if (_smokeDiagnosticFrameIndex % 30 == 0)
            {
                _smokeDiagnosticWriter.Flush();
            }
        }

        /// <summary>
        /// 선택 상태에 따라 연기 진단 기록을 시작하거나 종료한다.
        /// </summary>
        private void SmokeDiagnosticCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (!IsInitialized)
            {
                return;
            }

            if (SmokeDiagnosticCheckBox.IsChecked == true)
            {
                try
                {
                    EnsureSmokeDiagnosticSession();

                    StatusText.Text = "SMOKE DIAGNOSTIC ON : " + _smokeDiagnosticDirectory;

                    StatusText.Foreground = Brushes.Gold;
                }
                catch (Exception exception)
                {
                    SmokeDiagnosticCheckBox.IsChecked = false;

                    StatusText.Text = "SMOKE 진단 시작 오류 : " + exception.Message;

                    StatusText.Foreground = Brushes.OrangeRed;

                    Console.Error.WriteLine("[SMOKE DIAGNOSTIC ERROR] " + exception);
                }
            }
            else
            {
                StopSmokeDiagnostic();

                StatusText.Text = "SMOKE DIAGNOSTIC OFF";
                StatusText.Foreground = Brushes.LightGreen;
            }
        }

        /// <summary>
        /// 연기 진단 기록을 끝내고 관련 출력 자원을 정리한다.
        /// </summary>
        private void StopSmokeDiagnostic()
        {
            if (_smokeDiagnosticWriter != null)
            {
                _smokeDiagnosticWriter.Flush();

                _smokeDiagnosticWriter.Dispose();

                if (_smokeDiagnosticDirectory != null)
                {
                    OpenCvWpfTracking.Services.Configuration.CsvExcelCompanion.Schedule(Path.Combine(_smokeDiagnosticDirectory, "smoke_candidates.csv"));
                }

                _smokeDiagnosticWriter = null;
            }

            if (SmokeDiagnosticPathText != null)
            {
                SmokeDiagnosticPathText.Text = _smokeDiagnosticDirectory ?? "OFF";
            }

            _smokeDiagnosticFrameIndex = 0;
        }

        /// <summary>
        /// 화재 진단 기록을 저장할 세션과 출력 경로를 준비한다.
        /// </summary>
        private void EnsureFireDiagnosticSession()
        {
            if (_fireDiagnosticWriter != null)
            {
                return;
            }

            string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "FireDiagnostics");

            _fireDiagnosticDirectory = Path.Combine(root, DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture));

            Directory.CreateDirectory(_fireDiagnosticDirectory);

            _fireDiagnosticWriter = new StreamWriter(Path.Combine(_fireDiagnosticDirectory, "fire_candidates.csv"), false, new System.Text.UTF8Encoding(true));

            _fireDiagnosticWriter.WriteLine("FRAME,INPUT,CANDIDATE,X,Y,WIDTH,HEIGHT,AREA_RATIO,CONFIRMED,CONTINUOUS_FRAMES");

            FireDiagnosticPathText.Text = _fireDiagnosticDirectory;

            Console.WriteLine("[FIRE DIAGNOSTIC] START / " + _fireDiagnosticDirectory);
        }

        /// <summary>
        /// 현재 프레임의 화재 후보 분석 결과와 진단 이미지를 기록한다.
        /// </summary>
        private void WriteFireDiagnosticFrame(FireCandidateAnalysis analysis, bool isInfrared, bool analyzeFire)
        {
            if (!analyzeFire || analysis == null || FireDiagnosticCheckBox == null || FireDiagnosticCheckBox.IsChecked != true)
            {
                return;
            }

            EnsureFireDiagnosticSession();

            _fireDiagnosticFrameIndex++;

            double frameArea = Math.Max(1.0, _currentSource.Width * (double)_currentSource.Height);

            if (analysis.Candidates.Count == 0)
            {
                _fireDiagnosticWriter.WriteLine(string.Join(",", new[] { _fireDiagnosticFrameIndex.ToString(CultureInfo.InvariantCulture), isInfrared ? "IR" : "EO", "0", "0", "0", "0", "0", "0", analysis.IsConfirmed ? "TRUE" : "FALSE", analysis.ContinuousFrames.ToString(CultureInfo.InvariantCulture) }));
            }
            else
            {
                for (int index = 0; index < analysis.Candidates.Count; index++)
                {
                    CvRect rectangle = analysis.Candidates[index];

                    double areaRatio = rectangle.Width * (double)rectangle.Height / frameArea;

                    _fireDiagnosticWriter.WriteLine(string.Join(",", new[] { _fireDiagnosticFrameIndex.ToString(CultureInfo.InvariantCulture), isInfrared ? "IR" : "EO", (index + 1).ToString(CultureInfo.InvariantCulture), rectangle.X.ToString(CultureInfo.InvariantCulture), rectangle.Y.ToString(CultureInfo.InvariantCulture), rectangle.Width.ToString(CultureInfo.InvariantCulture), rectangle.Height.ToString(CultureInfo.InvariantCulture), areaRatio.ToString("0.######", CultureInfo.InvariantCulture), analysis.IsConfirmed ? "TRUE" : "FALSE", analysis.ContinuousFrames.ToString(CultureInfo.InvariantCulture) }));
                }
            }

            if (_fireDiagnosticFrameIndex == 1 || _fireDiagnosticFrameIndex % 15 == 0)
            {
                string frameDirectory = Path.Combine(_fireDiagnosticDirectory, "frame_" + _fireDiagnosticFrameIndex.ToString("D6", CultureInfo.InvariantCulture));

                Directory.CreateDirectory(frameDirectory);

                Cv2.ImWrite(Path.Combine(frameDirectory, "RAW.png"), _currentSource);

                Cv2.ImWrite(Path.Combine(frameDirectory, "CANDIDATE_MASK.png"), analysis.Mask);

                using (Mat finalMask = new Mat(_currentSource.Size(), MatType.CV_8UC1, Scalar.Black))
                {
                    foreach (CvRect rectangle in analysis.Candidates)
                    {
                        Cv2.Rectangle(finalMask, rectangle, Scalar.White, -1);
                    }

                    Cv2.ImWrite(Path.Combine(frameDirectory, "FINAL.png"), finalMask);
                }
            }

            if (_fireDiagnosticFrameIndex % 30 == 0)
            {
                _fireDiagnosticWriter.Flush();
            }
        }

        /// <summary>
        /// 선택 상태에 따라 화재 진단 기록을 시작하거나 종료한다.
        /// </summary>
        private void FireDiagnosticCheckBox_Changed(object sender, RoutedEventArgs e)
        {
            if (!IsInitialized)
            {
                return;
            }

            try
            {
                if (FireDiagnosticCheckBox.IsChecked == true)
                {
                    EnsureFireDiagnosticSession();

                    StatusText.Text = "FIRE DIAGNOSTIC ON : " + _fireDiagnosticDirectory;

                    StatusText.Foreground = Brushes.Gold;
                }
                else
                {
                    StopFireDiagnostic();

                    StatusText.Text = "FIRE DIAGNOSTIC OFF";
                    StatusText.Foreground = Brushes.LightGreen;
                }
            }
            catch (Exception exception)
            {
                FireDiagnosticCheckBox.IsChecked = false;

                StatusText.Text = "FIRE 진단 시작 오류 : " + exception.Message;

                StatusText.Foreground = Brushes.OrangeRed;

                Console.Error.WriteLine("[FIRE DIAGNOSTIC ERROR] " + exception);
            }
        }

        /// <summary>
        /// 화재 진단 기록을 끝내고 관련 출력 자원을 정리한다.
        /// </summary>
        private void StopFireDiagnostic()
        {
            if (_fireDiagnosticWriter != null)
            {
                _fireDiagnosticWriter.Flush();

                _fireDiagnosticWriter.Dispose();

                if (_fireDiagnosticDirectory != null)
                {
                    OpenCvWpfTracking.Services.Configuration.CsvExcelCompanion.Schedule(Path.Combine(_fireDiagnosticDirectory, "fire_candidates.csv"));
                }

                _fireDiagnosticWriter = null;
            }

            if (FireDiagnosticPathText != null)
            {
                FireDiagnosticPathText.Text = _fireDiagnosticDirectory ?? "OFF";
            }

            _fireDiagnosticFrameIndex = 0;
        }

        /// <summary>
        /// 2026-08-27: FIRE/SMOKE 시험 모드와 입력 채널 힌트 변경을 즉시 반영한다.
        /// </summary>
        private void Setting_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsInitialized)
            {
                return;
            }

            _analyzer.Reset();

            _smokeAnalyzer.Reset();

            if (!_isVideoMode && _currentSource != null)
            {
                ProcessCurrentFrame(true);
            }
        }

        /// <summary>
        /// 이전 입력 Mat을 해제한 뒤 새 시험 프레임을 보관한다.
        /// </summary>
        private void ReplaceCurrentSource(Mat source)
        {
            if (_currentSource != null)
            {
                _currentSource.Dispose();
            }

            _currentSource = source;
        }

        /// <summary>
        /// 이전 표시 Mat을 해제한 뒤 새 결과 영상을 보관한다.
        /// </summary>
        private void ReplaceRendered(Mat rendered)
        {
            if (_currentRendered != null)
            {
                _currentRendered.Dispose();
            }

            _currentRendered = rendered;
        }

        /// <summary>
        /// 시험 동영상 재생과 추적을 중지하고 캡처 자원을 정리한다.
        /// </summary>
        private void StopVideo()
        {
            _videoTimer.Stop();

            _isVideoMode = false;

            _stableCandidateTracks.Clear();

            _testVisionScoreTracks.Clear();

            if (_videoCapture != null)
            {
                _videoCapture.Release();

                _videoCapture.Dispose();

                _videoCapture = null;
            }
        }

        private sealed class StableCandidateTrack
        {
            public CvRect Rectangle { get; set; }

            public int MissingFrames { get; set; }

            public int SeenFrames { get; set; }

            public bool IsVisible { get; set; }
        }

        private sealed class TestVisionScoreTrack
        {
            public CvRect InitialRectangle { get; set; }

            public CvRect Rectangle { get; set; }

            public DateTime FirstSeenUtc { get; set; }

            public double Score { get; set; }

            public bool IsScoreFinalized { get; set; }

            public bool Matched { get; set; }
        }

        /// <summary>
        /// 시험 결과 영상 저장기를 닫고 저장 버튼을 대기 상태로 되돌린다.
        /// </summary>
        private void StopVideoWriter()
        {
            if (_videoWriter != null)
            {
                _videoWriter.Release();

                _videoWriter.Dispose();

                _videoWriter = null;
            }

            if (SaveVideoButton != null)
            {
                SaveVideoButton.Content = "영상 저장 시작";
            }
        }

        /// <summary>
        /// OpenCV 영상을 WPF에서 안전하게 표시할 비트맵으로 복사·변환한다.
        /// </summary>
        private static BitmapSource ToBitmapSource(Mat source)
        {
            if (source == null || source.Empty())
            {
                return null;
            }

            using (Mat bgra = new Mat())
            {
                if (source.Channels() == 1)
                {
                    Cv2.CvtColor(source, bgra, ColorConversionCodes.GRAY2BGRA);
                }
                else if (source.Channels() == 3)
                {
                    Cv2.CvtColor(source, bgra, ColorConversionCodes.BGR2BGRA);
                }
                else
                {
                    source.CopyTo(bgra);
                }

                int stride = bgra.Width * bgra.ElemSize();

                int bufferSize = stride * bgra.Height;

                byte[] pixels = new byte[bufferSize];

                Marshal.Copy(bgra.Data, pixels, 0, bufferSize);

                BitmapSource bitmap = BitmapSource.Create(bgra.Width, bgra.Height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);

                bitmap.Freeze();

                return bitmap;
            }
        }

        /// <summary>
        /// 시험 창 종료 전에 영상 재생·저장·진단과 Mat 자원을 정리한다.
        /// </summary>
        private void Window_Closing(object sender, CancelEventArgs e)
        {
            StopVideo();

            StopVideoWriter();

            StopSmokeDiagnostic();

            StopFireDiagnostic();

            if (_currentSource != null)
            {
                _currentSource.Dispose();
            }

            if (_currentRendered != null)
            {
                _currentRendered.Dispose();
            }
        }
    }
}

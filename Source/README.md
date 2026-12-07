# FrameBench

원본 V35_3의 EO/IR 관제 배치와 버튼을 유지하는 Windows 개인 데모입니다. EO·IR은 RTSP 주소를 직접 입력할 수 있으며, 시작 화면에는 모의 사진이 표시됩니다. 이 버전의 장비 연결은 모의 제어를 시작합니다.

## 실행

- Windows x64에서 ZIP의 `Run/FrameBench.exe`를 실행합니다. .NET 8 Desktop Runtime과 FireCandidateValidator용 .NET Framework 4.7.2 이상이 필요합니다.
- 소스를 빌드할 때는 Visual Studio MSBuild로 `FireCandidateValidator/FireCandidateValidator.csproj`를 `/p:Configuration=Release /p:Platform=x64`로 먼저 빌드합니다. 이어서 `dotnet build FrameBench/FrameBench.csproj -c Release`를 실행하면 검사기가 관제 화면의 출력 폴더에 복사됩니다.

## 구조

| 위치 | 역할 |
| --- | --- |
| `Common` | WPF 명령과 바인딩 알림 |
| `Models/Main` | 카메라 자세, 프리셋, 구역 및 저장 상태 |
| `ViewModels/Main` | 화면 상태와 명령, 설정 보호 및 복원 |
| `ViewModels/Main/Features` | 연결 상태, 이동·정지, 프리셋, 구역 편집 |
| `ViewModels/Main/FeatureAdapters` | 기존 V35_3 화면이 사용하는 바인딩 이름의 기본값 |
| `Services/Contracts` · `Services/Control` | 카메라 제어 계약과 모의 구현 |
| `Services/Configuration` | 작업 공간 저장과 암호화 백업 |
| `Views/Main` · `Views/Video` | XAML, 장면 렌더링, 대화상자 및 WPF 입력 전달 |
| `Images/Demo/OfflineSite.png` | EO·IR·파노라마·항공 지도 표시용 합성 이미지 |

`App.xaml.cs`에서 `MainViewModel`에 카메라와 저장소를 주입합니다. 사용 허가된 카메라 규격으로 직접 제어를 추가할 때는 `ICameraControl`의 별도 구현과 영상 수신기를 연결하면 됩니다.

## 데모 조작

1. **통신 제어 → RTSP → 장비 연결**에서 모의 EO·IR 제어를 켭니다. EO·IR 주소 입력칸은 빈 상태에서 시작합니다.
2. **운용 제어**에서 이동·정지, 렌즈, 프리셋과 모의 동기화를 확인합니다. **360° 파노라마 촬영**은 5개 범위 중 하나를 골라 모의 프레임을 합치고 우측 상단에 진행 상태를 표시합니다. **파노라마 불러오기**에서는 완성 사진 한 장을 열거나 겹치는 사진 2~12장을 골라 OpenCV로 정합할 수 있습니다.
3. **통신 제어 → AI / VP SETTING → FIRE / SMOKE 구역 설정**에서 연결 상태와 관계없이 구역을 그리고 장면을 저장합니다. 메인 영상의 구역 표시 옵션은 실행 시 해제 상태입니다.
4. **설정 보호 · 백업**에서 작업 공간을 백업하거나 복원합니다. 로컬 상태는 `%LOCALAPPDATA%\FrameBench\workspace.json`에 저장합니다.

연결 전 기본 사진은 대기용입니다. 영상 왼쪽 위의 단축키 안내와 왼쪽 아래의 십자선 설정은 바로 열 수 있습니다. 장비 연결로 모의 카메라를 켜면 클릭 이동과 방향키, W/S/A/D 렌즈 조작이 활성화됩니다. R/T로 EO·IR 주 화면을 바꾸고 Z/C로 속도를 낮추거나 높입니다. 영상 영역을 끌면 분리 창에서 같은 모의 영상을 볼 수 있습니다. 4점 보정은 모의 카메라에서 팬·틸트를 고정하고 낮은 줌과 높은 줌에서 같은 기준물 A·B를 차례로 클릭하면 계산합니다. 확인한 중심을 EO·IR별로 저장할 수 있습니다.

## 기본 이미지

ImageGen으로 만든 가상의 산림 관측 시설입니다. 생성 요청은 동일 장소의 가시광 카메라, 단색 IR 모의 카메라, 숲 능선 파노라마, 수직 항공 지도이며 로고·주소·문자 표기를 제외했습니다.
## AI 설정과 TEST PROGRAM

AI 서버 주소, 포트와 영상 입력은 비어 있는 상태에서 직접 적을 수 있습니다. 현재 CONNECT는 주소 형식만 확인합니다. TEST PROGRAM은 함께 제공되는 FireCandidateValidator를 엽니다. 이미지·영상 파일과 IR 패턴으로 FIRE/SMOKE 후보를 각각 확인할 수 있습니다.
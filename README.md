# OpenCvWpfTracking REI Demo

개인 보관용 EO/IR 관제 데모입니다. 사용 권한을 보유한 REI 화면 배치를 유지하며, 회사 로고·장비별 기본 주소·회사 전용 WebAgent 통신을 제외한 별도 프로젝트입니다.

## 폴더

- `Run/`: 실행본. Windows x64에서 `FrameBench.exe` 실행.
- `Source/FrameBench/`: .NET 8 WPF·MVVM 데모 소스.
- `Source/FireCandidateValidator/`: 독립 이미지·영상 FIRE/SMOKE 후보 검사 도구.
- 자세한 조작과 구현 범위: [Source/README.md](Source/README.md).

## 실행 및 빌드

.NET 8 Desktop Runtime과 .NET Framework 4.7.2 이상이 필요합니다. Visual Studio의 .NET 데스크톱 개발 도구에서 검사기를 먼저 빌드한 뒤 WPF 앱을 빌드합니다.

```powershell
MSBuild.exe Source/FireCandidateValidator/FireCandidateValidator.csproj /p:Configuration=Release /p:Platform=x64
dotnet build Source/FrameBench/FrameBench.csproj -c Release
```

기본 EO·IR·지도·파노라마 사진은 가상 시설의 합성 이미지입니다. 현재 장비 연결과 카메라 제어는 모의 동작이며, 실제 RTSP 수신·장비 프로토콜·실시간 AI 서버 연동은 별도 구현이 필요합니다. 로컬 이미지·영상 후보 검사와 겹치는 사진의 OpenCV 정합은 포함합니다.

`Run` 실행 파일과 빌드에 필요한 네이티브 라이브러리는 보관 대상에 포함합니다. `bin`·`obj`·개인 IDE 설정·실행 중 생성한 사용자 상태와 백업은 Git에서 제외합니다.

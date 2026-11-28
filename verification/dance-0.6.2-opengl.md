# Dance Studio 0.6.2 얼굴 불러오기와 OpenGL 검증

## 구현

- 오른쪽 프로젝트 패널의 **얼굴 불러오기**에서 RaceMenu `.jslot`을 선택한다. 활성 Data 경로를 감지하고 HeadPart, 기본 얼굴형, Sculpt, NIF·TRI·DDS, Loose/BSA와 Export Head 후보를 Facial Studio와 같은 `FaceAssets.AutomaticFaceImport`로 해석한다. 자동 대응이 확인되면 Export Head를 적용하고, 선택이 필요한 경우 기존 후보 대화상자를 표시한다. 후보가 거부되면 준비된 프리셋 얼굴을 사용한다. 짝이 확인된 Export Head에서 대응이 분명한 누락 HeadPart를 복원한다.
- **사용자 TRI 추가**는 기존 다중 선택, 대상 추천, 지정 및 수동 레이어 우선순위를 사용한다. **얼굴 고급 기능**에서 얼굴 NIF와 HeadPart 직접 연결, DDS, TRI 관리, 얼굴 설정 저장·재열기와 진단을 이용한다. **얼굴 확대 보기**는 왼쪽 무대에 적용한다. 얼굴 리소스는 곡 프로젝트 및 게임 출력에 포함하지 않는다.
- 두 미리보기는 한 `DanceRenderScene`에서 기존 HKX 월드 포즈, 표정 평가와 CPU 본 스키닝 결과를 받는다. 각각 자체 WGL 컨텍스트와 GPU 리소스를 갖는다. 공통 Win32 호스트, OpenGL 3.3 바인딩, 정점 버퍼, FaceGen/DDS 재질과 GLSL을 Facial Studio와 동일한 소스에서 빌드한다.
- 무대에는 색으로 구분한 본, 격자, 축, 스켈레톤 전용 관절·머리·방향 가이드 및 회전·휠 확대를 제공한다. 오른쪽 카메라는 기존 카메라 애니메이션과 `PoseEdits.CameraView()`를 사용한다. FOV는 WPF에서 쓰던 수평 각도를 보존하고 선택한 화면비로 표시한다.
- 외부 스켈레톤에서 얼굴에 영향력을 가진 모든 본을 이름과 가중치로 확인한다. 이전 WPF에서도 재현된 `amb` 목 늘어짐은 SkinData의 모델→본 회전을 기존 로컬 노드 변환과 같은 방향으로 읽은 데서 생겼다. 스키닝 바인드에는 Export Head에서 사용하는 회전 행 순서를 적용했다. 원래 가중치와 HKX 포즈 계산은 보존했다.

## 변경 파일

| 범위 | 파일 |
| --- | --- |
| Dance Studio UI·가져오기 | `editor/MainWindow.cs`, `editor/MainWindow.FaceImport.cs`, `editor/Resources/Locales/{ko,en}.json`, `editor/lang/translation-template.json.example` |
| 무대·카메라·스키닝 | `editor/PreviewView.cs`, `editor/DanceRenderScene.cs`, `editor/SkeletonVisual.cs` |
| 공유 OpenGL | `facial_studio/App/OpenGl/{WorldFrame,Gl,FaceSurface,FaceRenderer}.cs`, `Face.frag.glsl` |
| 공유 얼굴 리소스·대화상자 | `face_assets/{FaceAssetPanel,FaceScene}.cs`, `facial_studio/App/{NifPickerDialog,FacePreview,FacePreviewImport}.cs` |
| 스모크·FOV 검사 | `editor/{Program,MainWindow.PreviewSmoke,FovTests}.cs` |
| 빌드·버전·고지 | `editor/DanceStudio.csproj`, `editor/Brand.cs`, `versions.json`, `versions.props`, `THIRD_PARTY.md`, `facial_studio/Notices/HOTMAP-NOTICE.md` |

## 실제 검사

| 검사 | 결과 |
| --- | --- |
| Windows x64 Release | Dance Studio 0.6.2와 Facial Studio 0.6.22 빌드 및 게시 성공 |
| 무대·카메라 OpenGL | RTX 2060에서 두 OpenGL 3.3 프레임 캡처. `Intergalactia` 25초를 기존 WPF와 비교해 무대 포즈와 애니메이션 카메라 구도를 확인 |
| 편집기 얼굴 | 노드 `amb` 5부위, `erin_new` 21부위. 실제 DDS, TRI, 수동 TRI 연결, 가져오기 취소 후 기존 얼굴 유지, 같은 시각 입 모프 프레임 변화와 왼쪽 얼굴 확대 확인 |
| 재생·GPU 갱신 | 실제 음원 시계로 재생과 프레임 이동 확인. 24개 스크럽 지점 동안 GPU 얼굴·가이드 토폴로지 재할당 0회. 무대 회전과 휠 입력, 오른쪽 애니메이션 시점의 독립성, 크기 변경 및 최소화 후 두 화면 복원 확인 |
| 얼굴 스키닝 | 합성 2본 가중치 검사 통과. 내장과 같은 HKX 스켈레톤을 외부 스켈레톤으로 불러온 실제 `amb` 재생에서 목 바인드 수정과 Export Head 눈 복원 확인 |
| FOV·프로젝트·언어 | FOV 55개, 콘텐츠·타임라인·저장/내보내기 88개, UI 레이아웃 170개, 언어 전환 1,704개 검사 통과 |
| 게임 패키지 회귀 | 동일한 두 초 구간의 이전·새 버전 출력에서 남녀 HKX, WAV, 카메라 JSON 해시가 일치. `song.json`과 OAR 설정도 발행마다 새로 생성하는 ID·시각·토큰을 제외하고 동일 |
| Facial Studio 회귀 | 실제 노드·에린 GPU 미리보기, RaceMenu 및 수동 TRI, MFG/MFEE 변형, 클립 재생·저장, 사용자 카메라 조작과 누락 HeadPart 복원 검사. CPU 검사 58개 |

## 남은 검증 및 배포 범위

- Windows 직접 실행과 실제 모드 리소스 사본을 사용했다. MO2 런처가 관리자 권한을 요구해 새 빌드의 USVFS 실행과 활성 프로필의 리소스 우선순위는 미검증이다. Skyrim 실게임은 실행하지 않았다.
- GPU 검사는 한 드라이버에서 수행했다. 장시간 반복 재생, 별도 DPI 모니터 사이 이동, 각종 드라이버 초기화 실패 상황은 미검증이다. 다른 사용자 지정 스켈레톤의 모든 본과 바인드 조합도 검증 범위에 포함되지 않는다. WPF와 OpenGL의 광원과 본 표면 음영에는 차이가 있다.
- 여러 GPU 검사를 병행했을 때 에린 시험의 짧은 오디오 진행 검사에서 한 차례 실패했다. 단독 실행에서는 재생·얼굴·TRI 검사를 통과했다. 첫 실패의 원인은 확정하지 않았다.
- Dance Studio의 `CETCompat=false`가 최종 EXE에 반영됐다. 이 설정은 EXE의 CET 호환성 표시와 하드웨어 기반 스택 보호 적용에 영향을 줄 수 있다. Windows 전체 설정을 바꾸지 않는다.
- 설치 ZIP은 개인 테스트용이다. Hotmap 출처와 GPL-3.0 및 사용 의존성 고지를 포함했다. `HKX2E.dll`과 `Matcher.dll`의 정확한 대응 소스 및 공개 재배포 조건은 기존부터 미확인이다. 사용자 테스트용 곡, 프리셋 및 게임 리소스는 ZIP에 포함하지 않았다.

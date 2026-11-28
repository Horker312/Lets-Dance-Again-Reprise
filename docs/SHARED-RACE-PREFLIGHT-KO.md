# 두 Studio — 프리셋 로드 전 종족 선택

기준: `Studio-Dance-Facial-Race-Picker-Source.zip` (Dance Studio 0.6.2 / Facial Studio 0.6.22). GitHub 및 제품 버전 번호는 변경하지 않음. 이전 Slot 2·텍스처 예산·HeadPart 누락 정책은 유지한다.

## 새 가져오기 흐름

- 두 앱의 파일 선택과 `.jslot` 드래그 앤 드롭은 같은 신규 가져오기 경로로 진입한다.
- 프리셋 스키마 및 해시, 리소스 환경, 플러그인·HeadPart 메타데이터를 먼저 해석한다.
- 공유 `RaceMenuImport.Load`의 `ImportContext.SelectRace` 체크포인트에서 현재 로딩 워커가 멈추고, UI Dispatcher에서 공통 `RacePickerDialog`를 모달로 표시한다. 같은 파싱 결과를 사용하므로 얼굴 전체를 먼저 구성하거나 로더를 두 번 실행하지 않는다.
- 플레이 가능한 종족만 목록에 포함한다. 유일한 자동 추론 후보가 있다면 기본 선택한다. 후보가 모호하면 자동 판별을 기본으로 표시하며 사용자가 직접 종족을 선택할 수 있다. HeadPart 호환 미확인 항목은 경고 표시한다. 목록이 비어 있다면 환경 확인 안내 및 자동 판별/취소를 제공한다.
- 확인한 plugin-local FormID(또는 명시적 자동 판별)로 종족 상속, 엔진 기본 매핑, 커스텀 슬라이더, NIF/TRI, Sculpt, 텍스처 및 Tint를 평가한 후 기존 원자적 얼굴 교체 경로로 진입한다. 명시적 Export NIF 재연결/비대화형 스모크 경로는 기존 동작을 유지한다.
- 확인창이 열려 있는 동안 원본 프리셋 해시나 추적된 리소스 환경이 변경되면 가져오기를 거부한다. 취소/닫기/이전 세대 무효화 시 기존 얼굴과 프로젝트는 유지된다.

## 재검색 및 기존 설정

- 신규 `.jslot`은 같은 파일을 다시 선택하더라도 확인창을 표시한다.
- Facial Studio의 다시 검색/생성 부품 로그 확인은 동일한 프리셋 해시로 확정된 종족 선택을 재사용한다. 다른 해시 또는 이전에 확정된 선택이 없으면 다시 확인한다.
- Dance Studio의 생성 부품 로그 확인과 양쪽의 종족 변경/재연결 경로는 이미 확정한 설정을 사용한다. 공통 `.facepreview.json` 복원은 UI 체크포인트를 사용하지 않는다.
- 기존 종족 선택 버튼으로 나중에도 종족 변경이 가능하며, 이전 수동 재연결 정책을 그대로 유지한다.
- 활성 플러그인 순서를 확인할 수 없는 환경은 기존 로더 정책에 따라 참조 플러그인과 마스터만 탐색하므로 목록이 제한될 수 있다.

## 빌드

공유 `face_assets` 및 두 UI가 모두 수정되었으므로 두 앱을 재빌드한다. SKSE 런타임·ESP/ESL·Papyrus 재빌드는 불필요하다.

```powershell
dotnet build facial_studio/App/FacialStudio.csproj -c Release
dotnet build editor/DanceStudio.csproj -c Release
```

## 검증

`verification/face-import/PresetRacePolicyChecks.cs`에 실제 로더 체크포인트 회귀 검사를 추가했다. 명시적 종족 선택, 자동 판별, 특수 종족 제외, 커스텀 종족 포함, 선택 취소, 무효 ID 거부, 저장된 선택의 프롬프트 생략, 프리셋 해시 변경 거부 및 평가 단계 순서를 검사한다.

```powershell
dotnet run --project verification/face-import/FaceImportChecks.csproj -c Release -- --shared-preview-regression <임시폴더>
```

Windows/MO2 수동 검증: 두 앱에서 실제 `.jslot` 파일 선택 및 드래그 앤 드롭 → 종족 선택 전 기존 얼굴이 유지되는지 확인 → 취소/창 닫기 → 다시 불러와 BretonRace 선택 → 얼굴 및 무대/카메라 갱신 → `.facepreview.json` 저장·복원 → 기존 종족 변경 버튼 및 누락 플러그인 스트레스 테스트. 기존 CLI 스모크는 모달 창 없이 실행되도록 명시적으로 opt-out 한다.

이번 환경에는 .NET SDK 및 WPF/MO2 실환경이 없으므로 C# 컴파일·회귀 테스트 실행·Windows 렌더링은 수행하지 않았다. 소스 경로/순서/로캘과 ZIP 무결성 검사는 별도로 수행했다.

# Facial Studio 0.6.2 · RaceMenu 가져오기

## 사용 방법

1. Windows ZIP을 새 폴더에 풀고, Windows x64용 .NET 10 Desktop Runtime을 설치한 환경에서 `FacialStudio.exe`를 실행합니다. MO2의 가상 Data를 사용하려면 MO2에서 실행하고 리소스 기준 경로를 MO2로 실행하는 게임의 Data 폴더로 설정합니다.
2. **RaceMenu 프리셋 불러오기**로 `.jslot`을 열거나, **게임 얼굴 가져오기**에서 RaceMenu의 Export Head로 저장한 NIF를 엽니다. 같은 폴더에 대응하는 NIF와 `.jslot`이 있다면 Ctrl로 둘을 함께 선택할 수 있습니다. 다른 폴더에 보관한 경우 기존 `.jslot` 가져오기에서 발견된 NIF 후보를 선택할 수 있습니다.
3. 가져오기 결과에서 연결한 부위와 TRI를 확인합니다. 대응을 검증할 수 없는 TRI는 얼굴 리소스의 수동 연결에서 선택할 수 있습니다. 적용한 표정이 없는 상태에서 얼굴을 내보내면 편집의 기준 자세로 사용하기 쉽습니다.

## 수정 내용

| 문제 | 수정 전후 |
|---|---|
| 1. MO2·BSA 리소스 | 게임 얼굴 가져오기가 해석기를 초기화하지 않아 BSA를 놓칠 수 있었습니다. 이제 메시를 읽기 전에 기존 `GameResources.Configure()`를 호출합니다. 현재 프로세스의 Loose 파일을 우선 사용하고, 설정된 BSA에서 선택한 파일은 출처를 기록합니다. 리소스 초기화에 실패해도 NIF를 열 수 있습니다. |
| 2. 선택한 NIF 실패 | 후보를 준비하다 실패하면 기본 `.jslot` 결과도 반영되지 않을 수 있었습니다. 이제 별도로 준비한 후보의 형상·파일을 검증한 뒤에만 대체합니다. 후보 실패는 상세 진단에 남기며 기본 얼굴을 표시합니다. 가져오기 취소나 새 요청이 들어온 경우에는 이전 요청을 반영하지 않습니다. |
| 3. 표정 TRI 연결 | 기존 Export Head 단독 경로는 메시 위주로 읽었습니다. 이제 `.jslot`과 함께 가져오면 원래 HeadPart의 표정 TRI를 사용하고, NIF 단독인 경우 인접 위치 또는 같은 게임 메시 경로에서 찾은 후보 중 정점 순서·면·기준 형상이 맞는 부위에만 TRI를 연결합니다. 충돌하는 추가 TRI는 건너뛰고, 내보낸 표면에는 Sculpt를 다시 더하지 않습니다. |

**주요 변경 위치**

- `face_assets/GameFaceCapture.cs`의 `Load()`, `ConnectExpressionTris()`
- `facial_studio/App/FacePreviewImport.cs`의 `ImportRaceMenuAsync()`, `ImportGameFaceAsync()`, `ChooseGameFaceAsync()`
- `face_assets/AutomaticFaceImport.cs`의 `Prepare()`, `FaceAssociations.Remember()`과 `ExportedFace.cs`의 `Apply()`
- `face_assets/FaceScene.cs`의 `AttachTriPreservingExisting()`, `RaceMenuImport.cs`의 HeadPart 표정 TRI 연결, `FaceAssetPanel.cs`의 `LoadProfile()`
- `facial_studio/App/Locales/en.json`의 안내 문구, `FacialStudio.csproj`의 제품 버전, `verification/face-import/Program.cs`의 회귀 검사

## 검증 결과

| 구분 | 결과 |
|---|---|
| Windows Release 빌드 및 publish | PASS. 빌드 경고·오류 0건. |
| 리소스 우선순위 | PASS. 실제 에린 NIF와 시험용 SSE BSA·DDS·TRI를 사용했습니다. BSA에서 DDS 디코딩·TRI 연결, 같은 경로의 Loose 우선 선택, 출처 표시, 손상 BSA와 누락 구분, 초기화 실패 후 NIF 유지, BSA를 사용하는 얼굴 설정 재열기를 확인했습니다. |
| 선택 NIF와 이전 작업 보호 | PASS. 정상 NIF, 다른 실제 얼굴 NIF, 없는 파일, 손상 파일, 읽기 잠금, 후보 선택 단계에서의 취소, 후보 처리 중 새 요청을 WPF 가져오기 코드로 확인했습니다. 잘못된 후보는 연결로 저장되지 않았습니다. |
| 모프와 Sculpt | PASS. 실제 에린 Export Head 메시와 시험용 TRI 조합으로 NIF 단독, `.jslot`과 NIF 동시 적용, 설정 재열기에서 MFG·MFEE 50% 적용량에 맞는 정점 이동을 수치로 확인했습니다. 비호환 TRI 거부, 기존 TRI 보호, 시험용 Sculpt 델타를 두 번 적용하지 않는 동작도 확인했습니다. |
| 이전 버전 비교 | PASS. 로컬 에린 `.jslot`의 부품 18개, 주 얼굴 1개와 형상 SHA-256이 0.6.1과 일치했습니다. 프리셋·클립 저장 및 재열기와 기존 수동 NIF·TRI 검사도 통과했습니다. |
| MO2 가상 파일·Skyrim 인게임 | NOT TESTED. MO2가 주입된 프로세스와 Skyrim은 실행하지 않았습니다. WPF 가져오기 메서드를 호출한 자동 검사이며, 실제 파일 선택 대화상자의 클릭과 게임 화면은 미검증입니다. |

에린 형상 SHA-256: `2AE7ABECA6C4D2332D9BE26DF6CADD92D2BE92B172D10B17A0FA66CBBFA7500A`

NIF만 있고 원본 HeadPart·TRI를 확인할 근거가 없으면 얼굴 메시를 표시한 상태에서 수동 연결을 사용할 수 있습니다. Sculpt로 기준 좌표가 바뀐 내보내기는 대응 `.jslot`과 함께 여는 편이 적합합니다. 실제 캐릭터의 MFEE 등록 및 게임 중립 표정 여부는 Skyrim 환경에서 확인해야 합니다.

Windows ZIP은 실행 EXE와 관리 코드 DLL을 포함합니다. 소스 ZIP은 0.6.1 소스 배포본을 바탕으로 수정 파일과 회귀 검사를 반영했으며, 컴파일된 EXE/DLL과 시험용 얼굴 자산은 포함하지 않습니다.

```powershell
dotnet build verification/face-import/FaceImportChecks.csproj -c Release -m:1
dotnet run --project verification/face-import/FaceImportChecks.csproj -c Release --no-build -- <RaceMenu-NIF> <임시-폴더> <다른-정점-구조의-NIF>
```

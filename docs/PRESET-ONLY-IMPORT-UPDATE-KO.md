# RaceMenu 프리셋 단독 가져오기 — 자동 Export 제거

기준: Studio-Shared-Preset-Reconstruction-Source.zip (Facial Studio 0.6.22 / Dance Studio 0.6.2).

## 목적
RaceMenu 프리셋과 MO2 활성 리소스로 얼굴을 구성한다. 게임 셰이더 차이는 허용하며 기존 UI·편집·출력은 유지한다. 사용자가 요청하지 않은 Export Head NIF의 자동 연결은 하지 않는다.

## 변경 사항
- 공통 AutomaticFaceImport.Prepare에서 주변 NIF 검색, 과거 FaceAssociations 조회, 형상 동등 자동 연결, 후보 목록 및 자동 연결 상태 제거. 일반 프리셋 경로는 RaceMenuImport.Load의 원본 리소스 계산만 사용한다.
- Facial Studio와 Dance Studio의 프리셋 가져오기에서 자동 후보 선택 창 및 호출 제거. 사용하지 않는 NifPickerDialog 소스와 Dance Studio의 연결 컴파일 항목만 제거. 기존 고급 NIF/DDS/TRI 연결에는 변경 없음.
- 사용자 명시 NIF 경로, 저장된 .facepreview.json 복원, 현재 연결의 리소스 경로 변경은 유지. 명시적 NIF 연결 오류/취소에는 이전 미리보기를 보존한다. 기존 수동 NIF에서 TRI를 승계할 때 사용하는 연결 기록은 유지하되, 일반 프리셋 가져오기에서는 읽거나 쓰지 않는다. 과거 캐시 파일을 삭제하지 않는다.
- 기본 종족 우선, 등록 해석, 에린 보조 INI와 TRI 경로 처리의 직전 수정은 그대로 유지. 자동 Export 제거 뒤 에린의 원본 눈/부품을 보조 INI로 구성하는 기존 코드가 작동하는지 새 실환경 로그로 확인한다.
- 회귀 검사 소스에서 같은 이름/형상의 Export, 여러 후보, 다른 캐릭터의 홍채, 과거 연결, 잠긴 NIF, 취소·요청 교체, 명시적 NIF 연결을 검토하도록 변경. 기존 실제 에린 단독 검사에 자동 검색 비활성 옵션을 전달할 필요가 없어졌다. Dance Studio smoke는 프리셋 단독에서 Export 형상이 사용되지 않는지 검사한다.

## 아직 검증되지 않은 항목
- Cheyanne 진단 2번 로그의 729회 모프·9050 Sculpt 적용 결과가 실제 원본 정점에 반영되며 눈과 EyeBase가 완전히 복원되는지는 새 로그/미리보기 필요.
- 3DEyeBaseaces.tri의 출처, hair00.nif 의도, 기본 모프 누락, 피부 슬롯, 얼굴 노드/스키닝과 표면 방향은 Export 없는 새 로그 및 실제 리소스 기반으로 검토. 이번 변경에서 근거 없는 경로 보정이나 셰이더 변경은 하지 않음.
- 최초 1~8번 중 기존 DDS/알파/재질 및 렌더러를 변경하지 않았고, 4~7번의 정확성 및 8번 실환경 비교는 아직 합격 판정하지 않음.

## 확인
소스 호출 경로 및 제거된 API 참조를 정적으로 검사했다. 빌드·컴파일·회귀 테스트 실행·GPU/Skyrim 검증은 하지 않았다.

## 파일 변경 목록
- `docs/DEVELOPMENT_POLICY.md` 수정
- `editor/DanceStudio.csproj` 수정
- `editor/MainWindow.FaceImport.cs` 수정
- `editor/MainWindow.PreviewSmoke.cs` 수정
- `face_assets/AutomaticFaceImport.cs` 수정
- `face_assets/ExportedFace.cs` 수정
- `facial_studio/App/FacePreview.cs` 수정
- `facial_studio/App/FacePreviewImport.cs` 수정
- `facial_studio/App/MainWindow.cs` 수정
- `facial_studio/App/Program.cs` 수정
- `verification/face-import/ErinComplexionChecks.cs` 수정
- `verification/face-import/FaceAssemblyChecks.cs` 수정
- `verification/face-import/GpuSmoke.cs` 수정
- `verification/face-import/Program.cs` 수정
- `facial_studio/App/NifPickerDialog.cs` 삭제 (더 이상 호출되지 않는 자동 Export 팝업)
- `docs/PRESET-ONLY-IMPORT-UPDATE-KO.md` 추가


## 후속 수정 — 일반 프리셋 가져오기 초기화
- 일반 프리셋 가져오기는 같은 경로라도 새로운 얼굴 구성이다. 두 Studio에서 파일 경로 일치에 따른 수동 TRI/DDS 승계를 제거했다.
- 공통 `AdoptPresetScene`은 새 장면의 활성 Data 기준 텍스처 및 자동 TRI를 그대로 두고, 패널의 이전 수동 텍스처 폴더·연결 기록·보류 연결만 비운다. 이전 수동 NIF를 추가하지 않는다. 초기화는 성공한 새 장면의 적용 시점에만 수행한다.
- Facial Studio의 명시적 Data 경로 재연결(`reconnect:true`), 기존 얼굴 설정 저장/열기, 직접 NIF 열기 및 TRI/DDS 연결 경로는 유지한다. 다시 검색·생성 부품 로그 재시도는 프리셋 새 가져오기이므로 수동 연결을 승계하지 않는다.
- 환경 검색, 폴더 선택, 상태 캡처부터 기존 예외/취소 및 UI 복구 범위 안에서 처리한다. 실패·취소 시 이전 장면을 보존한다. 원본 파일, 사용자 저장 설정, 표정 편집 데이터 및 타임라인은 변경하지 않는다.
- 기존 개발 검사 소스에 같은/다른 프리셋의 초기화와 실패/취소 시 수동 연결 보존 확인을 추가했다. 실행하지 않았다. 이번 범위는 가져오기 초기화이며 기타 진단 문제 및 명시적 재연결의 기존 동작은 별도이다.

## 최신 후속 변경 — 공유 머리 재현 R4
R3 기반 머리 재현 개선과 범위/미검증 항목은 [SHARED-HEAD-FIDELITY-R4-KO.md](SHARED-HEAD-FIDELITY-R4-KO.md)를 참고한다. 프리셋 단독 가져오기, 명시적 연결, 전신 제외 및 원본 보존 정책은 유지한다.

## 최신 후속 변경 — 공유 얼굴 렌더링 R4.2
R4.1 이후 직접 NIF에서도 재현된 공통 렌더링 결함 수정, 원본 바이너리 근거 및 미검증 사항은 [SHARED-FACE-RENDER-R4.2-KO.md](SHARED-FACE-RENDER-R4.2-KO.md) 참고. 일반 JSlot 자동 Export 연결 금지와 기존 편집/출력 정책 유지.

## 최신 후속 변경 — 공통 NIF 본 좌표 R4.4
R4.3 일반 ToHead와 기존 Export/SkinBinding의 회전 관례 불일치를 원본 amb.nif의 두 공유 본 상대 변환으로 특정했다. 변경 사항, 외부 구현 근거, 회귀 검사 소스와 미실행 범위는 [SHARED-HEAD-BIND-R4.4-KO.md](SHARED-HEAD-BIND-R4.4-KO.md)를 참고한다. 프리셋 단독 가져오기 및 명시적 Export 선택 방침은 그대로 유지한다.

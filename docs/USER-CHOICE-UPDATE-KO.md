# 사용자 선택권 정책 수정 — 정적 소스 수정본

기준: Studio-Shared-Preview-Audit-Fixed-v2-Source.zip (직전 작업에서 생성된 v2, 사용자가 첨부한 Audit-Fixed ZIP의 후속 소스). 빌드, 컴파일, 테스트 실행 및 Skyrim/MO2 검증은 하지 않았습니다.

## 이번 변경
- 기존 명시적 Export 연결을 프리셋 절대 경로에 기록하고 파일/환경 해시 변경은 진단으로 처리. 경로 없는 구형 기록은 원래의 정확한 해시 증거가 있을 때만 재사용. 새 연결은 사용자가 선택한 경로를 기준으로 기억. 자동 형상 동등 판정만으로 재질/누락 부품을 덮어쓰지 않는 기존 보호 유지.
- 프로필 복원 시 과거 jslot, Export, 수동 TRI 해시 변경만으로 차단하지 않음. Export 병합 실패 시 프리셋 단독 복원 시도. 프리셋 실패 시 저장된 NIF 복원 시도. 명시적 이동 폴더의 유일 이름 후보는 해시가 달라도 허용.
- 양 앱의 동일 프리셋 재가져오기에서 수동 연결 재사용 시도. DDS 실패는 해당 부위 경고로 격리. 수동 TRI를 현재 디스크 내용으로 재로드; 기존 메모리 메시와 연결할 수 있도록 변경. TRI 선택 중 일부 파일 실패가 다른 선택을 막지 않음.
- 설정 저장에서 변경된 프리셋 해시 차단 제거. 로드 시점의 NIF/프리셋 해시 사용. 선택적 해시 조회 실패가 저장을 막지 않도록 일부 경로 개선. 캡처 manifest와 NIF의 과거 해시 차이는 경고.
- 자동 후보 목록에서 비호환 후보도 사용자에게 선택 가능하게 함. 병합 자체의 토폴로지/UV 안전 조건은 유지. 별도 NIF 로드는 기존 기능 사용.
- 기존 회귀 테스트의 해시 기반 거부 기대를 갱신하고, 프리셋 수정 후 기존 Export 선택 유지 테스트 추가. 테스트 미실행.

## 유지한 보호
읽기 도중 변경, 손상된 파일, 범위 초과, 부적절한 본/정점 대응, 자동 추정만으로 다른 캐릭터의 재질을 덮어쓰는 동작, 원본 파일 덮어쓰기 방지.

## 남은 작업 / 한계
- A05 실패한 연결의 영구 보류 목록, A11 모호한 자동 TRI 매핑 UI, A12 주 얼굴 대응 실패 시 부분 Export 병합/매핑 UI, A13 전용 연결 변경/해제 UI, A14 생성 부품의 Dance Studio 수동 재시도, A15 바인드 없는 별도 미리보기/rigid 연결 UI는 미완료.
- A16–A20 프로젝트 오프라인 트랙, HKX 매핑, 출력 스냅샷, 런타임 패키지 및 게시 경로는 이번에 변경하지 않음. 위험한 스키닝 강행이나 런타임 검증 무조건 제거는 하지 않음.
- 실제로 어떤 오류가 발생했다는 사용자 보고의 오류 메시지/발생 단계는 아직 제공되지 않아 해당 오류 수정 여부는 확인할 수 없음.
- 정적 검토와 ZIP 검증만 실시. Windows/WPF 컴파일 및 실제 UI, GPU, 게임 환경 미검증.

## 변경 파일
- `editor/MainWindow.FaceImport.cs`
- `face_assets/AutomaticFaceImport.cs`
- `face_assets/ExportedFace.cs`
- `face_assets/FaceAssetPanel.ImportPicker.cs`
- `face_assets/FaceAssetPanel.Profile.cs`
- `face_assets/FaceAssetPanel.cs`
- `face_assets/GameFaceCapture.cs`
- `facial_studio/App/FacePreviewImport.cs`
- `verification/face-import/FaceAssemblyChecks.cs`
- `verification/face-import/Program.cs`

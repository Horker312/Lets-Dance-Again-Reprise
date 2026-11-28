> 이전 작업 이력입니다. A16~A20은 이후 얼굴 재현 범위 재정리에서 원복되었습니다. 현재 상태는 `PREVIEW-FOCUS-STATUS-KO.md`를 참조하세요.

# 사용자 선택권 후속 수정 기록 (A01~A20)

기준: Studio-Shared-User-Choice-Source.zip. 이 문서는 소스 변경 기록이며 합격 판정이 아니다. 사용자 지시에 따라 빌드·컴파일·테스트 실행·GPU/게임 검증은 하지 않았다.

## 작업별 상태

| ID | 이번 소스 변경 및 한계 |
|---|---|
| A01–A04, A06–A10 | 직전 수정본의 사용자 지정 연결 및 변경 진단 유지. A01 연결 해제 경로에서 과거 기록 해시 읽기 실패로 명시적 경로 삭제가 중단되지 않도록 보완. 이 항목들은 재실행 검증하지 않았다. |
| A05 | 실패한 프로필 DDS/TRI 및 동일 프리셋 재연결을 보류 목록에 남겨 저장·재로드·확인/삭제할 수 있게 변경. 독립 NIF로 전환하는 경우나 일부 새 수동 DDS 실패에는 연결 자동 승계가 보장되지 않는다. |
| A11 | 양 앱의 폴더 매핑/수동 선택 경로를 노출하고 성공한 TRI만 자동 후보에서 제거. 충돌 후보를 직접 선택할 수 있으나 별도 우선순위 편집 UI는 미구현. |
| A12 | 확인된 Export의 주 얼굴이 매칭되지 않더라도 공통 머리 기준과 개별 바인드·토폴로지·UV가 확인된 부위만 부분 병합. 불가능한 병합은 독립 NIF 미리보기 안내. 범용 수동 Shape 대응 편집기는 미구현. |
| A13 | 양 앱에 Export 선택/교체 및 Export 없이 프리셋 재열기, 기존 연결 해제 기능 추가. 명시적 실패 시 기존 편집 장면 유지. |
| A14 | Dance Studio에 생성 HeadPart 로그 기반 재시도 추가. 로그가 다른 세션일 수 있음을 경고. 현재 프리셋 장면이 있어야 재시도 가능하며 모든 동적 부품을 지원한다는 뜻이 아니다. |
| A15 | Dance Studio에 현재 얼굴의 독립 미리보기 창 추가. 검증된 스키닝과 분리. 사용자가 직접 rigid 본과 좌표를 매핑하는 UI는 미구현. |
| A16 | 누락 파일을 오프라인으로 유지하여 프로젝트 열기·저장·부분 재연결 가능. 타임라인 편집값 유지. 스켈레톤 누락 시 대체 기준 자세만 사용하고 모션 출력은 재연결 전까지 보류. 유효하지 않은 새 소스는 여전히 파서에서 거부할 수 있다. |
| A17 | 명시적으로 승인한 본 매핑의 구조적 서명을 저장. 파일 내용 변경 후에도 현재 인덱스/이름/계층/바인딩 구조가 일치하면 재사용. 구조가 바뀌면 다시 선택. 구조 서명이 본의 의미까지 증명하는 것은 아니다. |
| A18 | 원본이 변경됐을 때 사용자가 선택하면 로드한 스냅샷에서 별도 출력. 원본 덮어쓰기 금지 및 기존 HKX 보존 검사 유지. |
| A19 | 편집한 schema 4 게임 패키지 재검사 및 별도 ZIP 생성 기능 추가. HKX/PCM16 WAV/카메라/표정 데이터와 OAR 조건을 확인하고 새 ID·토큰·해시를 작성. 원본 및 네이티브 런타임 검증은 그대로 유지. 지원 경로·스키마 밖의 패키지는 재출력이 필요하며 설치 대상 전체 토큰 충돌은 실제 배포 시 확인 필요. |
| A20 | 게임 실행 중에도 활성 폴더를 수정하지 않는 별도 ZIP 출력 가능. 변경된 이전 패키지는 유지하고 검증된 패키지만 아카이브. 활성 설치 폴더에 직접 게시할 때는 게임 종료 필요. |

## 구현 및 검증 경계

A05, A11, A12, A14, A15에는 위에서 명시한 사용 편의/UI 잔여 과제가 있다. 나머지도 소스 수정만 완료된 상태이며 실제 동작 확인 전에는 20개 전체 해결로 판정하지 않는다. 패키지 재검사는 편집기 측 검사이며 네이티브 파서/Skyrim에서 동일하게 허용되는지 아직 확인하지 않았다. 새 UI 문자열은 일부 한국어 직접 문자열을 사용하므로 다국어 리소스 정리가 남아 있다.

## 다음 회귀 검증 (실행하지 않음)

- A05: 실패 DDS·TRI 저장 → 재로드 → 누락 파일 복구 → 재연결.
- A11: 같은 이름의 TRI 후보 선택, 부분 성공 후 실패 후보 유지.
- A12/13: 동일 형상·다른 재질, 명시적 Export 교체/해제, 부분 병합 및 원래 장면 보존.
- A14/15: 생성 HeadPart의 로그 재시도, 공통 머리 바인드 없는 얼굴 독립 표시, 정상 다중 본 스키닝 회귀.
- A16: 여러 누락 트랙 중 일부만 재연결, 원래 시간·트림·소스 경로 보존. StabilityTests에 소스 테스트 추가.
- A17/18: 구조 동일한 HKX 수정 후 승인 재사용, 변경된 본 매핑 재검사, 수정된 원본과 별개로 로드 스냅샷 출력. PreservationTests에 소스 테스트 추가.
- A19/20: 해시가 변경된 카메라 패키지를 별도 ZIP으로 복구하고 원본 manifest 보존, 손상 데이터 거부, ZIP만 출력, 기존 패키지 보존. ContentTests에 재검사 소스 테스트 추가.
- 두 앱 컴파일, WPF UI, GPU, Skyrim SE 1.5.97/MO2 같은 세션 실환경 검증 필요.

## 파일 변경 목록

기존 변경 파일 23개, 신규 파일 4개, 누락 파일 0개.

- `editor/ContentTests.cs`
- `editor/Exporter.cs`
- `editor/GameExporter.cs`
- `editor/HkxBinding.cs`
- `editor/HkxDialogs.cs`
- `editor/MainWindow.FaceImport.cs`
- `editor/MainWindow.cs`
- `editor/Models.cs`
- `editor/MotionClip.cs`
- `editor/PackageUpdates.cs`
- `editor/PreservationTests.cs`
- `editor/ProjectRelink.cs`
- `editor/ProjectRules.cs`
- `editor/StabilityTests.cs`
- `editor/TimelineView.cs`
- `face_assets/AutomaticFaceImport.cs`
- `face_assets/ExportedFace.cs`
- `face_assets/FaceAssetPanel.ImportPicker.cs`
- `face_assets/FaceAssetPanel.Profile.cs`
- `face_assets/FaceAssetPanel.TriSet.cs`
- `face_assets/FaceAssetPanel.cs`
- `facial_studio/App/FacePreview.cs`
- `facial_studio/App/FacePreviewImport.cs`
- `docs/DEVELOPMENT_POLICY.md`
- `docs/USER-CHOICE-CONTINUATION-KO.md`
- `editor/MainWindow.PackageRepair.cs`
- `editor/PackageRepair.cs`

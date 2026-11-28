# Skyrim 캐릭터 재현 — 범위 재정리 및 1~8번 소스 검토

## 기준과 제한

- 기준 소스: `Studio-Shared-User-Choice-Continued-Source.zip`. 범위 원복 기준: 직전 `Studio-Shared-User-Choice-Source.zip`. 목표 기준: `PREVIEW-IMPLEMENTATION-PLAN-1-7-KO.md` 및 동일 세션 실환경 비교(8번).
- 제품 버전과 프리셋·클립 형식은 변경하지 않았다. 원래 ZIP을 보존했다. Windows 빌드·컴파일·실행·테스트·GPU 및 Skyrim 비교는 수행하지 않았다.
- 아래 상태는 구현 확인/정적 수정 여부이며 합격 조건을 충족했다는 판정이 아니다. 소스만으로 게임의 실제 표시 순서, 재질 우선순위, 모프 및 스키닝을 완전히 확정할 수 없다.

## A01~A20 재평가

| ID | 현재 결정 | 이유 |
|---|---|---|
| A01–A04 | 유지 | 현재 파일을 사용하고 명시적 Export/TRI 선택을 보존. 얼굴 재구성 및 수동 작업에 직접 관련. |
| A05 | 기존 부분 개선 유지 | DDS/TRI 연결 실패를 부분 처리하고 재연결할 수 있도록 함. 모든 경로의 완전한 승계는 미검증. |
| A06–A10 | 유지 | 얼굴 설정·프리셋·캡처·수동 TRI 처리에서 해시만으로 편집을 제한하지 않음. |
| A11–A13 | 기존 부분 개선 및 명시적 선택 유지 | 얼굴 부품·TRI·Export 교체와 복원에 직접 관련. 범용 우선순위/Shape 매핑 UI를 별도 목표로 확대하지 않음. |
| A14 | 기존 로그 재시도 유지 | 런타임 생성 HeadPart 재현에 관련. 동일 세션 자료 필요. |
| A15 | 독립 얼굴 미리보기 유지 | 스켈레톤 부착 불가 시 얼굴 자료 자체를 확인하는 기존 대안. 정상 애니메이션 부착을 구현했다는 판정이 아님. 새로운 범용 본 편집 UI는 범위에서 제외. |
| A16 | 원복·범위 제외 | 일반 프로젝트 오프라인 복원은 현재 얼굴 재현 목표와 별개. |
| A17 | 원복·범위 제외 | 일반 HKX 프로젝트 매핑 증거 정책 변경은 이번 얼굴 스키닝 개선과 별개. |
| A18 | 원복·범위 제외 | 모션 출력 및 스냅샷 정책 변경은 얼굴 재현과 별개. |
| A19 | 원복·범위 제외 | 게임 패키지 재검사/재출력 추가 기능 불필요. 기존 런타임 검증 유지. |
| A20 | 원복·범위 제외 | 게임 실행 중 ZIP만 출력하는 기능 불필요. 기존 게시 및 기존 패키지 보호 정책 유지. |

원복은 직전 소스와 비교하여 `editor/ContentTests.cs`, `Exporter.cs`, `GameExporter.cs`, `HkxBinding.cs`, `HkxDialogs.cs`, `MainWindow.cs`, `Models.cs`, `MotionClip.cs`, `PackageUpdates.cs`, `PreservationTests.cs`, `ProjectRelink.cs`, `ProjectRules.cs`, `StabilityTests.cs`, `TimelineView.cs` 14개를 바이트 단위로 복원한다. 이번 범위에서 새로 추가됐던 `editor/MainWindow.PackageRepair.cs`, `editor/PackageRepair.cs` 두 파일을 제거한다. 얼굴 전용 `MainWindow.FaceImport.cs`와 공통 로더는 원복하지 않는다. 네이티브 runtime 코드는 변경하지 않는다.

## 최초 1~8번 기준으로 본 현재 상태

| # | 소스 확인 / 이번 개선 | 합격 조건과 미확인 사항 |
|---|---|---|
| 1. DDS 원본 밉맵 | `DdsTexture.ReadMipChain`과 `FaceRenderer.AuthoredTexture`의 다중 레벨 업로드, MAX_LEVEL 제한, 단일/손상 체인의 top-level 생성 fallback 유지. 손상된 하위 레벨에서도 정상 최상위 색/알파가 유지되는 회귀 테스트 추가. | 실제 GPU의 근/원거리 픽셀, 피부·헤어 실제 DDS, raw pitch와 BC 포맷별 확인 미실행. |
| 2. 투명 부위 정렬 | NIF 알파 임계값/비교 함수, blend와 opaque의 분리, 깊이 기반 정렬 및 No Sorter 진단 유지. 게임 순서 근거 없는 정책은 추가하지 않음. | 동일 NIF의 No Sorter 유무와 겹친 머리카락/속눈썹의 정면·측면 비교 필요. |
| 3. 피부·눈·헤어 재질 | 확인된 Export 비-FaceGen 재질 병합에서 Diffuse를 보존할 때 슬롯 0 참조를 일치시키고, 같은 재질 해석 방식에서 Export가 참조하지만 해석하지 못한 보조 DDS는 기존 해석된 프리셋 DDS를 경고와 함께 유지. 의도적으로 비운 슬롯은 그대로 비움. 기존 tint 처리와 형상 동등만인 자동 연결의 재질 보존 유지. 진단에 참조와 실제 경로 표시. | 실제 NIF/TXST/프리셋 우선순위, skinOverrides의 지원 범위, 틴트와 홍채/헤어 마스크 및 실제 GPU 결과 미검증. fallback이 게임과 정확히 같다는 주장이 아님. |
| 4. HeadPart 및 부착물 | 공유 NIF의 확인된 대응과 미확정 원본 Shape 유지, 기존 명시적 Export 복원 유지. 복원된 HeadPart에도 기존 종족 expression TRI 변형 경로와 옵션으로 선택된 확장 TRI 처리를 적용하고 base fallback 및 개별 실패 진단 추가. | 실제 표시/숨김/물리 보조 Shape와 생성 HeadPart의 정확한 매핑 미검증. TRI 변형 및 확장도 실제 자료로 확인 필요. |
| 5. 중립 얼굴 형상 | 명시적 저장 부품이 모두 해석되고 후보 종족이 같은 기본 부품·텍스처에 동의하는 기존 조건을 유지하면서, Export 선택 자체로 기본 부품·피부 텍스처가 빠지는 조건을 제거. 기존 모프/Sculpt 평가 순서는 변경하지 않음. | 종족/성별 상속, 커스텀 TRI, 체중, Sculpt 순서 및 목 경계 실제 비교 미검증. |
| 6. 스키닝/노드 변환 | 기존 허용 오차 내에서만 받아들인 피부 가중치 합을 미리보기용 복사본에서 1로 정규화해 이동량과 기준 정점의 축소/확대를 방지. 불량 인덱스·본·가중치는 기존대로 격리. | 실제 게임과 동일한 커스텀 리그의 다중 본/변환/목 경계 비교 필요. 스켈레톤과의 위치 대응이 불명확한 부위는 독립 미리보기만 가능할 수 있음. 정규화는 게임 알고리즘 자체를 입증한 것이 아님. |
| 7. 표정 후 표면 방향 | Dance Studio의 CPU 스킨 캐시와 공통 렌더러가 동일 배열을 재사용하더라도 기준 Reference/Export 상태가 바뀌면 노멀 갱신. 기존 기하 노멀 보정과 화면 미분 탄젠트 유지. | MFG/MFEE 0/50/100 및 동시 적용에서 실제 노멀맵, 입술·눈꺼풀·목, 미러 UV 확인 필요. RaceMenu 표면 갱신 방식 자체는 미확정. |
| 8. 실환경 검증 | 자료 준비 체크리스트 작성. | 미실행. 같은 게임 세션의 .jslot, Export Head NIF/DDS, 활성 Data/MO2 순서와 인게임 화면 필요. |

## 실제 변경된 얼굴 관련 파일

- `face_assets/ExportedFace.cs` — 비-FaceGen Export 재질 보존 및 미해결 슬롯 fallback, 진단.
- `face_assets/RaceMenuImport.cs` — 확인된 종족 기본값을 Export 경로에도 유지, 복원 HeadPart의 expression TRI 경로 일관화.
- `face_assets/FacePartDiagnostics.cs` — 최종 슬롯 참조/경로와 선언/자동/수동 TRI 출처 진단.
- `editor/DanceRenderScene.cs` — 이미 허용된 피부 가중치 정규화, 기준 노멀 캐시 갱신.
- `facial_studio/App/OpenGl/FaceRenderer.cs` — 기준 형상이 변경됐을 때 노멀 버퍼 갱신 조건 보완.
- `verification/face-import/SharedPreviewRegression.cs` — DDS 하위 레벨 손상 fallback, Export 슬롯 fallback 및 보존 테스트 소스.
- `verification/face-import/FaceAssemblyChecks.cs` — 실제 바닐라 기본 부품 유지 테스트 소스.
- `editor/FaceRecoveryTests.cs` — 가중치 합 0.99의 중립/턱 이동 및 기준 노멀 갱신 테스트 소스.

## 다음 검증 순서 (아직 실행하지 않음)

1. `FaceImportChecks --shared-preview-regression <output>`: DDS 및 재질 보존, TRI, 공유 HeadPart, 알파 정렬/노멀 합성 테스트. `--race-defaults <Data> <output>` 및 `--assembly-smoke`는 실제 리소스 또는 기존 fixture와 함께 사용. 명령 인수는 `verification/face-import/Program.cs`에서 확인한다.
2. Dance Studio `--face-recovery-test <fixture>`: 기존 복원과 새로운 다중 본/노멀 테스트. 실제 GPU 확인은 `--eye-material` 및 `--gpu` 등 기존 검사 경로와 동일 입력으로 별도 수행한다.
3. 동일 게임 세션 자료: .jslot, Export Head NIF와 DDS, 게임/MO2 활성 플러그인·모드 순서, 원본 NIF/TRI/DDS, 정면·측면·45도 화면. 바닐라 남녀, High Poly Head, 에린, 별도 커스텀 헤드에서 각 1개 이상을 비교한다.
4. 같은 카메라 조건과 동일 표정 값(중립, MFG/MFEE 0·50·100% 및 동시 적용)으로 부위별 비교. Dance Studio에서는 같은 애니메이션의 기준 자세와 동일 프레임 비교. 헤어·속눈썹·장식·목 경계 및 누락 자료에 대한 원인을 분리 기록.
5. 합성 소스 테스트의 통과, 실제 GPU 결과, 실제 Skyrim 결과를 별개로 기록. 1~7번은 최초 계획의 합격 조건을 충족할 때까지 미검증 상태를 유지한다. 이번 단계에서 완성률을 임의로 수치화하지 않는다.

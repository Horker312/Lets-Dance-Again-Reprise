# Facial Studio / Dance Studio — 3건 회귀 수정 검토

기준: `Studio-Shared-Preview-Reviewed-Source.zip` (Facial Studio 0.6.22 / Dance Studio 0.6.2). 버전·프로젝트 형식 유지. 빌드·컴파일·실행 금지 조건 준수.

## 1. 다른 캐릭터 Export 혼입 방지

- `AutomaticFaceImport.InspectScenes`: 누락 HeadPart가 없고 양쪽 표시 Shape가 모두 유일하게 대응하며 중립 형상이 일치할 때만 자동 동등 판정. 부분 일치는 호환 후보로만 제공한다.
- `AutomaticFaceImport.Prepare`: 이전 명시적 선택의 프리셋, 환경 및 NIF·의존 리소스 해시를 확인한다. 후보 조사 당시의 NIF 해시와 실제 불러온 NIF 해시를 비교하고 저장 연결을 재확인한다. 실패하면 기존 준비된 프리셋을 유지하고 재확인 가능한 후보로 표시한다.
- `RaceMenuImport`의 Export 기반 생성 부품 해석은 확인된 Export에만 허용하며, 조사한 Export 장면을 복원 단계에 재사용한다. `ExportedFace.Apply` 자체에서도 확인 없이 부분 호환 Export를 적용하는 것을 거부한다. 반환 전 NIF 해시도 확인한다.
- 이 변경은 불완전한 장면의 자동 복원을 막는 것이다. 완전한 형상 동등성이 모든 재질 또는 캐릭터 정체성까지 증명하는 것은 아니다. 그런 수준의 검증은 별도 게임 자료가 필요하다.

## 2. 공유 NIF 부분 매핑

- `HeadPartShapeMapping.ExactNames`: 그룹 전체 수량 일치가 아니라, 각 레코드 ID·EditorID·Shape 이름이 고유한 경우 독립적으로 확정한다. 중복 ID, 중복 EditorID, 중복 Shape 이름은 연결하지 않는다.
- `RaceMenuImport`: 확정된 Shape에만 해당 HeadPart의 TXST/MODS·TRI·모프를 적용한다. 나머지 Shape의 원본 NIF 형상 및 재질은 유지하되 `HeadPartOwnershipUnresolved`로 표시하고 자동 프리셋 재질 및 MFEE TRI 연결을 보류한다. 이미 숨김/물리 보조로 판정된 Shape는 기존 표시 상태를 유지한다. 누락 ID와 미확정 Shape의 진단을 남긴다.
- 명시적 수동 연결은 기존대로 가능하다. 원본 NIF에 들어 있는 Shape 자체가 해당 프리셋에서 실제로 표시되는지는 게임 비교 전 확정하지 않는다. 원본 재질로 남은 Shape는 인게임 결과와 다를 수 있다.
- `ExportedFace.MatchExisting`은 소유권 미확정 Shape를 자동 대응의 근거로 사용하지 않는다. 동일 이름의 미확정 원본 Shape와 충돌하는 Export 복원은 기존 중복 방지 규칙대로 보류한다.

## 3. Export로 주 얼굴 복원 시 공통 머리 바인드

- `ExportedFace.Apply`: 확인된 주 얼굴이 실제 NPC Head 바인드를 갖고 있고 그 행렬과 역행렬이 유한하며 가역적이면 기존 Export 미리보기 프레임을 실제 머리 로컬 프레임으로 변환한다. 주 얼굴 복원 성공 이후 `GlobalToHead`, `HasHeadBind`를 함께 설정한다.
- 이미 유효한 장면 바인드가 있으면 유지한다. 기존 자체 바인드 없는 부품은 공통 기준을 쓰는 기존 `FaceScene.AddNif` 방식에 맞춰 재배치한다. 유효하지 않은 변환은 오류로 처리한다.
- 유효한 바인드가 없는 단독 Export는 Facial Studio의 형상 복원은 가능하되 가짜 스켈레톤 바인드를 만들지 않는다. Dance Studio의 안전한 표시 조건을 제거하지 않았다. 실제 다중 본 가중치와 매핑은 기존 검증 경로를 유지한다.

## 추가/변경한 회귀 테스트 (소스만 작성)

- `verification/face-import/SharedPreviewRegression.cs` (`--shared-preview-regression <output>`): 독립 매핑, 같은 EditorID 충돌, 중복 Shape 이름, 보조 Shape 추가.
- `verification/face-import/FaceAssemblyChecks.cs` (`--assembly-smoke <output> <head-nif> <collision-nif> <data>`): 같은 얼굴·같은 눈 이름을 쓰되 다른 눈 HDPT의 두 jslot, 눈 메시가 없는 상태의 단독 잘못된 Export, 두 후보, 명시적 선택과 해시 연결, 변경된 Export 해시, 직접 미확인 Load 거부, 부분 공유 NIF/전체 충돌과 재질 오버라이드 보류. NPC Head 노드가 있는 합성 Export에서 주 얼굴 복원 및 공통 바인드, 바인드 없는 대조군, Facial Studio GPU 캡처 비교. 같은 테스트에서 `<output>/head-recovery-fixture.json`을 생성한다.
- `editor/FaceRecoveryTests.cs` (Dance Studio `--face-recovery-test <output>/head-recovery-fixture.json`): 위 합성 fixture를 공유하여 기본/커스텀 리그의 실제 `DanceRenderScene` draw pose와 머리 본 이동, 바인드 없는 대조군 확인. Dance Studio GPU 픽셀 검증까지 수행하는 테스트는 아니다.

## 실제 수행한 확인 및 한계

- 원본 ZIP과 수정 ZIP을 바이트 단위로 비교하고 ZIP CRC 검사를 수행했다. 기존 파일을 삭제하거나 제품 버전을 변경하지 않았다.
- C# 소스와 호출 경로를 정적으로 검토했다. 이 환경에서는 빌드·컴파일·실행을 하지 않았다. 따라서 컴파일 성공, 회귀 테스트 통과, GPU 픽셀 결과, Skyrim/MO2 실환경 일치 여부를 주장하지 않는다.
- 실제 RaceMenu의 생성 부품, 공유 NIF의 최종 표시 정책, 본 변환/표면 갱신과 인게임 정확도는 동일 세션의 자료로 추가 검증해야 한다.

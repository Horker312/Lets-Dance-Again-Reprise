# RaceMenu 얼굴 미리보기 — 1~7번 재검토 및 수정 기록

기준 입력: `Studio-Shared-Preview-Improved-Source(1).zip`, `RaceMenu-Face-Preview-Implementation-Plan-1-7-KO.md` (2026-11-24). Facial Studio 0.6.22 / Dance Studio 0.6.2. 이전 개선 ZIP에 들어 있던 구현을 출발점으로 삼았으며, Authored Alpha로 되돌리지 않았다. 본 문서는 이전 `SHARED-PREVIEW-IMPROVEMENTS-KO.md`의 후속 기록이다. 상충할 경우 본 문서의 설명이 현재 소스에 해당한다.

## 판정 기준

- 구현 검토와 실제 게임 일치 검증을 구분한다. 이 배포물은 수정된 소스와 미실행 테스트 소스뿐이다.
- 빌드, 컴파일, 의존성 복원, 테스트 실행, OpenGL 실행 및 Skyrim/MO2 실행은 하지 않았다. ZIP CRC, 원본과의 파일별 차이, 수정된 호출 지점과 회귀 테스트 소스를 정적으로 점검했다.
- 인게임 자료 없이 엔진의 정렬 정책, 재질 슬롯 우선순위, 종족 상속, 본 좌표계 및 표면 갱신 정책을 새롭게 확정하지 않는다. 기존에 합리적으로 작동하던 미리보기 정책은 유지하되, 계획과 충돌하거나 불명확한 부분은 보류하고 진단을 추가한다.

## 항목별 결과

| # | 재검토에서 확인한 차이 및 이번 수정 | 합격 조건 중 남은 사항 |
|---|---|---|
| 1. DDS | 기존 2D 원본 다중 밉 디코딩, GPU 레벨 업로드, 짧은 체인 MAX_LEVEL 제한은 유지. 한 레벨만 저장된 DDS가 선형 필터로만 표시되던 경로를 생성 밉으로 수정하고 사유를 기록. 생성 체인의 GPU 예상 비용을 실제 레벨별 RGBA8 합계로 계산하여 1×N 텍스처도 과소계산하지 않음. | 색·알파가 다른 하위 레벨, 원거리 GPU 샘플, 실제 피부/헤어 DDS 및 잘린 체인 검증. GPU 테스트 미실행. |
| 2. 투명 정렬 | No Sorter를 정렬 앵커로 취급하던 미검증 변경을 제거. 기존 stable back-to-front 거리 정렬 및 변형 중심 사용 유지. No Sorter, 원본 NIF의 Shape 블록 순번, 알파 기준을 기록. 동일 거리의 순서는 입력 순서 유지. | Shape 블록 순번은 게임의 장면 그래프 순서와 동일하다고 주장하지 않음. 겹친 헤어/속눈썹과 플래그 변경 게임 캡처로 정렬 정책 확정 필요. |
| 3. 재질 | 검증된 Export 매칭에서 Diffuse가 누락돼도 AlphaFlags/AlphaReference/Opacity를 원본 Export에서 가져오도록 이동. Export에 이미 연결된 FaceTint가 있을 때 미검증 슬롯 6 override가 이를 덮어쓰지 않도록 보류하고 진단. 이전 슬롯/눈 반사/틴트 로더와 GPU 입력 진단 유지. | 피부·눈·헤어의 NIF/TXST/프리셋/런타임 실제 우선순위, 마스크·오버레이 비교 및 skinOverrides 검증. Export tint가 실제 게임의 최종 합성 결과인지도 같은 세션에서 확인 필요. |
| 4. HeadPart | 공유 NIF의 기존 완전 일대일 EditorID/Shape 이름 매핑 유지(잠정적). 완전한 대응을 만들지 못한 공유 그룹에서 첫 HDPT가 모든 Shape를 가져가던 경로를 제거. 해당 그룹만 보류하고 HDPT/Shape 이름을 기록하며 기존 MissingHeadParts/Export 복원 경로가 처리할 수 있도록 함. 다른 NIF는 유지. | 실제 게임에서 동일 NIF를 별도 인스턴스로 붙이는 경우의 배치와 재질, 이름 대응을 넘어선 소유권, 동적 부착물 및 물리 메시 검증 필요. 한 그룹의 일부만 확인 가능한 경우도 현재는 그룹 전체를 보류하는 보수적 정책임. |
| 5. 중립 형상 | 기존 종족 후보 일치 조건, TRI 대응, 체중, Sculpt 계산 순서를 유지. 후보별 FormID/EDID, 추정 성별, morph-race 상속 해석 결과를 추가로 기록. 후보 상속 해석 실패 시 보류 사유 명시. | RACE 기본 얼굴 데이터 상속 및 순서의 실제 검증은 수행하지 않음. 바닐라 남녀·HPH·에린·커스텀 헤드 체중 0/50/100 Export 비교 필요. |
| 6. 스키닝 | 기존 skeleton-only 다중 본 계산과 위치 보정 순서 유지. 이름의 중복·누락, 본 계층의 순환/범위, bind 및 placement 행렬의 유효성, 가중치의 범위/중복/합을 검사. 매핑 실패를 evaluated placement만으로 rigid 표시하지 않도록 변경. 문제 Shape만 보류하고 여러 오류를 Shape별로 기록. | 기준 자세에서 NIF bind와 rig reference의 실제 일치, 내장 전체 rig·ExportPreviewBind 경로, model-space normal map의 본별 변형, 재생/탐색 비교 필요. 행렬의 수치적 유효성 검사가 좌표계 일치의 증거는 아님. |
| 7. 표면 방향 | 이전 authored-normal transport 및 피부/헤어 채널 해석 유지. Reference 배열 교체나 ExportedGeometry 전환 시 rest normals를 다시 계산. 프래그먼트 셰이더에서 축퇴 기하 노멀 및 방향을 결정할 수 없는 UV tangent frame에 대한 안전한 fallback 추가. 유효한 mirrored UV의 handedness는 유지. | RaceMenu 실제 갱신 방식과 비교 전에는 authored tangent/bitangent 버퍼 갱신을 새롭게 추정하지 않음. UV 경계 및 입술/눈꺼풀/목 경계, MFG/MFEE 0/50/100 비교 필요. |

## 수정된 테스트 소스 (실행하지 않음)

- `verification/face-import/SharedPreviewRegression.cs`: 단일 레벨 DDS, 홀수/세로형 생성 밉 비용, No Sorter 미검증 상태의 거리 정렬, 동률의 안정 정렬. 기존 다중 밉·TRI·노멀 테스트 유지.
- `verification/face-import/FaceAssemblyChecks.cs`: 같은 NIF를 공유하는 HDPT의 Shape별 재질과 모호한 공유 그룹 보류 시 다른 얼굴 유지.
- `editor/MainWindow.PreviewSmoke.cs`: 정상 다중 본 Shape와 누락 본/특이 bind Shape를 함께 구성하여 정상 Shape 보존 및 개별 진단 확인.

Windows에서 나중에 검증할 때 기존 실행 방법:

```powershell
dotnet run --project verification/face-import/FaceImportChecks.csproj -- --shared-preview-regression C:\StudioChecks
```

`--assembly-smoke`, `--preset-compare`, `--gpu`, `--race-defaults`, Dance Studio preview smoke는 해당 프로그램의 인수와 실제 리소스를 준비한 뒤 별도로 실행한다. 기존 검증 문서에 기록된 과거 테스트 결과는 이 수정본의 통과 증거가 아니다.

## 실제 게임 자료가 필요한 부분

동일 세션의 `.jslot`, Export Head NIF/DDS, MO2의 활성 플러그인과 리소스 우선순위, 원본 NIF/TRI/DDS 및 게임 캡처를 같은 조건으로 비교해야 한다. 알파 플래그만 바꾼 헤어/속눈썹, 체중 변화, 기본/커스텀 헤드, 턱/눈/목 본을 사용하는 리그, MFG/MFEE 단독 및 동시 적용이 핵심이다. 게임/ENB 조명과 후처리 차이는 허용하고 지오메트리와 재질 입력을 먼저 판정한다.

기존 TRI 호환성 개선은 그대로 유지하였다. 제보된 실제 TRI 파일이 없고 테스트를 실행하지 않았으므로 해당 종료 증상이 해결됐다고 판단하지 않는다. 버전, 프리셋/클립 형식, MFG/MFEE 식별자, 기존 수동 연결 형식은 변경하지 않았다.

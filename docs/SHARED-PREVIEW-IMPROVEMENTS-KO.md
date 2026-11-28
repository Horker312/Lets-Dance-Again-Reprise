# 공통 얼굴 미리보기 개선 — 소스 검토용

> 이전 개선본의 기록입니다. 후속 계획서 재검토와 현재 동작은 [SHARED-PREVIEW-REVIEW-1-7-KO.md](SHARED-PREVIEW-REVIEW-1-7-KO.md)를 우선 참고하세요.

기준: `Studio-Shared-Authored-Alpha-Source.zip`. 제품 버전, 기존 런타임 코드 및 외부 라이선스는 유지했다. 이 변경은 빌드, 컴파일, NuGet 복원, 프로그램 실행, Skyrim/MO2 검증을 하지 않은 소스 단계 변경이다.

## 변경 내용과 남은 검증

| 항목 | 변경 | 남은 검증/제한 |
|---|---|---|
| DDS 2D 밉맵 | 지원하는 기존 raw/BC 형식에서 저장된 각 레벨을 독립 디코딩하고 OpenGL에 그대로 업로드. 불완전하지만 정상적인 partial chain은 MAX_LEVEL을 지정. 기존 큐브 경로 유지. GPU/메모리 한도 적용. | 합성 tint/overlay, 손상·미지원 체인은 기존 생성 밉맵 경로로 대체하고 진단에 기록. BC 블록 자체를 GPU에 전송하는 방식은 아님. 실제 GPU 샘플링 검증 필요. |
| 투명 정렬 | No Sorter(bit 13) Shape을 기존 순서의 앵커로 유지하고 나머지 연속 구간을 깊이순 정렬. 변형 후의 중심 사용. vertex color 플래그와 별도로 vertex alpha 적용. | Skyrim SE의 실제 패스 순서, 삼각형 단위 교차 투명도, 알파 테스트와 블렌딩 조합은 게임 캡처로 확인해야 한다. |
| 재질 | 눈 TXST의 TX05/TX02를 각각 NIF 슬롯 4/5로 연결하고 DDS 형식 검증 후 적용. 슬롯의 선언/해석 경로, 셰이더 플래그, 원본/생성 밉맵 여부 진단. | 다른 TXST 슬롯의 기존 매핑과 FaceGen/Erin 틴트 합성은 유지. 게임의 최종 재질 및 마스크, 조명, ENB/Community Shaders 효과는 미검증. |
| 부품 매핑 | 같은 NIF를 참조하는 HDPT들이 모든 Shape과 정확히 일대일 EditorID/Shape 이름 대응을 이룰 때 분리 적용. 모호한 경우 기존 우선순위 유지 및 진단. | 이름만으로 완전한 런타임 소유권을 증명할 수는 없다. 자동 생성 부품, SMP 등의 동적 부착물은 실제 Export Head/등록 정보가 필요. |
| 중립 형상 | 종족 후보별 성별/슬롯 기본값이 유일하고 모두 동일한 경우만 보충. 모호하면 진단하고 추측하지 않음. SkinnyMorph 부재 및 중립 계산 순서 진단. | RACE 상속과 커스텀 헤드의 게임 적용 순서 자체는 기존 구현 유지. 게임의 실제 actor 및 RaceMenu 상태 필요. |
| 스키닝/노드 | Dance Studio의 skeleton-only 다중 본 스키닝을 위치 보정과 함께 적용. 로컬 보정→본 가중합→head-local 보정→head pose/mirror. 본 역전치 행렬로 노멀도 가중합. | 미확인 본/바인드는 기존 보정된 rigid 경로를 제한적으로 유지. 전체 rig, ExportPreviewBind가 있는 경우와 model-space normal map의 본별 변형은 별도 검증 필요. |
| 표면 방향 | NIF 저장 노멀을 원본/변형 기하 노멀 간 회전으로 전달하고 정규화. loose neutral과 baked export의 기준 구분, degenerate/180도 케이스 처리. | UV derivative 기반 tangent frame은 기존 유지. NIF 저장 탄젠트/bitangent 및 부품 간 경계 노멀 일치, 게임 model-space normal map 변형은 미완료. |
| 실환경 검증 | 기존 `--preset-compare` 보고서에 해석된 DDS 경로, No Sorter, 평가 노멀 각도 편차를 추가. | 실제 세션 자료가 없어 실행하지 않음. 두 편집기 화면/게임 화면 비교 및 GPU 검증 필요. |

## TRI 호환성 제보

- `SameTopology`, NIF/TRI 비교, 확장 TRI 비교가 같은 indexed-triangle 비교기를 사용하도록 수정했다. 삼각형 레코드 순서와 같은 winding의 cyclic permutation만 허용한다. 정점 재배열이나 winding 변경을 추정하지 않는다.
- 명시적으로 동일 정점 대응을 확인한 경우 기준 좌표가 다른 확장 TRI의 델타를 연결할 수 있다. 기준 정점은 유지하며 임시 병합 후 교체한다. 중복 모프 충돌 정책은 기존 유지한다.
- 이 스냅샷의 직접 수동 TRI 연결은 `AttachManualTri` 경로로 이미 별도 처리되고 있다. 이 경로의 기존 부분 인덱스 연결 및 override 정책은 변경하지 않았다. 제보에서 사용된 NIF/TRI 파일이 없으므로 `kumaly`, `mouth_ss`, `eyebase_extra` 자체의 재현/해결은 미검증이다. 오류 표시만으로 프로세스 종료를 단정하지 않는다.

## 나중에 실행할 검증 (이번 작업에서 미실행)

Windows / 기존 프로젝트 의존성 준비 후 다음 회귀 테스트를 실행할 수 있다.

```powershell
dotnet run --project verification/face-import/FaceImportChecks.csproj -- --shared-preview-regression C:\StudioChecks
dotnet run --project verification/face-import/FaceImportChecks.csproj -- --preset-compare <jslot> <MO2_Data> <export_nif> <report.md>
```

첫 테스트는 외부 게임 파일 없이 생성하는 raw/BC1 mip, 잘못된 mip 수/길이/예산, TRI 순서/기준 좌표/실패 시 기존 연결 보존, 공유 NIF 이름 매핑, No Sorter, 노멀 회전의 검사 소스다. 통과 여부는 미확인이다. 기존 `--resource-compat`, `--assembly-smoke`, `--race-defaults`, `--eye-material`, `--gpu` 및 Dance Studio preview smoke도 함께 실행해야 한다.

실환경 검증 자료는 동일 세션에서 저장한 jslot, Export Head NIF와 DDS, MO2 모드/플러그인 순서 및 게임 버전, 중립/눈 감기/입 열기/턱·목 애니메이션 화면, 헤어 겹침 화면을 권장한다. 카메라·조명 차이를 기록하고 Shape별 지오메트리와 재질을 먼저 대조한다.

## 참고 자료

- Microsoft DDS Programming Guide: https://learn.microsoft.com/en-us/windows/win32/direct3ddds/dx-graphics-dds-pguide
- Microsoft DDS Texture Example: https://learn.microsoft.com/en-us/windows/win32/direct3ddds/dds-file-layout-for-textures
- DirectXTex ComputePitch: https://github.com/microsoft/DirectXTex/wiki/ComputePitch
- No Sorter bit: https://skmod.hatenablog.com/entry/mesh/Nifskope5
- TXST enum: 저장소 내 `vendor/CommonLibSSE-NG/include/RE/B/BSTextureSet.h`; NIF 슬롯 참고 https://baddogskyrim.github.io/BethesdaLibrary/file-formats/textures-materials/

위 자료는 파일 구조와 플래그 의미를 확인하기 위한 참고이며, Skyrim SE가 모든 경우 동일한 렌더링 정책을 사용한다는 증거가 아니다.

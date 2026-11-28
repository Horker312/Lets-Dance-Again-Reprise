# R4.4 — NIF 회전 관례 통일 및 HeadPart 상대 좌표 수정

기준: `LDA-R-Fixed-List-Free-Camera-Shared-Face-R4.3-Source.zip`.

## 발견한 실제 결함 (P0)
R4.3 `FaceScene.AddNif`의 동일 NiSkinData BoneList SkinTransform을 `ExportTransform`으로 읽어서 SkinBinding.Bind에 저장하고 `Transform`으로 별도 계산하여 ToHead에 저장했다. 두 함수의 회전은 서로 전치 관계였고 이동 성분은 동일했다. 전신 좌표계에 가까운 HPH 얼굴과 머리 근처 로컬 좌표의 눈/눈썹/헤어가 다른 상대 위치에 표시될 수 있었다. 고정된 방향으로 눈만 회전시키거나 모프를 보정하는 문제가 아니다. `NifHierarchyReader`에도 동일한 기존 일반 변환 관례가 있었다.

근거: 사용자가 제공한 `amb.nif` SHA256 `80bee2fd398e39028e35926ffcf7ce7c9a6362f9256e78892a5dacefafa2ea7d`의 BSDynamicTriShape, NiSkinData를 Nifly와 별개로 바이너리에서 읽었다. 헤드 3598개 정점(블록 11), 헤어 205개(블록 17)는 모두 Head/Spine2 본을 공유한다. 메시 로컬 -> Head를 H, 메시 로컬 -> Spine2를 S라고 하면 .NET 행벡터 관례에서 `inverse(H) * S`가 Head -> Spine2 관계다. 동일 본의 동일 바인드 포즈라면 각 메시의 로컬 원점에 관계없이 같아야 한다. 실제 원본 파일에서 다음 값을 얻었다(독립 배정밀도 계산; float 런타임은 소수점 끝자리 차이 가능).

| 회전 해석 | 얼굴/헤어 Head->Spine2 이동 성분 거리 | 선형 성분 최대 차이 |
|---|---:|---:|
| R4.3 ToHead 방식(직렬화 9 floats를 그대로 행벡터 행렬로 사용) | 31.94105894 | 2.74805e-7 |
| R4.3 SkinBinding.Bind/Export 방식(직렬화 9 floats를 전치하여 행벡터 행렬로 사용) | 0.0000200215 | 2.76632e-7 |

주의: 이 수치는 본 간 관계 불일치이며 화면에서 31.94 단위 이동했다는 뜻이 아니다. 실제 정점별 두 해석 사이 최대 위치 차이는 얼굴 약 0.51928, 눈 0.19436, 눈썹 0.19808, 헤어 0.17544, 입 0.20740 단위. R4.3 사용자 로그의 `Head bind convention comparison`과 일치한다. 원본 정점의 기하학적 중심 X(좌표 단위, 화면 좌우가 아님)는 다음과 같다.

| 부품 | 기존 | 수정 관례 |
|---|---:|---:|
| 얼굴 | -0.251318 | -0.063673 |
| 눈 | +0.083757 | -0.084780 |
| 눈썹 | +0.058177 | -0.116684 |
| 헤어 | +0.021164 | -0.017372 |
| 입 | +0.080310 | -0.084390 |

얼굴 대비 눈 중심 X 차이는 +0.335075에서 -0.021107로 바뀐다. 이것은 프리셋의 대칭을 강제하는 것이 아니라 원본 본 변환을 일관되게 적용한 결과이며, 게임 이미지와 일치한다고 단정하지 않는다.

## 외부 구현 근거
- Nifly `NiSkinData`: boneTransform은 skin CS -> bone CS; skinTransform은 global CS -> skin CS. https://github.com/ousnius/nifly/blob/main/include/Skin.hpp
- Nifly `MatTransform::ApplyTransform`: 스케일 후 회전, 마지막 이동. `Matrix3` 곱은 행과 열벡터의 내적. https://github.com/ousnius/nifly/blob/main/include/Object3d.hpp
- Microsoft System.Numerics.Matrix4x4: 벡터가 행벡터이고 vM으로 변환. https://learn.microsoft.com/en-us/dotnet/api/system.numerics.matrix4x4
- NiflySharp가 사용하는 nifxml Matrix33 필드 순서와 설명: https://github.com/niftools/nifxml/blob/develop/nif.xml (Matrix33). 문서의 필드 이름/직렬화 설명만으로 실제 수학적 회전 방향을 결정하지 않았다. 위 원본 바이너리와 실제 사용자 로그의 두 행렬을 비교하여 현재 Nifly 1.1.0의 필드값을 .NET에 넘길 때의 올바른 관례를 선택했다.
- 프로젝트 패키지: `Nifly` 1.1.0 (NiflySharp) https://www.nuget.org/packages/Nifly/1.1.0. 외부 코드를 프로젝트로 복사하거나 라이브러리를 교체하지 않았다.

## 변경 범위
- `NifSpace` 공통 변환 함수. 기존 ExportTransform이 사용하던 회전 방향을 보존하고 일반 ToHead, OriginalWorld, FaceChain, ExportWorld, NifHierarchyReader에서 동일 변환 사용. 원본의 유효성 검사 및 scale->rotation->translation 순서 유지. Head 본의 행렬을 한 번만 계산하여 SkinBinding.Bind와 ToHead에 공유한다.
- ExportBindPose의 root-local 계산 정책은 유지하고 공통 변환 함수만 사용. 일반 JSlot 가져오기에서 Export 자동 검색 금지 정책 유지. 원본 정점, 모프, TRI, Sculpt, UV, 알파, DDS, 카메라 계산 변경 없음.
- NIF 스켈레톤 읽기에서 같은 회전 관례 적용. HKX/XML/JSON 파싱·타임라인·모션 데이터는 변경하지 않았다. NIF 스켈레톤의 기존 잘못된 방향이 바뀔 수 있으므로 회전된 스켈레톤/고개 회전 실환경 검증 필요.
- 두 스튜디오 저장 로그에 `Shared bind closure` 진단 추가: 고유 Head/Spine2를 가진 얼굴과 비교 가능한 부품의 상대 변환 비교. 임의 이동, 부품 차단, 합격 선언을 하지 않음. 커스텀 모드의 실제 다른 바인드 포즈도 가능하다. 해당 본이 없는 안구 등에는 비교를 강제하지 않는다.
- 이전 `Head bind convention comparison`을 유지하고 공유 NIF 행렬 여부 표시. 동일 행렬은 회전 관례 통일의 증거일 뿐 스키닝 및 게임 화면 합격을 뜻하지 않는다.
- HairPositioner 계산 자체는 변경하지 않는다. 기존 두 프레임 검증은 계속 유지하며 동일한 Head 행렬을 가진 정상 원본 부품에서 잘못된 관례 차이로 보류될 가능성을 줄인다. 기존 프로필의 resource fingerprint가 바뀐 경우 기존 R4.1 보류/수동 확인 규칙을 적용한다. 원본 저장 설정은 지우지 않는다.

## 회귀 검사 소스 (실행하지 않음)
- `--shared-preview-regression <workspace>`: 90도 회전 방향, 이동/크기, 비가환 회전 계층, singular/scale 검증, NIF 노드/shape 로드 후 두 소비자 비교를 추가했다.
- `--amb-nif-audit <amb.nif>`: 기존 원본 정점·UV·토폴로지 해시 외에 다섯 부품의 첫 정점에 대한 독립적인 head-local 기대값, ToHead/SkinBinding.Bind 동일성, Head->Spine2 일치 검사를 추가했다. R4.3에서는 원본 좌표 해시가 같아도 변환 후 좌표 검사를 통과할 수 없도록 설계했다. 실제 amb.nif 파일은 ZIP에 재배포하지 않는다.
- `--amb-gpu-audit <amb.nif> <Skyrim Data> <output>`: 기존 GPU 버퍼 및 이미지 검사에 앞서 강화된 NIF 검사를 사용한다. 사용자 실환경에서는 두 Studio에서 amb.nif 직접 열기, amb.jslot, 다른 남녀 HPH/Erin/UBE, HairPositioner 비중립 프리셋, Dance Studio 회전된 NIF 스켈레톤/HKX를 확인할 필요가 있다.

## 한계 및 남은 위험
- 좌표 변환 결함은 실제 바이너리로 특정했다. 수정 소스의 컴파일 및 실환경에서 눈 쏠림과 두피 교차 해소는 미확인. 전체 정점별 JSlot 재구성 정밀도/게임 이미지 비교도 미완료.
- 멀티 본 스키닝 적용 경로와 ExportPreviewBind 사용 조건은 R4.3 상태 그대로이다. 일반 NIF에도 보조 ExportPreviewBind가 생성되는 경우 DanceRenderScene의 custom-rig 다중 본 skinning 분기가 제한될 수 있다. 이를 이번에 무조건 활성화하면 SMP/미매핑 본 등의 기존 정상 부품이 제외될 위험이 있으므로 분리 검증 필요. Facial Studio의 강체 미리보기, cross-NIF fallback 및 Export root-local 정책에도 기존 한계가 있다.
- LE 변환, 회전된 NIF 스켈레톤, 특수 종족의 비정상적인 본 변환 및 R4.3의 알파/깊이 처리 실환경 회귀 검증은 별도 필요. 정확한 최초 회귀 버전은 미확정.
- DEVELOPMENT_POLICY.md에 따라 빌드·컴파일·프로그램/회귀 검사 실행은 하지 않음. 외부 문서 조사, 원본 바이너리 수치 분석, 정적 소스 검토 및 ZIP 검증만 수행.

새 진단 식별자 `shared-head-fidelity-r4.4`.

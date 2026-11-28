# RaceMenu 얼굴 구성 호환성 검증

기준 소스는 `Studio-Shared-Resource-Compatibility-Source.zip`이다. Facial Studio 0.6.22와 Dance Studio 0.6.2가 같은 FaceAssets 어셈블리를 사용한다.

## 3·4·5차 재현 상태

| 사례 | 확인한 사실 | 재현 상태 |
| --- | --- | --- |
| 3차 눈동자 | `EyesFemaleV2`가 로드되고 기본 TRI 모프 4건이 적용됐다. 당시 코드는 RaceMenu 노드 변환을 건너뛰었고, Export Head 자동 검사도 한도에 도달했다. | 실제 프리셋, 눈 NIF 및 게임 세션의 변환이 없어서 쏠림의 직접 원인은 미확정이다. 합성 파일에서 선택한 눈의 상대 좌표만 변하는 것으로 변환 경로를 검증했다. |
| 3차 눈썹 | `FemaleHeadBrows`와 해당 재질이 로드되고 기본 TRI 모프 9건이 적용됐다. 전체 Sculpt 적용은 4,696개 정점이었다. | 정확한 눈썹 NIF와 프리셋이 없어서 알파·깊이·위치 중 어느 요인이 실제 누락을 일으켰는지는 미확정이다. 기존 노드/에린 외형, 눈썹과 속눈썹의 DDS·가시성, 독립 눈썹 변환 경로를 각각 검사했다. |
| 4차 가림 | Export Head에서 5개 부품의 형상을 적용했다. 별도로 표시된 `VirtualHairCollision/VirtualHead.nif`에는 Diffuse 누락 경고가 있었다. | 해당 NIF와 일치하는 SHA-256 원본은 확보하지 못했다. 동일한 증상을 로컬 충돌 메시로 재현했다. |
| 5차 가림 | 다른 Export Head에서 6개 부품의 형상을 적용했다. 4차와 **같은 SHA-256**의 충돌 경로와 Diffuse 경고가 있었다. | 5차 원본 프리셋에서도 동일한 결과가 나오는지는 미검증이다. |

로컬 **Ashe - Crystal Heart**의 비교용 `VirtualHead`는 `BSDynamicTriShape`, `NiSkinInstance`, `NiSkinData`, `NiSkinPartition`으로 구성되고 렌더링 셰이더가 없다. 해당 모드의 HDT XML에도 `VirtualHead`를 이름으로 사용하는 `per-triangle-shape` 선언이 있다. 이 NIF와 노드 얼굴을 함께 그리고 카메라를 고정한 분리 시험에서, 충돌 형상을 켜면 기존 얼굴 화면의 **18,785픽셀** 앞에 새로운 깊이값이 기록됐고 끄면 눈과 얼굴이 드러났다. 4·5차 파일은 로그에 같은 `808C0FF8…` 해시로 기록되며 비교용 NIF의 해시는 `C48D777D…`이다.

## 구성과 표시 규칙

- **가시성** — NIF의 application-cull 플래그를 해석한다. 스킨 데이터가 있고 렌더링 셰이더와 알파 속성이 없는 메시 중 전용 충돌 리소스 경로나 연결된 SMP XML의 충돌 도형 선언으로 역할을 확인한 것만 기본 미리보기에서 제외한다. 메시, HeadPart 식별자, TRI 및 출처는 보존한다. 관련 메시를 숨긴 상태의 기본 텍스처 통계는 표시 부품만 집계한다.
- **노드 변환** — `transforms`의 3인칭 항목, 실제 노드명, 이동 키 31, 행렬 회전 키 32, 곱셈 스케일 키 30을 해석한다. RaceMenu의 열벡터 로컬 `base * override`는 .NET의 행벡터에서 `override * base`다. 적용된 기준 변환은 NIF 메시 로컬 좌표에 대한 보정으로 저장하며, 머리 기준 변환과 OpenGL 좌표 변환은 이후 한 번씩 적용한다. 부모 체인은 머리 쪽으로 제한한다. 단일 본 전 가중치가 검증된 메시의 보정은 모델→본 바인드를 사용한다. 표정 TRI는 원래 순서의 정점에 적용된다.
- **Export Head** — 표시 대상 Shape를 부품명/EditorID, 정점 수, 인덱스, UV, 얼굴 재질이 일치하는 일대일 대응으로 검사한다. 두 부품이 같은 Export Shape를 공유할 경우 적용하지 않는다. 확인된 Export 좌표는 머리 기준 프레임으로 옮기고, 해당 부품의 평가 형상으로 교체한다. 일치 부품에는 저장된 노드 변환이나 Sculpt를 다시 더하지 않는다. Export에 없는 부품은 자체 변환과 TRI를 유지한다.
- **후보 검색** — 기존 확인 경로의 프리셋·환경·파일 해시를 먼저 검증하고, 같은 이름의 파일을 각 CharGen 경로에서 직접 조회한 뒤 주변 파일을 검사한다. 이름은 탐색 순서에만 영향을 준다. 자동 동일성은 비교 가능한 표시 부품 전체에서 확인한다. 검사 한도를 넘기면 선택 창에서 별도 NIF를 찾아볼 수 있다.
- **재질** — 지원되는 입력은 Diffuse 0, Normal 1, FaceGen Detail 3, FaceGen Tint 6, Specular 7이다. 연결에 성공한 `faceTextures` 항목은 주 얼굴에 적용하며, HeadPart TXST와 NIF가 기본값이다. 확인된 Export FaceTint가 있으면 그 슬롯을 우선한다. 외부 FaceTint를 쓰는 얼굴에는 `tintInfo`를 별도로 합성하지 않는다. 가림 진단과 별개로, 블렌딩 메시의 표시 순서는 첫 정점 대신 메시 중심을 사용하고 일괄 깊이 오프셋을 제거했다. 불투명·알파 테스트 부품은 깊이를 쓰고, 블렌딩 부품은 깊이 검사를 유지하며 깊이를 쓰지 않는다.
- **상세 진단** — Facial Studio의 고급 기능에서 부품 단독 표시, 표시 전환, 와이어프레임, 머리 좌표축 및 실제 깊이 버퍼 PNG를 확인할 수 있다. 정점 해시, 머리 기준 경계·행렬, DDS, 알파, TRI 정보도 확인할 수 있다.

## 검증과 남은 범위

- 두 앱 Windows x64 Release와 설치 ZIP의 EXE를 검사했다. 두 앱의 FaceAssets DLL은 동일하며 CET 호환 플래그 해제 설정을 유지했다.
- 얼굴 구성 11건, 기존 얼굴 가져오기 58건, NIF/DDS/등록 슬라이더 42건을 실행했다. 독립적인 눈·눈썹 변환과 재질 범위, Export Head로 교체했을 때의 이중 변형 방지, 후보 한도·기존 경로 재사용, 충돌 메시의 깊이 가림을 포함한다.
- RTX 2060의 OpenGL 3.3에서 노드 5개 부품 및 에린 21개 부품을 렌더링했다. 기준 형상 해시는 각각 `F343D112…`, `3ADD27B1…`로 이전 검사와 같았다. MFG/MFEE 정점 변화, 수동 TRI, 틴트, 클립 재생, 부품 복구를 검사했다.
- Dance Studio에서 Intergalactia 프로젝트의 무대·카메라 OpenGL, 얼굴 스키닝, 24프레임 탐색, 하드웨어 오디오 시계를 확인했다. 편집·저장·내보내기 검사 88건을 통과했다.
- 1인칭 변환, 여러 키의 순서에 의존하는 회전·스케일, 비곱셈 스케일, 복합 스키닝의 런타임 노드 변환, 액터 셰이더/스킨 오버라이드는 남아 있다. 정확한 배우 상태나 원본 모델 기준을 확인할 수 없는 런타임 변환은 적용 대상에 넣지 않는다. 신체 모프와 액터 상태에 따른 최종 표정 애니메이션, 스카이림 환경 반사는 별도 범위다.
- **미검증** — 테스터 원본 3·4·5차 프리셋의 수정 후 결과, MO2/USVFS 직접 실행, Skyrim과의 동일 화면 비교. 이번 검증은 로컬 설치 리소스와 격리된 시험 복제본으로 수행했다.

기술 근거는 [RaceMenu 프리셋 구현](https://github.com/expired6978/SKSE64Plugins/blob/master/skee64/PresetInterface.cpp), [RaceMenu 노드 변환 구현](https://github.com/expired6978/SKSE64Plugins/blob/master/skee64/NiTransformInterface.cpp), [FSMP 충돌 도형 파서](https://github.com/DaymareOn/hdtSMP64/blob/dev/src/hdtSkyrimSystem.cpp), [NIF 형식 정의](https://github.com/niftools/nifxml/blob/develop/nif.xml)를 참고했다.

## 변경 파일

- 공유 장면 및 가져오기 — `face_assets/AutomaticFaceImport.cs`, `ExportedFace.cs`, `FacePartDiagnostics.cs`, `FaceScene.cs`, `FaceTint.cs`, `FaceVisibility.cs`, `ImportOverview.cs`, `RaceMenuFaceTextures.cs`, `RaceMenuImport.cs`, `RaceMenuNodeTransforms.cs`
- Facial Studio 및 공유 OpenGL — `facial_studio/App/FacePreview.cs`, `FacePreviewDiagnostics.cs`, `FacePreviewImport.cs`, `Locales/en.json`, `NifPickerDialog.cs`, `OpenGl/FaceRenderer.cs`, `OpenGl/FaceSurface.cs`, `OpenGl/Gl.cs`
- Dance Studio — `editor/DanceRenderScene.cs`, `editor/MainWindow.FaceImport.cs`
- 검증 — `verification/face-import/FaceAssemblyChecks.cs`, `verification/face-import/Program.cs`

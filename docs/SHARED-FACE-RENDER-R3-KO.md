# 공유 얼굴 렌더링 R3 — 두 프리셋 진단 대응

기준: `LDA-R-Fixed-List-Free-Camera-Shared-Face-R2-Source.zip`. LDA:R 런타임, 카메라/곡 선택, Dance Studio 타임라인, 기존 종족 사전 선택·저장/복원 및 텍스처 누적 예산 제거를 유지한다. 제품 버전 번호는 변경하지 않으며 진단 로그에 `Face pipeline: shared-face-render-r3`를 기록한다.

## 적용 내용

- `PreviewMaterial`: Type 16의 일반 Environment Mapping(0x80)과 전용 Eye Environment Mapping(0x20000)을 독립적으로 해석한다. ELLE 로그 0x86400383의 일반 환경 반사 경로를 활성화한다. 전용 EyeData는 전용 플래그일 때만 사용한다. Type 16의 원본 EyeCubemapScale(0 포함)을 보존한다. Type 1의 기존 반사 강도 근사는 변경하지 않았다. 잘못된 활성 환경 큐브 DDS 교체를 거부하고 이전 입력을 보존한다.
- `PreviewOrdering` / `FaceRenderer` / GLSL: 동일한 원본 정점·인덱스·UV, 동일한 알파 입력 DDS, 호환되는 알파 비교·블렌드/컬링·불투명 코어의 높은 threshold, 실제 프레임 위치·모델 변환 일치, GPU 텍스처 ID 일치가 확인된 두 헤어 레이어만 상호 보완적으로 합성한다. 다른 레이어를 강제로 합치지 않는다. 일반 반투명 헤어·속눈썹은 메시 안의 삼각형을 뷰 깊이 순서로 안정 정렬(원본 인덱스 유지, 포즈/정렬축 캐시)한다. No Sorter는 authored triangle order 유지; 전체 부품 간 정렬은 여전히 근사다. 실제 원본 알파 경계의 부동소수점 비교 오차도 보정한다.
- `GeometryAudit` / `FaceScene`: 각 NIF에 자기 head bind가 있으면 우선 사용하고, 직접 bind가 없는 형상에 대해 같은 NIF에서 추론한 frame을 다른 파일의 전역 fallback보다 우선한다. 검증되지 않은 cross-NIF fallback을 명시한다. 원본 NIF → 종족 → weight → default → custom → Sculpt의 로컬/부착 좌표 bounds, 변경 정점 수, 최대 delta와 인덱스, Sculpt host별 적용 수를 기록한다. 최종 head-space에서 눈/속눈썹/눈썹의 원본/neutral 영역 이탈을 비교한다. 비유한 neutral geometry는 가져오기를 거부하며, 비유한 재생 중 표정은 해당 부품의 neutral로 되돌린다. 유한한 이상 좌표(의도적으로 숨긴 정점일 수 있음)는 원본 없이 임의 삭제/클램프하지 않는다.
- `PreviewPartRoles` / `ImportOverview`: 눈, 속눈썹, 눈썹, 헤어, 물리/숨김 보조 메시를 진단 목적으로 구분한다. HDPT 레코드 소유권은 변경하지 않는다. 확인된 비가시 보조 메시에는 자동 TRI를 요구하지 않으며 진단용 메시 자체는 유지한다. 정적 헤어의 TRI 부재를 얼굴 표정 실패로 해석하지 않는다.
- BodyChange 등 NIF→TXST→MODS→RaceMenu 명시 입력 우선순위를 보존하고, 실제 덮어쓴 경로와 실패 시 보존 여부, 각 슬롯의 마지막 프리셋 origin을 기록한다. 원본 JSlot과 런타임 BodyChange 상태가 없으므로 전용 피부 파일을 강제로 우선하는 동작은 적용하지 않았다.
- GPU 진단: 입력별 uploaded / inactive / missing/rejected/blocked를 구분하여 집계한다. UI의 기존 텍스처 개수는 기본 DDS 연결 수임을 표시한다. 피부 노멀/조명은 모델 공간·탄젠트 공간 경로와 원본 노멀/기하 노멀 사용 여부를 기록하고, 잘못된 정규화에 대한 GLSL fallback을 추가한다. 게임과 동일한 피부 셰이딩을 보장하지 않는다.

## 검사 및 한계

`python verification/face-import/check_glsl_linux.py`를 Mesa llvmpipe OpenGL 4.5에서 실제 실행했다. Vertex/Fragment 컴파일, 링크, Slot 2 활성화, 일반 Eye 큐브/마스크/반사 강도, 60/180 알파 경계, 깊이 기록/블렌딩을 사용하는 두 패스 픽셀 검사가 통과했다. 합성 리소스로 테스트했으며 실제 스카이림 DDS, RTX 드라이버, WPF 앱 호출 경로는 테스트하지 않았다.

`verification/face-import/SharedPreviewRegression.cs`에 ELLE 플래그, 두 레이어 판정, 삼각형 순서 및 원본 유지, 좌표 단계/비유한 데이터, 눈/속눈썹 구분 회귀 검사 추가. Windows .NET SDK가 없는 환경이므로 C# 컴파일과 이 검사 실행은 미실시. 기존 EyeMaterialChecks의 dependency diagnostics 기대 문구도 갱신했다.

## Windows 재현 순서

1. `dotnet build facial_studio/App/FacialStudio.csproj -c Release`
2. `dotnet build editor/DanceStudio.csproj -c Release` (기존 외부 DLL 등 필수 빌드 입력 유지)
3. `dotnet run --project verification/face-import/FaceImportChecks.csproj -c Release -- --shared-preview-regression <임시 경로>` — 실제 지원 CLI 옵션은 Program.cs를 참고한다.
4. 두 실행 파일의 전체 빌드 배포 폴더를 교체한 뒤 동일 MO2 프로필에서 두 프리셋을 올바른 종족으로 불러온다. 종족 확인창 및 R3 식별문구, Geometry stage/Attachment bounds, 슬롯 4/5와 reflection mode/scale, GPU 입력 상태, hair core candidate를 확인한다.
5. 원본 NIF/TRI 및 동일 인게임 화면으로 -98.94458의 출처와 시각적 차이를 비교한다. 57k+ 삼각형 헤어의 회전/표정 타임라인 및 Dance Studio 재생 시 CPU 성능, 프리셋 연속 가져오기 및 취소 등도 확인한다. 정렬은 메시 내부 근사이며 모든 교차 투명도를 완벽히 해결하는 OIT는 구현하지 않았다. SMP 물리 시뮬레이션, 런타임 눈동자/턱 본 회전은 범위 밖이다.

참고: NifTools SkyrimShaderPropertyFlags1 (https://www.niftools.org/nifxml/SkyrimShaderPropertyFlags1.html), Khronos Transparency Sorting (https://wikis.khronos.org/opengl/Transparency_Sorting), Depth Test (https://wikis.khronos.org/opengl/Depth_Test). 구현은 기존 프로젝트의 코드에 맞춘 자체 수정이며 외부 코드를 추가하지 않았다.

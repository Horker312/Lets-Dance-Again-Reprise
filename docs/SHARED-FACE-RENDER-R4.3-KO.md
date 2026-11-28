# 공유 얼굴 렌더러 R4.3 안정화

기준: LDA-R-Fixed-List-Free-Camera-Shared-Face-R4.2-Source.zip. 정상 렌더링이 보고된 과거 빌드의 정확한 소스 및 비교 자료는 확정되지 않았다. 전체 회귀 원인을 확정했다고 주장하지 않는다.

## 변경
- 깊이를 기록하는 일반 straight-alpha source-over 재질에서 coverage=0인 프래그먼트가 색상 기여 없이 깊이만 기록하는 것을 방지한다. 양의 작은 alpha는 유지한다. 다른 블렌드 모드 및 기존 Alpha Test/No Sorter/이중 헤어 규칙은 유지한다. Skyrim의 모든 투명 깊이 처리와 동일하다고 입증된 것은 아닌 미리보기 정책이다.
- No Sorter 플래그가 있는 반투명 부품은 기존 입력 순서의 앵커로 유지하고 그 사이의 일반 부품만 깊이 순서로 안정 정렬한다. 게임의 전체 패스 순서나 교차하는 반투명 메시의 정답을 보장하지 않는다.
- 정렬 배열과 정점별 깊이 배열, 위치/법선 업로드 배열 재사용. 원본 정점 및 인덱스는 변경하지 않는다. 추가 작업 배열은 장면 수명 동안 유지되므로 메모리와 FPS 측정이 필요하다.
- RGB/alpha 플래그를 반영한 정점 스트림을 공통 함수로 분리하고 SHA256 기록. 검증 전용 GL readback으로 정점/UV/RGBA/인덱스 버퍼와 CPU 페이로드를 비교한다. 일상 재생 중 readback 하지 않는다.
- 좌우 X 영역의 중립/현재 정점 중심, UV 범위 및 변위, Head bind 행렬 관례 차이, 본 가중치 누락/합계, 눈 셰이더 반사 중심(시선 피벗이 아님), 표정 TRI 이름/길이 및 현재 적용 결과를 진단한다. X 영역은 실제 해부학적 좌우/홍채 중심을 뜻하지 않는다.
- 다중 본 스키닝, 모프/Sculpt 공식, 안구 좌표계, UV 방향은 정답 근거 없이 변경하지 않는다. 두피 교차도 실제 원인 확인 전 강제 보정하지 않는다. HairPositioner R4.2 수정 유지. 새 모드/전신 렌더러/일반 UI 추가 없음.

## 검증 경로 (소스 작성, 실행하지 않음)
- `dotnet run --project verification/face-import/FaceImportChecks.csproj -- --amb-nif-audit <amb.nif>` : 독립 추출 기준 해시(정점/UV/방향 보존 토폴로지) 대조.
- `dotnet run --project verification/face-import/FaceImportChecks.csproj -- --amb-gpu-audit <amb.nif> <Skyrim Data> <output>` : 직접 NIF 로드, 정면/45도 재질·Diffuse·기하학·UV·alpha 이미지, 격리된 안구 이미지와 실제 GL 버퍼 대조. 리소스가 MO2 가상 Data에 있다면 해당 환경에서 실행해야 한다. GPU 전달 일치가 실제 게임과의 외형 일치를 뜻하지는 않는다.
- `--shared-preview-regression <workspace>` 기존 검사에 깊이 정책, No Sorter 앵커, UV/RGBA 전달, 정렬 재사용/카메라 방향 반전 검사 추가.
- `verification/face-import/check_glsl_linux.py`에 0/양의 alpha 깊이 및 검사 모드 테스트 추가. 실행하지 않음.

## 남은 위험/완료 조건
원본 NIF→실제 Nifly 파서→GPU readback 및 Skyrim 기준 화면을 비교해야 눈 쏠림의 원인을 특정할 수 있다. TRI는 직접 NIF의 중립 증상과 분리하여 검증한다. 반투명 부분의 깊이 기록, No Sorter 근사 순서, 다중 본 스키닝, 헤어 실제 교차, 복잡한 장면의 성능은 미검증. 빌드/컴파일/실행/회귀 테스트 실행은 DEVELOPMENT_POLICY.md에 따라 수행하지 않음. ZIP 및 원본 바이트 비교만 수행한다. 새 로그 식별자: shared-head-fidelity-r4.3.

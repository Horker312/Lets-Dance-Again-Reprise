# 공유 얼굴 렌더링 R4.2 — 기본 재현 정확성 우선

기준: LDA-R-Fixed-List-Free-Camera-Shared-Face-R4.1-Source.zip. 신규 호환 기능보다 직접 NIF와 JSlot의 공통 렌더링 오류를 우선한다. 일반 JSlot 자동 Export 검색/연결 금지, 원본 보존, 머리 범위와 타임라인/런타임 기존 정책 유지.

## 실제 입력 근거
- 사용자 amb.nif SHA256 `80bee2fd398e39028e35926ffcf7ce7c9a6362f9256e78892a5dacefafa2ea7d`. 독립 바이너리 판독: 5 BSDynamicTriShape, 4,448 정점, 8,266 삼각형. 실제 Export Shape 이름은 MaleMouthHumanoidDefault, 00KLH_MaleHeadNord, HairMaleRedguard2, MaleEyesHumanOcean, 00KLH_BrowsMaleHumanoid01. JSlot 원본 NIF Shape 이름과 다르다.
- 눈 shader type 1, flags 0x82400383 / 0x02008191, alpha flags 0x10ED, material alpha 1.129999876. 헤어 type 6, 0x8E44030B / 0x000081A1, alpha 0x12ED/0, UV scale (8,8). 눈썹 0x8E440303 / 0x00008180, alpha 0x10ED. 눈/헤어는 ZBuffer test/write 모두 켜짐, 눈썹은 test만 켜짐. 이전 렌더러는 반투명 전부 write OFF. 안구와 눈썹 triangle sorting 미포함, 직접 NIF의 MaleEyesHumanOcean 역할 미식별, NIF alpha 조기 clamp 확인.
- 실제 안구 UV는 [0,1] 밖 좌표를 포함한다. amb의 UV clamp mode=3 (두 축 반복); 기존 GL repeat 유지. UV scale/offset 전달 자체는 기존 구현에 존재한다. 원본 UV, topology, skin bind, morph/Sculpt 수식은 변경하지 않는다. 독립 raw float32/UV/canonical oriented triangle 해시 기준을 검사 소스에 추가했으나 실제 Nifly 1.1.0 로더와 비교 실행하지 않았다.
- 사용자의 직접 NIF 로딩에서도 증상 재현: JSlot 모프 파싱만으로는 공통 증상을 설명할 수 없음. 기존 외곽 좌표 비교는 정점/UV 일대일 일치나 시선의 증거가 아니다. 정확한 눈 쏠림/헤어 가림의 원인은 아직 확정되지 않았다.

## 수정
- P0: BSLightingShaderProperty에서 원본 ZBuffer test/write 식별, 부품별 GL 상태 반영 및 프레임 끝 복원. 테스트 비활성+쓰기 활성은 GL_ALWAYS. shader 정보 없는 합성 부품은 기존 정책. alpha-test threshold 및 원본 blend factors 유지. No Sorter의 삼각형 순서 보존, 부품 간 순서 근사는 유지. 일반 눈/눈썹 정렬 추가. 기존 이중 헤어의 보완적 alpha 범위는 두 부품 test와 core write 확인에 한해 유지. 깊이 기록이 켜진 알파 블렌딩에서는 투명 픽셀의 가림 가능성도 실환경 확인 필요; 자의적인 새 alpha test는 만들지 않음.
- P0: 독립 NIF 일반 안구 역할 (EyesMale/EyesFemale/MaleEyes/FemaleEyes 접두사 + type 1) 보완. HDPT 소유권 변경 없음. 원본 alpha >1 보존하고 최종 coverage에서 clamp. 부동소수점 범위 검증 유지. 헤드 전용 orbit 카메라의 near/far를 보수적으로 형상 범위에서 계산 (좌표축 표시 시 기존 설정); Dance Studio world/stage 카메라 변경 없음. 깊이 버퍼 형식은 그대로.
- P0/P1: 동적 정점 fallback 진단, 정점/UV/인덱스/색상/법선 해시, 눈 X축 분할 좌표 및 UV 범위 (시선 추정 아님), 실제 깊이 상태/UV scale/vertex alpha 로그. 기존 Facial Studio 고급 부품 검사에 최종 재질/Diffuse/순수 형상/UV/알파 모드 추가, 원본 버퍼와 파일 수정 없음. 기존 wireframe/부품 격리/깊이 저장 유지. 모드 종료/새 장면에서 초기화. Dance Studio는 동일 렌더러를 사용하지만 새 검사 UI는 Facial Studio만 제공.
- P1: cube DDS의 실패 조건 상세화; DDSD_DEPTH 없는 예약 depth 값 허용, 실제 volume 및 불완전 큐브 거부. 기존 BC 압축 경로 유지, legacy RGB(A) 16/24/32 및 DX10 32비트 일부 raw cube 지원 (각 face 2D decoder 재사용), 정확한 payload/face/mip/장치 한계 유지. 실제 EyeCubeMap.dds 미제공 (amb.dds는 얼굴 tint)이므로 해당 파일의 실패 원인 및 해결은 미확정.
- P1: HPOS_pivot 및 HPOS_B_pivot 등 suffix 대소문자 호환, alias 중복 충돌 검증 유지. amb HPOS는 기본값으로 이 변경이 현 증상을 해결하지는 않음. 기본/커스텀 모프 적용 횟수 분리, 적용 이름과 계수 진단, 기존 MorphsApplied 총합 API 유지.

## 검사 소스와 제한
- `RenderFidelityChecks.cs`: 원본 플래그 사례, standalone 역할, NoSorter, 독립 깊이 상태, 합성 fallback, head clip, HPOS alias 충돌, raw cube 6면/mip/channel/reserved depth/volume/truncation 검사. `--shared-preview-regression`에 연결.
- `--amb-nif-audit <amb.nif>`: 정확한 원본 해시 확인 후 raw 기준 정점/UV/방향 보존 topology 해시와 production loader 비교. 파일은 배포 ZIP에 포함하지 않음. `--preset-compare` 기존 Export 대조 경로도 유지.
- 실제 Windows C#/GLSL 빌드, 회귀 검사 실행, GPU/Skyrim 실행은 개발 방침에 따라 하지 않았다. 원본 재질의 완전한 게임 패스 순서, 겹치는 투명 삼각형, 얼굴/헤어의 실제 기하학적 교차, 다중 본 스키닝, 전체 UV clamp mode, EyeCubeMap의 원본 형식, 눈 쏠림 해결은 미검증. 자동 중앙 정렬, 임의 위치 보정, 모프 변경은 하지 않는다.

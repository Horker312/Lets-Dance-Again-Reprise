# Facial Studio 0.6.22 기반 — 종족 선택·텍스처 제한 제거·Slot 2

이 패키지는 사용자가 제공한 최신 Studio 통합 소스의 수정본이다. 실행 파일 배포 또는 Windows 실환경 검증 완료를 뜻하지 않는다.

## 변경 사항

- 유효한 RACE 레코드의 DATA 오프셋 0x20, Playable bit 0을 읽어 자동 추정 후보에서 비플레이어/확인 불가 종족을 제외한다. 기존 변환 종족 우선순위 정책은 플레이 가능한 후보에 대해 적용한다. 이름에 의존하는 블랙리스트가 아니다. 일반 플레이 가능 후보가 없으면 NPC 종족을 자동 선택하지 않는다.
- Facial Studio의 얼굴 미리보기에서 `종족 선택` 버튼으로 자동/플레이 가능 종족을 선택할 수 있다. HeadPart의 선언된 호환성은 목록에 표시한다. 명시적으로 선택한 stable FormID를 사용하는 새 평가를 수행하고, 기존 수동 DDS/TRI 연결을 재검증한다. `.facepreview.json`에 선택을 저장한다. 기존 프리셋 원본을 변경하지 않는다. Export Head가 연결된 장면은 사용자가 확인한 경우에만 원본 모프 평가로 변경한다. Dance Studio의 별도 종족 선택 UI는 이 변경에 포함하지 않았다. 후속 작업은 [DANCE-STUDIO-RACE-PICKER-KO.md](DANCE-STUDIO-RACE-PICKER-KO.md)를 참조한다.
- 공유 OpenGL 렌더러의 512 MiB 누적 정책, 얼굴 diffuse 누적 정책, DDS의 가용 메모리 절반 정책, Tint/Overlay/Erin ExtraTint의 픽셀 정책, DDS BSA 추출의 메모리 비율 정책을 제거했다. 생산 코드에서 DDS 디코더에 누적 바이트 제한을 전달하지 않는다. 원본 해상도를 정책에 따라 축소하지 않는다. 원본 파일/배열 범위/포맷 및 실제 GPU 장치 최대 텍스처 크기와 OpenGL 오류 처리는 남긴다. 실제 메모리 할당 실패 가능성은 남는다. DDS 이외의 파일 방어 정책은 의도적으로 유지했다.
- RaceMenu faceTextures와 NiOverride의 0~7 인덱스를 허용하고, NIF 보조 텍스처 로딩에도 Slot 2를 추가했다. TXST와 NIF의 역할별 변환을 유지/확장했다. FaceGen의 Slot 2를 subsurface tint용 GPU 텍스처로 연결했다. 기존 눈 cubemap/mask 경로를 유지했고 환경 재질, 높이, glow/backlight의 미리보기 분기를 확장했다. 모든 Skyrim 셰이더 기능의 정확한 재현은 아니다. 재질에서 사용하지 않는 입력은 보존하고 GPU 비활성 상태를 표시한다. 일반 환경 반사 강도, 높이, glow, subsurface 및 backlight 조명은 근사 구현이다.
- 의도적으로 누락된 HeadPart 플러그인에 대한 기존 진단 및 임의 기본 부품 비대체 정책은 그대로 유지했다.

## 검증 범위

- Linux Mesa 25.0.7 llvmpipe OpenGL 4.5 core에서 실제 GLSL 330 vertex/fragment 컴파일 및 링크 성공. Slot 2 사용 안 함 RGBA (184,157,136,255), 검은 마스크 사용 (184,157,136,255), 흰 마스크 사용 (188,160,139,255)으로 픽셀 변화 확인. `verification/face-import/check_glsl_linux.py`로 재현 가능 (`LIBGL_ALWAYS_SOFTWARE=1 python verification/face-import/check_glsl_linux.py`). 이는 실제 Windows/NVIDIA/Skyrim 렌더링 검증과는 별개다.
- 소스 검사: RACE DATA 플래그 필터, 수동 Race 재평가/저장, CPU·GPU 텍스처 제한 제거, 원래 HeadPart 누락 정책, 장치 제한/GL 오류 유지, 슬롯 경로 연결, 로캘 JSON 파싱 확인.
- Windows 회귀 검사 코드: `PresetRacePolicyChecks.cs`, `Program.cs`, `FaceAssemblyChecks.cs`에 비플레이어 종족 제외, 명시 종족 선택 및 profile 재로드, 0~7 텍스처 연결 검증을 추가/갱신했다. 이번 환경에는 .NET SDK/WPF 및 실제 사용자 Data/MO2 환경이 없어 C# 컴파일과 회귀 검사 실행은 하지 못했다. 기존 테스트 전체 실행 결과를 보장하지 않는다.

## 실제 환경 확인

1. 같은 jslot을 MO2에서 불러온 후 BretonRace만 자동 후보인지 확인한다. 선택 UI로 자동/다른 플레이 가능 종족을 전환하고 진단 및 형상 변화를 비교한다. 원본 RaceMenu 설정과 동일한 종족을 고른다.
2. `.facepreview.json` 저장·재로드 후 명시 선택 유지 확인.
3. 이전 로그의 100개 슬라이더 실패 중 96개 후보 차이 경고가 사라지는지 확인한다. 실제 TRI/등록 정의 누락은 별도 실패로 남을 수 있다.
4. 누락 플러그인 3개와 누락 Tint 3개는 의도된 입력 상태대로 진단한다. 존재하는 SDZ21 마스크 5개가 예산 이유로 건너뛰어지지 않아야 한다. 실제 장치/포맷 오류는 별도로 기록한다.
5. Slot 2가 CPU 경로와 GPU 로그의 Subsurface tint 항목에 표시되는지 확인하고, 실제 프리셋을 사용해 슬롯 적용 전후 렌더링을 비교한다. 재질의 비활성 슬롯은 실제로 사용되는 슬롯과 구별한다.

원래 입력 ZIP의 나머지 파일 및 제품 버전 번호는 유지했다. GitHub를 수정하지 않았다.

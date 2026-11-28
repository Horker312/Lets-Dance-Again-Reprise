# 공유 머리 재현 R4

기준: LDA-R-Fixed-List-Free-Camera-Shared-Face-R3-Source.zip. Facial Studio / Dance Studio 공유 엔진만 개선하며 전신 캐릭터 렌더러, 게임 런타임, 모션·카메라·곡 편집 동작은 범위 밖이다.

## 우선순위 및 구현

- P0: HairPositioner 키 소유자 검증, 9축 변환 및 피벗, 동일 소유 HeadPart 그룹의 공통 중심, 본 공간 변환, 원본 정점 보존, Export Head 이중 적용 방지. 헤어·수염·확인된 비표준 HDPT 유형을 대상으로 하며 가발/장비의 런타임 FormID는 자동 해석하지 않는다. 모호한 소유권·본 좌표계·서로 충돌하는 저장값은 진단한다.
- P0: 전체 머리 32개 부품/20만 정점, 누적 TRI 샘플·연결 탐색 예산 등 정상 데이터의 임의 누적 제한 제거. 실제 파일 크기/포맷/인덱스, 개별 리소스 검증 및 수동 입력 UI의 일부 제한은 유지한다. 큰 리소스는 실제 메모리 및 성능에 영향을 줄 수 있다.
- P0: 안구 렌즈·그림자 메시 역할 구분, 투명 부품의 삼각형 정렬 대상 확대. 원본 알파·깊이 플래그 유지. UBE 전용 NIF의 정확한 합성/다중 본 동작은 실환경 확인 필요.
- P0: Erin 감정 메시 후보와 보조 INI 누락 진단, 사용자 가시성 선택 제공. 게임 런타임의 감정별 가시성 상태 머신을 추정해 자동 적용하지 않는다.
- P0: 남성 등록 해석의 회귀 검사 소스 추가. 남성 실제 TRI/모프 복원은 미검증.
- P1: 고유 shape/비루트 ancestor EditorID 근거로 HeadPart 소유권 그룹 확장. 모호하면 자동 매핑하지 않는다. 머리 본 하위에 있는 것으로 확인되는 커스텀 본 허용. 복합 노드 변환은 순서에 무관한 곱셈 모드 조합만 적용하며 다른 조합/NodeDestination은 진단한다. 상위 목·MUSE 스켈레톤 전체 구현은 하지 않는다.
- P1: AIX 등 재질 대상의 유일한 이름 매핑(정확 이름 우선, 없으면 대소문자 무시), 슬롯별 출처 추적, 명시적 발광 색·강도 셰이더 입력 근사 지원. 이름이 다른 메시 자동 추정이나 원본 NIF 발광 속성 전체, 오버레이 발광/재질 합성은 미구현. 머리 외 SkinOverrides를 얼굴 실패로 집계하지 않는다.
- P1: JSlot 미지원 속성, BodyMorph 소유 키/비제로값, BODYTRI 선언, 버전, Erin 부품 진단. BODYTRI는 파일 단위 선언 탐색이며 실제 머리 shape별 모프 적용은 미구현. 일반 CBBE/HIMBO/UBE/OBody/OClothe는 적용하지 않는다.
- P2: 공통 고급 머리 조절창(수치 입력, 피벗, 기본값, 시작값 복원, 확인/취소), 세션별 부품 가시성, 프리셋 해시 및 HeadPart 소유 ID 일치 시 .facepreview.json에서 머리 조절값 복원. 원본 JSlot 변경 없음. 실시간 드래그·Undo 스택·가시성 영속 저장은 미구현.
- P2: Sculpt 빈 호스트·제로 변형 경고 정리, 큰 행 처리의 주기적 취소. 실제 성능 최적화 수치는 미측정.

## 입력 분석

Emmy, Lamb, TES7, YEPP JSlot에서 HairPositioner 저장 레코드 수는 각각 0/0/31/0. TES7의 헤어 Z 이동 약 +0.03, 수염 유형 Y/Z 이동 -0.05/-0.35 및 X/Y 스케일 0.99를 확인했다. 장비 그룹은 기본값이다. Sculpt 행 수는 각각 658/6894/32080/52이며 Lamb에 빈 호스트 9개가 있다. 원본 사용자 프리셋은 배포 ZIP에 추가하지 않는다.

## 참고 자료

- https://github.com/Iwillbewarlock/HairPositioner/blob/main/src/HairOffset.cpp
- https://github.com/Iwillbewarlock/HairPositioner/blob/main/src/Pivot.cpp
- https://github.com/Iwillbewarlock/HairPositioner/blob/main/src/Positioner.cpp
- https://github.com/wugualua/HairPostionerUI/blob/main/scripts/HPUIBridge.psc

공개 저장 형식과 수학적 변환을 참고하여 C#에서 독립 구현한다. 초기 공개 원본과 UI가 사용하는 확장 버전의 모든 게임 동작이 동일하다고 가정하지 않는다. 외부 DLL/스크립트 또는 원본 코드 복사 배포를 하지 않는다.

## 검증

`verification/face-import/HeadFidelityChecks.cs` 및 남성 등록 검사 소스 추가. 정적 호출 경로/삭제 상수 참조/번역 키 및 ZIP 비교만 수행한다. 개발 방침에 따라 빌드·컴파일·실행·테스트 실행·GPU 검사 하지 않음. Skyrim/MO2 동일 프리셋 검증 필요. 새 식별 문구: `Face pipeline: shared-head-fidelity-r4`.

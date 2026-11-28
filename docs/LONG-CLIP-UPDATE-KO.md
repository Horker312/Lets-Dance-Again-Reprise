# 장시간 표정 클립 처리 개선 (Preset Reset 기준)

기준: Studio-Shared-Preset-Reset-Source(1).zip (사용자가 다시 제공한 최신 소스). 기존 프리셋 복원 및 리셋 수정 보존.

## 변경
- 게임 표정 타임라인 2→6 MiB, 개별 클립 8→24 MiB, 클립 길이 600→1800초, 클립 키/강도 곡선 점 2048→6144, 평가 구간 및 트랙 구간 4096→12288, 클립 배치 512→1536. 편집기와 런타임 상한 및 메시지 동기화.
- 기존 JSON 스키마 유지, 인게임 및 개별 클립 저장 시 compact UTF-8 스트림 직렬화, 실제 바이트 검사 후 임시 파일 교체. 선택한 재생 채널만 인게임 배치에 포함. 원본 키·음소·강도·시간·보간은 유지.
- 재생용 정렬 인덱스와 이진 탐색 적용 (Facial Studio 재생, Dance Studio 얼굴 미리보기). 일반 가변 편집 평가 경로 유지.
- 실제 활성 구간을 내보내기 사전 계산에 반영. 런타임 컴파일 시 전체 원본 JSON 및 다음 키 채널 복사 감소. 기존 런타임 이진 탐색 유지.
- 립싱크 생성기와 자동 분할은 수정하지 않음. 프로젝트 전체 32 MiB 제한, MFEE 카탈로그·단일 프리셋 제한, 시간/ID/모프 검증, UI 구조 유지.

## 검증 및 사용
최신 입력 ZIP과 15개 변경 파일의 바이트 비교, 로케일 JSON 구문 확인, C#/C++ 상한 정적 대조, 출력 ZIP 무결성 확인. 빌드/컴파일/실행/성능 측정 미실시.
Dance Studio 편집기와 인게임 SKSE DLL을 모두 재빌드하고 기존 립싱크 프로젝트를 다시 내보낼 것. Facial Studio도 공유 코드 갱신 시 재빌드. 새 패키지를 생성하여 해시 검증 유지. 기존 생성 클립은 재생성할 필요 없음.
실제 용량 감소 및 성능은 음원별 검증 필요. UI 키 마커 및 프로젝트 undo/JSON 메모리 최적화는 후속 과제.

## 변경 파일
- `editor/MainWindow.FaceImport.cs`
- `editor/MainWindow.cs`
- `editor/Resources/Locales/en.json`
- `editor/Resources/Locales/ko.json`
- `editor/lang/translation-template.json.example`
- `facial_studio/App/ClipPanel.cs`
- `facial_studio/App/Locales/en.json`
- `facial_studio/App/TransitionDialog.cs`
- `facial_studio/App/lang/translation-template.json.example`
- `facial_studio/Shared/FacialClip.cs`
- `facial_studio/Shared/FacialTimeline.cs`
- `facial_studio/Shared/MfeeCatalog.cs`
- `facial_studio/Shared/StrengthCurve.cs`
- `runtime/FacialTimeline.h`
- `runtime/plugin.cpp`

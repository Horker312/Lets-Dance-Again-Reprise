# Dance Studio — 종족 선택 UI 추가

> 이전 변경 이력: 신규 JSlot 로드 시 종족 선택 순서 및 빌드 대상은 [두 Studio 공통 사전 선택](SHARED-RACE-PREFLIGHT-KO.md) 문서가 대체한다.

기준: 사용자가 첨부한 `Studio-Facial-Race-Texture-Slot2-Fix-Source(1).zip` (Dance Studio 0.6.2 / Facial Studio 0.6.22). 앞선 종족 필터, 텍스처 제한 제거, Slot 2 셰이더 수정 및 누락 HeadPart 정책은 그대로 유지한다. 이번 변경은 Dance Studio의 종족 선택 기능을 추가하는 작업이다.

## 사용

1. Dance Studio의 얼굴 패널에서 RaceMenu `.jslot` 또는 종족 정보가 있는 `.facepreview.json`을 불러온다.
2. `종족 선택` 버튼을 누른다. 현재 평가 종족과 자동/직접 선택 상태는 얼굴 패널에 표시된다.
3. 자동 판별 또는 활성 리소스의 플레이 가능 종족을 고른다. 사용자 종족 모드도 포함된다. HeadPart 호환 미확인 항목은 경고로 표시한다.
4. 적용 시 기존 프리셋을 선택된 plugin-local FormID로 처음부터 평가한다. 기존 Export Head 기반 형상을 변경하는 경우 확인을 요청한다. 임의 Export Head 검색은 하지 않는다.
5. 고급 얼굴 설정에서 `얼굴 설정 저장`을 사용하면 선택 종족이 공통 `.facepreview.json`의 `RaceMenuSelectedRace`에 기록된다. `얼굴 설정 열기`로 복원한다. `.danceproj` 또는 원본 `.jslot`은 수정하지 않는다.

## 보존 및 동작

- 양쪽 미리보기는 기존 공유 장면을 통해 갱신된다. 현재 Dance Studio 표정 타임라인 및 프로젝트 내용은 변경하지 않는다.
- 종족 변경은 일반 프리셋 가져오기와 별개의 명시적 재연결이다. 기존 얼굴 표시 여부, 헤어 표시 상태, 텍스처 폴더와 호환성 검증을 통과한 TRI/DDS 연결을 승계하고, 재연결 불가 항목은 기존 보류 연결/진단 정책을 따른다. 수동으로 추가한 별도 NIF 메시까지 재연결하는 기능은 이번에 추가하지 않았다.
- 일반 `.jslot` 불러오기는 기존 정책대로 수동 연결을 초기화한다. Facial Studio와 동일하게 같은 프리셋을 다시 불러올 때는 명시 종족을 유지하고, 다른 프리셋에는 이전 종족을 승계하지 않는다. 자동 판별을 선택하면 override를 지운다.
- 취소 또는 가져오기 실패 시 기존 얼굴을 교체하지 않는다. 작업 중 종족 선택 버튼은 비활성화한다. 새 얼굴 리소스의 무결성을 확인한 뒤 기존 commit/rollback 경로를 사용한다. 한/영 UI 키 추가.

## 빌드·검증

이 변경은 `editor/` 및 문서에 한정하므로 직전 종족/텍스처 수정본을 이미 빌드했다면 Dance Studio만 다시 빌드하면 된다. 공유 수정본을 아직 반영하지 않았다면 두 스튜디오를 빌드한다.

`dotnet build editor/DanceStudio.csproj -c Release`

Windows 선택적 회귀 검사 소스는 `MainWindow.PreviewSmoke.cs`의 `face-race` 모드에 추가했다. 명시 종족 재평가, UI 상태, 공통 설정 저장/로드, 취소 후 이전 얼굴 유지, 자동 판별 복귀 및 기존 프로젝트 불변 검사 경로를 포함한다.

`DanceStudio.exe --smoke <project.danceproj> <output.png> face-race <preset.jslot> <Data> [plugin-local-race-id] [manual-tri-path]`

선택적 TRI는 동일 HeadPart에서 호환성이 유지되는 테스트 입력을 사용한다. 이 모드에는 기존 OpenGL 스모크 검사도 포함된다. 실제 MO2에서 종족 선택 창을 열고 BretonRace/자동 판별을 전환한 후 두 미리보기와 표정 재생을 확인할 필요가 있다.

이번 작업에서 C# 빌드, 프로그램 실행, 회귀 검사 및 Windows/MO2 실환경 검증은 수행하지 않았다. 기존 제품 버전은 변경하지 않았다. GitHub는 변경하지 않았다.

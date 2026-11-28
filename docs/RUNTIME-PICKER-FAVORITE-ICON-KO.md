# 공연 준비 UI 즐겨찾기 별 아이콘

기준: LDA-R-Compact-Performance-UI-Source.zip (런타임 0.7.7 / Dance Studio 0.6.2). 기존 간소화 UI 및 버전 유지. 이 문서는 기존 RUNTIME-PICKER-COMPACT-UI-KO.md의 즐겨찾기 +/- 표시 부분만 대체한다.

- 즐겨찾기 버튼은 문자나 폰트가 아닌 ImGui DrawList의 10개 꼭짓점으로 그린다. 미등록은 회백색 빈 별, 등록은 금색 채운 별. 버튼의 실제 높이로 크기를 정하고 기존 ImGui 버튼의 클릭, 포커스, 키보드 탐색 및 목록 클리핑을 사용한다.
- 기존 클릭/저장 로직을 유지한다. 곡 ID로 즐겨찾기를 변경하고 목록 그리기가 끝난 다음 반영한다. 춤/카메라 목록, 검색, 즐겨찾기 필터, 최근 재생 및 기존 SongPreferences.json은 유지한다. 별 클릭은 트랙 선택과 분리한다.
- 마우스를 올리면 현재 상태에 따라 즐겨찾기 등록/해제 안내를 표시한다. 한국어/영어 번역 및 내장 fallback 포함. 툴팁은 해당 API가 있는 경우에만 표시한다.
- SKSE Menu Framework 공개 API의 함수 시그니처를 확인하고 기존 GetProcAddress 방식으로 필요한 함수를 선택적으로 조회한다. 오목 다각형 채우기가 없으면 삼각형 분할을 사용한다. 그리기 함수가 부족하면 해당 행에 번역된 등록/해제 버튼을 표시하며, 행 목록 API 자체가 없는 기존 fallback에서는 등록된 곡을 [즐겨찾기]로 표시하고 선택한 곡의 등록/해제 버튼을 유지한다. 추가 폰트, 텍스처, 라이브러리나 새 필수 선행 모드는 없다.
- 공개 API 참고: https://github.com/QTR-Modding/SKSE-Menu-Framework-3-API/blob/main/SKSEMenuFramework.h (GetWindowDrawList, GetItemRectMin/Max, GetFrameHeight, AddLine, AddTriangleFilled, AddConcavePolyFilled, IsItemHovered, SetTooltipV).

## 검증 및 배포

정적 소스 검토, 번역 일치, 원본 대비 변경 범위와 ZIP 무결성 확인. 별 꼭짓점, 반지름, 회전 방향, 색상에 대한 회귀 검사 소스 추가. 기존 개발 방침에 따라 컴파일, 테스트 프로그램 실행 및 실제 Skyrim 테스트는 하지 않았다. 사용자 설치본의 DLL export 유무 및 화면 렌더링은 게임 환경에서 확인해야 한다.

DLL을 재빌드하고 `localization/runtime/ko.json` 및 `en.json`을 `Data/SKSE/Plugins/DanceStudio/Locales/`에 반영한다. 별 아이콘 자체는 DLL로 구현하며 외부 언어 파일은 툴팁 문구를 위한 것이다. 기존 저장 설정 및 ESL 교체는 이 변경에 필요하지 않다.

게임에서 빈 별/금색 별, 마우스 툴팁, 연속 클릭, 재시작 후 저장 유지, 즐겨찾기 필터 제거, 춤/카메라 탭 동일 ID 공유, 긴 목록 스크롤 및 다른 UI 배율에서 버튼 정렬을 확인할 것.

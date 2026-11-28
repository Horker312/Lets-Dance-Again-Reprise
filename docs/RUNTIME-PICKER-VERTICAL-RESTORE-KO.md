# 공연 준비 화면 세로형 복원

기준: Studio-Shared-Preset-Reset-LongClip-DragDrop-Collision-Camera-Stability-PickerUI-Source.zip.

- 공연 준비만 세로형으로 복원. 모든 창 폭에서 곡 라이브러리 → 공연 구성(춤/카메라 드롭다운) → 참가자와 액터 관리 → 스케일 보정 및 준비 순서로 표시. 상단 통합 메뉴 없음. 기존 안내, 목록 다시 검색, 취소 유지.
- 최초 창 크기 기본값 720×780(화면 작업 영역에 맞춰 제한). 기존 ImGui 저장 크기는 유지; 사용자가 크기 조절 가능.
- 스크롤 목록의 행별 별 버튼은 igBeginListBox/igEndListBox/igSelectable_Bool/igSameLine이 모두 지원될 때 사용. 별 클릭은 곡 선택을 변경하지 않고 기존 고유 ID 기반 즐겨찾기만 변경. 필터링된 목록에서 제거되는 경우 다음 프레임에 목록 재계산. 해당 API 미지원 시 기존 ListBox 또는 Combo 및 선택 곡 즐겨찾기 버튼 유지.
- 검색, 필터, 최근 재생, 정렬, 동일 곡 카메라 선택, 없음/자유시점, 사용자 설정 파일 형식, 준비 요청 검증, 액터 관리 왕복 시 선택 상태 유지. 액터 관리의 가로형 배치는 변경하지 않음.
- 별 버튼 표시 글꼴, SKSE Menu Framework 실제 export/IME 및 배치는 게임에서 확인 필요. C++ 빌드/실행 테스트 미실시. 소스 비교 및 ZIP 무결성 검사만 수행.

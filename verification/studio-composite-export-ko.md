# ORCA Export Head 진단 및 수정

두 진단 파일은 가져오기 경로가 다르다. 첫 로그의 amb는 RaceMenu 프리셋과 Export Head가 연결됐고 눈 텍스처와 MFG가 연결됐다. 기본 모프 재구성 중 CME_EyeballSize 선언은 확인되지 않았지만 해당 미리보기의 다섯 부위는 확인된 Export Head의 평가 형상을 쓴다. 두 번째 로그는 ORCA에 들어 있는 Shape를 보여주며 HeadPart ID와 TRI 연결은 비어 있다.

ORCA.nif 내부에는 렌더 셰이더가 없는 스킨 충돌 형상 세 개가 들어 있었다. 원래 별도 파일의 디렉터리와 XML 연결은 이 합본에 남지 않아 이전 분류에서 VirtualHead가 렌더링됐다. ORCA의 FaceGen 얼굴, SMP 머리에 붙은 HairTint 메시, 셰이더 없는 스킨 충돌 형상 집합을 함께 확인해 분류하도록 수정했다. 실제 모드의 원본 머리카락 두 부위는 유지한다. HairTint가 참조하는 알파 DDS를 찾지 못한 부위는 어두운 불투명 덩어리로 대신 그리지 않고 누락 경고를 표시한다.

RTX 2060 OpenGL 분리 시험에서 사용자 ORCA 파일 복사본과 동일 카메라를 사용했다. VirtualHead 하나를 다시 켰을 때 정상 얼굴 픽셀 55,857개보다 앞에 깊이값을 기록했다. 기본 표시에서 꺼지면 피부와 입의 텍스처 및 눈 메시가 드러났다. 로컬 ORCA.dds SHA-256은 5차 로그와 동일하다. 테스트 Data에서 ORCA의 커스텀 눈동자·눈썹·머리카락 DDS와 일부 TRI는 찾지 못했다. tester MO2 구성에서의 완전 복원은 미검증이다.

변경 파일은 face_assets/FaceScene.cs, FacePartDiagnostics.cs, ImportOverview.cs, facial_studio/App/OpenGl/FaceRenderer.cs와 검증 프로그램이다. 원본 ORCA 파일은 설치 ZIP에 포함하지 않았다.

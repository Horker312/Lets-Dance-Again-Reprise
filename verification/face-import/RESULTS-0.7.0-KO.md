# Facial Studio 0.7.0 · OpenGL 얼굴 미리보기

Windows x64에서 새 실행 폴더에 ZIP을 푼 뒤 `FacialStudio.exe`를 실행합니다. .NET 10 Desktop Runtime과 데스크톱 OpenGL 3.3 드라이버를 사용합니다. 미리보기에서 드래그로 회전하고 휠로 확대합니다. FOV 슬라이더는 시야각을 바꿉니다. 기존 RaceMenu·Export Head·TRI·프리셋·클립 불러오기 메뉴를 이용합니다.

## 구현과 호환성

- `face_assets/FaceScene.cs`와 `PreviewMaterial.cs`가 기준 및 변형 정점, 인덱스, UV, 노멀·탄젠트, 본 바인드 및 NIF 재질 데이터를 CPU에서 관리합니다. 기존 Sculpt, 커스텀 모프, MFG/MFEE 평가 및 편집 파일의 데이터 형식을 유지했습니다.
- `facial_studio/App/OpenGl/`은 WPF UI 안의 독립 Win32 자식 창에 WGL로 3.3 Core 컨텍스트를 엽니다. 관리 바인딩을 추가하면 필요한 기능에 비해 외부 런타임·창 호스팅 의존성이 커져, Windows용 소규모 바인딩을 선택했습니다. 얼굴 표시는 VAO/VBO/EBO와 GLSL에서 처리합니다. 모프 변경 시 해당 부위 위치·노멀 VBO만 갱신합니다. OpenGL 초기화 오류는 미리보기 상태에 표시하고 파일 편집은 유지합니다.
- `FaceSurface.cs`와 `FaceRenderer.cs`는 기존 3D Viewport를 대체합니다. WPF는 버튼·슬라이더·타임라인과 파일 대화상자에 사용합니다. Dance Studio의 별도 WPF 표시 전용 어댑터는 공유 CPU 모델에 맞춰 연결했으며 Dance Studio 배포물에는 변경을 적용하지 않았습니다.
- FaceGen 타입 4는 슬롯 6의 틴트를 사용합니다. 기본 피부 DDS가 없는 Export Head는 같은 내보내기의 `.jslot`에서 확인된 원본 HeadPart의 피부·노멀·스페큘러를 자동 조회합니다. 인덱스와 UV 대응을 검증하며 리소스가 없으면 원본 형상과 사용 가능한 부위를 표시합니다. 기존 `GameResources`가 프로필과 Loose/BSA 경로를 공급합니다.
- 노드 테스트에서 첫 제품 캡처의 헤어와 눈썹이 잘렸습니다. 이전 실험과 raw 정점·인덱스·UV는 같았지만, 공유 엔진의 회전 규약을 Export Head 바인드에 적용하면 헤어가 약 (+0.318, −0.224)만큼 옮겨졌습니다. `ExportBindPose.cs`를 통해 Hotmap의 루트 로컬 바인드 테이블과 행렬 방향을 직접 맞췄습니다. 일반 프리셋과 Dance Studio가 쓰는 기존 좌표는 그대로 사용합니다. Hair Tint의 0/255 근처 참조값에는 Hotmap 시험에서 검증했던 정적 컷아웃 기본값을 적용합니다. 실제 Hair Tint Color, 색 공간, 알파·블렌딩·스페큘러는 얼굴 재질과 분리해 처리합니다.
- 가져오기 재연결은 최초 가져오기에서 결정한 Export Head 선택을 보존합니다. 재연결에서 NIF 후보 선택창을 다시 열던 경로를 정리했습니다.

## 검증

| 항목 | 결과 |
| --- | --- |
| Windows Release 빌드, publish | PASS. .NET 10, 경고·오류 0건 |
| 이전 가져오기 회귀 검사 | PASS. 실제 에린 프리셋, 취소와 재연결, 프리셋·클립 저장/로드, BSA DDS·TRI, Loose 우선순위, 구조 불일치 및 손상 파일 처리 |
| 실제 0.6.2 프리셋 비교 | PASS. 에린 18개 부위와 형상 SHA-256 `2AE7ABECA6C4D2332D9BE26DF6CADD92D2BE92B172D10B17A0FA66CBBFA7500A` 동일 |
| Windows GPU | PASS. RTX 2060, NVIDIA 617.42, OpenGL 3.3 Core 실제 프레임버퍼. 노드 5개·에린 21개. Hotmap과 두 파일의 정점, 인덱스, UV 해시가 부위별로 일치 |
| Hotmap과 Export Head 위치 대조 | PASS. 부위별 바인드 평행이동의 최대 차이는 노드 약 0.000008, 에린 약 0.000158 NIF 단위. 다시 찍은 노드 45도 화면에서 헤어 표시 회복. Hotmap과 미세한 헤어 알파 경계, 눈 및 조명 색은 여전히 다름 |
| 표정·애니메이션 | PASS. MFG `Aah` 0/0.358/0.715, MFEE `HeadEarsForward` 0/0.731/1.463 NIF 단위. 6회 위치/노멀 업로드, 새 토폴로지 할당 0회. 두 모프를 담은 클립 재열기 후 실제 타임라인 재생 |
| 상호작용 | PASS. GPU 표면의 Win32 드래그·휠 메시지, FOV 변경, 머리카락 토글, 실제 에린 `.jslot` 가져오기·재연결·취소 |
| 공유 라이브러리 호환 | Dance Studio Release 컴파일 PASS. 기존 설치 배포본의 의존성과 내장 스켈레톤으로 로컬 컴파일 검증 |
| 미검증 | Skyrim 인게임 조명과 시각적 일치, MO2/USVFS 주입 실행, 다른 GPU, 게임의 눈 큐브맵/동적 얼굴 합성과 실시간 본 스키닝. GPU 시험은 설치된 에린 리소스와 노드 Loose DDS 스냅샷을 사용 |

## 빌드·GPL

```powershell
dotnet build verification/face-import/FaceImportChecks.csproj -c Release -m:1
dotnet publish facial_studio/App/FacialStudio.csproj -c Release
```

Windows ZIP과 동일한 소스 ZIP을 함께 제공합니다. Hotmap GPL-3.0 제공본의 출처, 재사용 범위, 변경 이력, 기존 NuGet 의존성의 라이선스와 대응 소스 위치는 `facial_studio/Notices/HOTMAP-NOTICE.md`에 있습니다. ZIP에는 Skyrim DDS·NIF·TRI, 실험에 쓰인 사용자 프리셋이나 Hotmap Python/Qt 런타임을 포함하지 않습니다. 참고 프레임은 별도로 제공합니다.

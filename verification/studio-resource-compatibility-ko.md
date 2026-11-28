# Facial Studio 0.6.22 / Dance Studio 0.6.2 리소스 호환성 검증

`Studio-Shared-FormIdFix-Source.zip`을 기준으로 두 앱이 쓰는 FaceAssets를 수정했다. 앱 버전은 유지했다.

## NIF

- Skyrim 20.2.0.7, User 12, little-endian의 LE 스트림 83과 SE 스트림 100을 구분한다. LE 메시의 NiTriShape 계열은 Nifly의 변환을 거쳐 공통 미리보기 데이터로 전달한다. 입력 NIF에 쓰지 않는다.
- 64 MiB 파일·4,096 블록/노드 상한을 없앴다. 파일 스트림을 그대로 사용하며 블록·문자열·루트 표, 선언 크기, 일부 가변 크기 블록과 가용 메모리를 확인한다. 스켈레톤 부모 관계를 한 번 구축하고 순환·다중 부모·잘못된 참조를 검사한다. Dance Studio의 NIF 스켈레톤은 기존 signed 16-bit 본 인덱스로 표현 가능한 범위를 유지한다.
- 실제 LE 눈 NIF 20,366 B에서 메시 1개, 실제 SE 에린 Export Head 1,413,731 B에서 메시 21개를 읽었다. 로컬 Skyrim BSA의 `MouthHumanF.nif`도 표시 가능한 정점·삼각형을 생성했다.
- 합성 대형 NIF는 NiNode 5,001개와 추가 데이터 블록을 포함해 68,671,563 B였다. 스트림 99와 실제 데이터보다 큰 블록 선언은 서로 다른 오류로 거부됐다. 얼굴 미리보기의 부품·정점·스키닝 범위와 Nifly가 읽을 수 있는 블록 형식의 제약은 적용된다.

## DDS

- 비압축 24/32비트 RGB/BGR 계열과 채널 마스크 기반 16비트 RGB, 8/16비트 레거시 휘도, DXGI R8/R8G8/BGRX를 지원한다. 실제 마스크와 행 피치를 이용하고 알파가 없는 픽셀은 불투명으로 읽는다. 기존 알파 임계값과 틴트 합성은 유지했다.
- BC1/2/3/4/5/7 및 기존 RGBA/BGRA 회귀 검사를 통과했다. HDR·signed DDS와 큐브·배열·볼륨 텍스처는 제외된다.
- 파일에서 가장 큰 mip만 읽는다. 8192×8192 BGRA, 268,435,584 B 합성 DDS 디코딩에 통과했다. CPU의 가용 메모리와 배열 범위를 확인한다. OpenGL은 드라이버가 보고한 최대 크기와 밉맵 포함 GPU 예산(512 MiB)을 확인한다. RTX 2060에서 8K DDS를 얼굴에 업로드한 프레임이 텍스처를 제거한 프레임과 달라지는 것을 확인했다.
- 로컬 Skyrim BSA의 `SkinTone.dds`는 512×512, 레거시 RGB 플래그 0x40, FourCC 없음, 24비트였다. 디코딩이 성공했다. 손상된 피치·채널 마스크·잘린 텍스처는 개별 오류로 처리한다.

## RaceMenu

- 관측 가능한 활성 플러그인의 `races.ini`·`morphs.ini`를 사용한다. 읽을 파일은 등록된 경로만 사용하고, `:` 공유 경로와 성별 섹션의 Slider/Preset을 해석한다. 직접 실행에서는 HeadPart 제공자와 프리셋에 기록되어 현재 Data에서 보이는 플러그인 정보를 활용한다. 단일 파일은 마지막 유효 정의를 사용한다.
- 정확한 런타임 종족을 알 수 없는 경우 서로 충돌하는 매핑을 제외하고, 타깃 모프가 실제로 확인된 TRI에서만 적용한다. 선언으로 기준 TRI를 특정하고, 인덱스가 가리키는 면과 winding이 같으면 삼각형 저장 순서·순환 표기나 기준 좌표 차이를 허용한다. 델타 충돌은 건너뛴다. 동일한 Sculpt 호스트의 중복 적용 및 Export Head 이중 변형 방지 검사를 통과했다.
- 설치된 EFM의 원본 INI·TRI·얼굴 메시를 격리된 Data에 복제하고 합성 HDPT/프리셋을 사용했다. `EFM_Brow_Height` 적용은 기준 빌드의 정점 해시가 중립 결과와 같았던 상태에서 변경 후 1건의 모프 적용과 다른 정점 해시로 바뀌었다. 별도 합성 프리셋은 비 HeadPart 플러그인의 공유 INI에서 2건을 복원했다. 성별·동일 파일 내 중복·종족 간 충돌·누락된 확장 TRI도 검사했다.
- 현재 격리된 `amb` 환경에서 `CME_EyeballSize` 등록은 찾지 못했다. `NSK_EyelidOpen`, `dEyeL_RotInOut → dEyeL_TurnIn`의 테스터 원본과 정확한 프리셋 환경은 확보하지 못했다.

## 통합 결과

| 항목 | 결과 |
| --- | --- |
| 두 앱 Windows x64 Release publish | PASS. 설치 ZIP의 최종 EXE에서 x64 및 CET 호환 플래그 해제 확인. FaceAssets.dll은 두 ZIP에서 동일 |
| NIF/DDS/RaceMenu 호환성 | PASS 42건 |
| 얼굴 가져오기 CPU 회귀 | PASS 58건. 손상·취소·재연결, 수동 TRI, Sculpt, 프리셋·클립 및 얼굴 설정 저장/재열기 |
| ESL/FormID/HDPT | PASS 18건. 기존 독립 테스트에서 Mutagen 교차 확인 포함 |
| Facial Studio OpenGL | PASS. RTX 2060 OpenGL 3.3에서 노드 5개, 에린 21개 부품의 실제 프레임 출력. MFG/MFEE·클립·수동 TRI·틴트 및 손상된 부위의 Export Head 복구 |
| Dance Studio OpenGL / ContentTests | PASS. Intergalactia 무대·카메라·오디오 샘플 시계, 얼굴 스키닝/표정, 24개 프레임 탐색 확인. 별도 ContentTests 88건에서 드래그, 저장/불러오기, 패키지 내보내기 및 해시 검사 |
| MO2/USVFS와 Skyrim 실행 | 미검증. 실제 설치 리소스의 격리 사본과 로컬 BSA 사용. 가장 최근 문제를 보고한 테스터의 NIF/DDS/TRI 원본 및 모드 순서는 확보하지 못함 |

기술 근거는 [RaceMenu 원본 FaceMorphInterface](https://github.com/expired6978/SKSE64Plugins/blob/master/skee64/FaceMorphInterface.cpp), [NiflySharp NIF 로딩 및 변환](https://github.com/ousnius/NiflySharp/blob/master/NiflySharp/NifFile.cs), [Microsoft DDS 헤더 규격](https://learn.microsoft.com/en-us/windows/win32/direct3ddds/dds-header)을 참고했다.

## 변경 파일

- NIF/BSA/메모리: `face_assets/NifGuard.cs`, `NifHierarchyReader.cs`, `PreviewMemory.cs`, `BsaArchive.cs`, `GameResources.cs`, `AutomaticFaceImport.cs`, `GameFaceCapture.cs`.
- 메시·DDS·렌더링: `face_assets/FaceScene.cs`, `ExportBindPose.cs`, `ExportedFace.cs`, `DdsTexture.cs`, `facial_studio/App/OpenGl/FaceRenderer.cs`.
- RaceMenu: `face_assets/RaceMenuImport.cs`, `RaceMenuRegistrations.cs`, `TriFace.cs`.
- Dance Studio NIF 스켈레톤: `editor/MotionClip.cs`, `SkeletonImport.cs`.
- 검증: `verification/face-import/Program.cs`, `GpuSmoke.cs`, `ResourceCompatibility.cs`.

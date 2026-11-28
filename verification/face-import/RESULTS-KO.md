# Facial Studio 0.6.1 — RaceMenu 얼굴 가져오기

기준은 GitHub main 8154ef5eaa5201ac5e7f3575c4ff738fd561dbb5입니다.
Windows x64 .NET 10 Desktop Runtime이 필요한 배포본입니다.

## 사용 방법

1. 모드 리소스와 함께 열려면 Facial Studio를 MO2에서 실행합니다.
2. **RaceMenu 프리셋 불러오기**에서 기존 .jslot을 엽니다. 누락된 부품은 불러오기 결과에서 확인합니다.
3. 게임에서 계산된 얼굴을 보려면 RaceMenu Sculpt의 Export Head로 NIF를 저장한 다음 **게임 얼굴 가져오기**에서 그 NIF를 선택합니다. MO2의 Overwrite에도 저장될 수 있습니다.
4. 내보낸 얼굴에 표정을 적용하려면 해당 부품에 대응하는 TRI를 수동 연결합니다. 기존 .jslot 가져오기에서 대응이 확인된 내보낸 NIF를 선택하는 경로도 있습니다. 표정을 적용하지 않은 상태로 내보냈는지 확인하세요.

## 변경과 호환성

- RaceMenuImport와 JslotSchema는 빈 Sculpt 목록 및 데이터가 생략된 빈 Sculpt 항목을 허용합니다. 정점 인덱스와 델타 제한은 유지합니다.
- 얼굴 HDPT가 불명확하거나 메시를 열 수 없으면 나머지 유효한 부품을 표시합니다. 표시할 부품이 하나도 없으면 기존 미리보기를 유지합니다.
- AutomaticFaceImport의 선택적 NIF 검색·자동 선택에 실패해도 안전하게 준비된 .jslot 결과를 사용합니다.
- MorphResources는 해당 HeadPart의 expression TRI에 명시적으로 등록된 MFEE 확장이고 인덱스 구조가 일치하는 경우 기준 좌표가 달라도 연결할 수 있습니다. 기존 모프와 충돌하는 확장은 연결하지 않습니다.
- GameFaceCapture는 RaceMenu의 기존 내보내기 기능을 사용한 별도 경로입니다. NIF의 메시, 인덱스, UV 및 변환을 기존 메시에 쓰는 검사 경로로 읽고, .jslot 슬라이더나 Sculpt 델타를 다시 적용하지 않습니다.
- 선택적 .facecapture v1은 NIF 옆에 놓는 JSON입니다. Version, Source, Nif, Sha256, Neutral을 기록합니다. Source는 RaceMenuExport, Neutral은 unverified입니다. GameFaceCapture.Seal이 유효한 NIF를 확인하고 같은 폴더에서 임시 파일을 완성한 뒤 교체합니다. 직접 NIF로 가져올 때는 파일 형식·구조와 읽는 동안 해시가 바뀌지 않았는지 확인합니다.
- 중립 표정, 런타임 동적 HeadPart ID, 로드 순서, 모든 셰이더·틴트·텍스처 출처는 이 내보내기만으로 확정할 수 없습니다. 독자적인 SKSE 캡처 DLL과 자동 중립화는 구현하지 않았습니다. RaceMenu의 공개 내보내기 구현은 아래에서 확인할 수 있습니다.
  https://github.com/expired6978/SKSE64Plugins/blob/master/skee64/PapyrusCharGen.cpp

## 검증

Release 빌드와 framework-dependent publish 성공. 자동 테스트는 WPF FacePreview의 실제 가져오기 메서드로 실행했습니다. 테스트용 리소스 루트에는 로컬 저장 NIF와 합성 플러그인을 사용했습니다.

| 필수 회귀 항목 | 결과 |
|---|---|
| 1. 기존 정상 프리셋 | 기존 main과 실물 에린 프리셋의 부품 18개 및 정점·인덱스 해시 일치 |
| 2. 검증에 실패한 리소스 격리 | 합성 플러그인에서 얼굴 HDPT 누락 상태로 유효 부품 표시 확인 |
| 3. 자동 실패 후 수동 가져오기 | 실제 NIF 수동 재로딩과 확인된 TRI 대응 테스트 통과 |
| 4. 캡처 부재 또는 실패 | 캡처 없이 .jslot·표정·클립 사용, 불완전한 캡처를 거부하고 미리보기 유지 |
| 5. 커스텀 종족 부분 복원 | 합성 누락 시험 통과. 설치된 에린 파일로 커스텀 부품 18개 로딩 확인 |
| 6. 손상 파일과 이전 작업 | 손상 .jslot, 잘린 manifest, 바뀐 NIF에서 이전 얼굴 객체 유지 확인. 취소 후 재시도 통과 |
| 7. 검증으로 인한 정상 파일 거부 | 기존 정상 에린 프리셋 유지. 기존 main에서 실패하던 빈 Sculpt 항목과 null 목록이 포함된 실제 프리셋 로딩 확인 |

기존 정상 프리셋의 형상 해시: 2AE7ABECA6C4D2332D9BE26DF6CADD92D2BE92B172D10B17A0FA66CBBFA7500A.
구조가 다른 TRI는 수동 확인을 주어도 거부했습니다. 버전 있는 캡처를 기존 로컬 내보내기 NIF로 읽는 검사를 통과했습니다.
인게임 테스트 미실시. 실제 캡처 순간의 FaceGen, MO2/USVFS 우선순위 변경, 동적 생성 ID 교체, 표정과 캡처 사이의 시각 일치, 모든 종족의 불러오기 조합은 추가 확인이 필요합니다.

자동 검증 실행: dotnet run --project verification/face-import/FaceImportChecks.csproj -c Release -- <기존 RaceMenu NIF> <임시 작업 폴더>

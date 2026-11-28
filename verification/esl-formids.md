# 두 스튜디오의 RaceMenu ESL FormID 복원

## A. 원인

RaceMenu는 이름이 포함된 `formIdentifier`에 런타임 FormID의 하위 24비트를 저장한다. SKSE는 light 플러그인을 불러올 때 하위 12비트만 로컬 레코드 ID로 사용해 현재 light 인덱스를 다시 붙인다. 기존 FaceAssets의 `RaceMenuImport.Load()`와 `HeadPartRecords.Get()`은 이 문자열의 하위 24비트를 플러그인 파일 키로 그대로 사용했다. [RaceMenu 저장 및 변환](https://github.com/expired6978/SKSE64Plugins/blob/master/skee64/FileUtils.cpp#L149-L208) · [RaceMenu의 입력 우선순위](https://github.com/expired6978/SKSE64Plugins/blob/master/skee64/PresetInterface.cpp#L909-L941) · [SKSE의 FormID 변환](https://github.com/ianpatt/skse64/blob/master/skse64/GameData.h#L156-L158)

실제 설치된 `ErinEyes.esp`의 TES4 플래그는 `0x200`이며 첫 HDPT 파일 ID는 `01000800`이다. 상위 바이트 `01`은 파일의 자기 자신을 가리키는 마스터 슬롯이고, 원본 레코드 키는 `ErinEyes.esp|000800`이다. 동일 파일에서 `0A6800`과 `0A7800`을 그대로 조회하면 두 값 모두 실패했다. 두 프리셋 형식으로 다시 가져오면 같은 눈 메시와 DDS가 복원됐다.

두 테스터 로그의 `Infinity_Iris_Eyes_SEv1.esp|0A6800`과 `0A7800`도 이러한 패턴과 일치한다. 플러그인 원본이 실제로 ESL 플래그를 가진 경우 `000800`으로 정규화되지만, 테스터 원본 파일에서 플래그·레코드·형상은 확인할 수 없었다. 같은 원칙에 따라 `[Dint999] FacePartMod.esp`의 두 값은 ESL인 경우 각각 `00085A`, `00085C`로 구분된다.

## B. 수정

- `face_assets/HeadPartRecords.cs`는 TES4 레코드 헤더의 ESL 플래그와 파일별 MAST 테이블을 저장한다. 프리셋 키의 light 인덱스는 소유 파일의 ESL 플래그가 확인될 때 제거한다. 디스크 레코드·HNAM·TNAM은 해당 파일의 마스터 테이블로 소유자를 찾고 온전한 로컬 ID를 사용한다. light 플러그인의 잘못된 디스크 ID는 다른 compact 레코드로 연결하지 않는다. 파일 전체 검증에 실패한 덮어쓰기는 적용하지 않는다.
- `face_assets/RaceMenuImport.cs`는 이름 식별자를 우선한다. 이름 필드가 없을 때만 프리셋에 저장된 `mods`에서 런타임 슬롯을 찾는다. 누락과 삭제를 구분하고 잘못된 개별 추가 부위를 격리한다.
- `face_assets/GameResources.cs`는 USVFS 감지, 활성 목록 관찰, 파일 접근을 구분해 기록한다. 게임의 `Skyrim.ccc`에 선언된 가시 플러그인을 활성 목록의 암묵 항목에 보완하고, 명시적으로 비활성인 Creation Club 항목은 보완하지 않는다. 활성 순서를 사용할 때 실제 누락·비활성·손상된 마스터의 덮어쓰기 레코드는 적용하지 않는다.
- `face_assets/AutomaticFaceImport.cs`는 해석 실패와 누락을 경고 요약에 반영한다. 상세 진단에는 기존 식별자, 해석한 키, TES4 ESL 플래그, 확인된 최종 레코드 출처가 기록된다.
- `verification/record-identity/`는 합성과 실제 플러그인의 교차 검증을 실행한다. Mutagen은 검사 전용이다.

## C. 검증

- 합성 및 실제 교차 검증 40개를 통과했다. 일반 ESP의 24비트 ID, 네임드·레거시 FE 입력, 서로 다른 소유자, HNAM, 최종 덮어쓰기, 마지막 덮어쓰기 손상 시 이전 승자 보존, 삭제·잘못된 종류·누락·비활성·마스터 누락을 확인했다.
- Mutagen 0.54.4와 `ErinEyes.esp`의 ESL 플래그, 실제 HDPT 16개의 FormKey, EditorID, 삭제 플래그, NIF/TRI, HNAM이 일치했다. 합성 덮어쓰기 3건과 실제 `Skyrim.esm` HDPT 8개도 일치했다.
- Facial Studio 0.6.22와 Dance Studio 0.6.2 Windows x64 Release를 빌드했다. 두 패키지가 동일한 `FaceAssets.dll`을 사용한다. 기존 버전 번호는 유지했다.
- Facial Studio CPU 58개 및 노드·에린의 Windows OpenGL 스모크를 실행했다. Sculpt 중복 호스트, 수동 TRI 우선순위, 기본·누락 부위 복원과 표정 미리보기를 확인했다.
- Dance Studio는 기존 반응과 프로젝트를 사용해 얼굴과 두 OpenGL 프레임, HKX·오디오 진행, 표정·타임라인, 곡 저장·패키지 회귀를 확인했다.

## D. 남은 검증

- 두 테스터의 원본 `.jslot`과 대상 ESP/ESL을 찾지 못했다. 로그의 8개 HeadPart가 테스터 환경에서 복원되는지와 해당 플러그인의 SSEEdit 결과는 미검증이다.
- MO2 실행 명령은 Windows에서 관리자 권한이 필요하다는 오류로 실패했다. 기존 MO2 데이터에서 읽은 실제 플러그인과 격리된 Data 구조는 검사했으나, 이번 빌드의 실시간 USVFS 연결은 미검증이다.
- 테스터 로그의 `MouthHumanF.NIF` 스트림 오류와 별도 DDS·슬라이더 경고는 각각 다른 리소스 해석 경로에 해당한다. 해당 테스터의 개별 리소스 복원 여부는 미검증이다.
- Dance Studio 설치본은 개인 테스트용이다. 기존 외부 HKX 디코더의 공개 재배포 조건은 `THIRD_PARTY.md`에 기록된 상태를 따른다.

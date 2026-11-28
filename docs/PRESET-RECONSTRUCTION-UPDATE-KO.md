# RaceMenu 프리셋 재현 — 기본 종족 우선 및 공통 로더 개선

기준: `Studio-Shared-Preview-UI-Fixed-Build-Source.zip` (Facial Studio 0.6.22 / Dance Studio 0.6.2).
목표: RaceMenu 프리셋과 MO2 활성 리소스의 얼굴 형상·부품·텍스처·색상·표정 재현. 인게임 셰이더·반사·조명·후처리 차이는 허용한다. 기존 UI, 수동 NIF/DDS/TRI 연결, 편집/출력 방식은 유지한다. 별도 인증·해시 제한을 추가하지 않는다.

## 이번 소스 변경

| 파일 | 변경 |
|---|---|
| `face_assets/HeadPartRecords.cs` | RACE KWDA 및 KYWD EDID의 제한된 읽기 추가. 얼굴 HDPT의 FLST에서 유효한 RACE 후보를 유지하고 무효 멤버를 진단. 동일 원본 플러그인의 관례적 이름 쌍, 실제 키워드/직접 Morph Race 관계, 알려진 WerewolfBeastRace 및 DLC1VampireBeastRace를 근거로 변신 바리에이션을 기본 종족 추론에서 제외. 정상 후보가 없으면 원 후보 유지. 독립 종족이나 단순히 Morph Race가 같은 종족은 제거하지 않음. |
| `face_assets/RaceMenuRegistrations.cs` | 선택된 종족만 등록 해석. 여러 정상 후보가 남으면 종족별로 독립 해석하고 현재 저장값의 모프 대상 및 적용 방식이 공통인 매핑만 사용. 같은 종족의 여러 등록에서도 사용하지 않는 부호 방향만 다른 경우와 대소문자만 다른 경우는 불필요한 충돌로 판단하지 않음. 실제 충돌한 값은 진단하며 다른 값은 유지. 커스텀 값이 없는 프리셋 및 성별 불명인 경우에도 선언된 TRI 확장을 읽음. |
| `face_assets/GeneratedHeadParts.cs` | 에린 보조 프리셋 INI의 논리적 눈 선택에서 선언된 텍스처 루트 안에 한정하여 이전 하위 폴더의 DDS를 복원. 원래 경로 우선. 구분자가 하나이고 동일 파일명이 유일한 경우만 로그 없이 이동 후보 적용. 중복은 임의 선택하지 않음. 기존 생성 로그 패턴에서 공백 포함 이름 인식. |
| `face_assets/RaceMenuImport.cs` | 위 종족 정책과 등록 해석을 공통 가져오기에 연결. Export 선택 여부만으로 보조 INI 복원을 생략하지 않으며 이미 명시적으로 연결된 Export 부품 및 정적 HDPT는 유지. 기존에 해결된 생성 부품이 보조 INI 선택으로 바뀐 경우 해당 저장 루트의 해결 상태 유지. 누락된 다른 부품으로 인해 독립적인 종족 피부 TXST 해석까지 차단하지 않음. 타입을 알 수 없는 누락 FormID를 임의의 기본 HeadPart로 대체하지 않음. |
| `face_assets/ErinExpressionSet.cs` | 일반/복원 경로에서 공통으로 설정의 실제 suffix를 사용해 변형 TRI 경로 생성. 기본 TRI fallback 및 기존 수동 TRI 정책 유지. |
| `verification/face-import/SharedPreviewRegression.cs` / `PresetRacePolicyChecks.cs` | 기존 검사 진입점에서 종족 후보, 충돌한 슬라이더, TRI 확장 등록, DDS 논리 경로, suffix 회귀 검사 소스 추가. |

## 충돌 및 예외 처리 방침
- 명확한 기본 종족이 있을 때만 변신 바리에이션을 추론에서 제외한다. 독립적인 Vampire 이름 종족, 유일한 뱀파이어/늑대인간 후보, 서로 다른 정상 종족은 계속 지원한다. 원본 플러그인이나 프리셋은 변경하지 않는다.
- 표준 jslot에는 실제 현재 actor race를 항상 확정할 정보가 없다. 기본/변신 후보를 둘 다 사용하는 프리셋에서 실제 변신 상태는 추론일 뿐이다. 이름에 Vampire가 있다는 이유로 모든 종족을 차단하지 않는다. 새로운 UI는 만들지 않는다.
- 종족별 직접 등록이 없는 경우의 RaceMenu 템플릿 상속과 같은 종족의 실제 런타임 중복 등록 우선순위는 미확정이다. 아무 근거 없이 마지막 플러그인으로 덮어쓰거나 동일 정점 수만으로 템플릿 모프를 연결하지 않는다. 종족을 전혀 판별하지 못한 경우 기존 등록 해석 경로를 유지한다. 이 경우 진단에서 적용 누락 여부를 확인해야 한다.
- 이동 DDS 검색은 지정된 에린 INI의 루트 안에서만 허용하고 후보가 모호하면 기존 처리로 복귀한다. 고정 프리셋 이름, 절대경로, 실제 테스트 사용자 FormID 의존은 추가하지 않았다.
- 종족 기본 피부는 명시적 actor.headTexture 및 HDPT TNAM을 대체하지 않는다. 미해결 저장 HeadPart가 있으면 불명확한 슬롯에 기본 부품을 추가하지 않는다. 기존 정상 부품과 수동 연결을 유지한다.
- 기존 자동 Export 후보/기억된 사용자 선택 정책 유지. 일반 프리셋 계산 경로 개선과 별개이며 새 Export UI 없음.
- 파서 크기·범위·인덱스 검사, 취소, 읽기 중 데이터 변경 보호 유지. 회귀 검사에서는 실제 실행 성공을 주장하지 않는다.

## 최초 1~8번 목표의 이번 범위
1. DDS 원본 밉맵: 기존 구현 보존. 픽셀 비교 미실행.
2. 투명 부위 정렬: 변경 없음. 표시 오류가 입증될 때만 수정.
3. 피부·눈·헤어: 독립 종족 기본 피부 및 에린 눈 리소스 선택 개선. FaceTint DDS 실제 존재/경로와 skinOverrides는 별도 실제 리소스 비교 필요. 셰이더 변경 없음.
4. HeadPart/동적 부품: 기본 종족 우선 및 보조 INI 해석 개선. 미확정 부품과 런타임 생성 ID는 임의 대응하지 않음.
5. 중립 형상: 종족과 슬라이더 등록, TRI 확장 로딩 개선. 기존 체중/기본 모프/Sculpt 계산 순서 자체는 실측 근거 없이 변경하지 않음. Export 없는 형상 정확도 미검증.
6. 스키닝/노드: 기존 코드 유지. 설치된 리그와 프리셋의 실제 머리/목/눈 변환 검증 필요.
7. 표정: 공통 변형 TRI 경로 및 등록 확장 로딩 개선. 노멀·탄젠트/셰이더 변경 없음. 게임 표정과의 정점 비교 미실행.
8. 실환경: 미실행. 최신 진단과 동일 jslot, 활성 Data, Export 없는 비교가 필요.

## 회귀 확인 방법 (아직 실행하지 않음)
기존 `--shared-preview-regression` 검사에 새 케이스가 포함된다. 기본/변신/독립 종족, 잘못된 FLST 멤버, 동일한 저장값의 매핑, 실제 충돌과 미등록, 성별 미확정, 커스텀 값이 없는 TRI 확장, 공백이 들어간 눈 DDS 및 중복/정확 경로, TRI suffix를 확인한다. 테스트용 DDS는 논리 경로 전용 파일이며 디코딩을 검증하는 테스트는 아니다.
기존 `--race-defaults`, `--resource-compat`, `--kumaly`, `--erin-slider-case`, `--erin-set`, `--preset-compare` 검사도 Windows와 설치 리소스에서 실행할 것. Cheyanne의 Export 없는 가져오기 로그에서 ErinRace 단일 기본 후보, EXPR_* 실제 매핑, DSDF, 피부 경로, 모프/Sculpt 적용 결과를 확인한다. 7개 슬라이더가 모두 복원되었다고 미리 판정하지 않는다.

## 외부 참고
- RaceMenu 공개 skee64 소스 `FaceMorphInterface.cpp`: ReadRaces, ReadSliders, CreateDefaultMap, GetSlider (https://github.com/expired6978/SKSE64Plugins/blob/master/skee64/FaceMorphInterface.cpp). 공개 master가 설치된 SE 1.5.97 DLL과 완전히 동일하다고 가정하지 않음.
- RaceCompatibility의 Vampire 키워드 안내 (https://www.nexusmods.com/skyrimspecialedition/mods/2853). 키워드 단독으로 독립 종족을 배제하지 않는다.

## 검증 상태
빌드·컴파일·테스트 실행·게임 실행 없음. 실제 게임 결과 및 회귀 테스트의 성공은 미확인. 변경 소스 및 호출 경로 정적 검토, ZIP 원본 파일 목록/바이트 비교와 CRC 검사만 수행.

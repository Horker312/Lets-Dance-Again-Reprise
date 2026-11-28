# 최신 LDA:R + 공유 얼굴 안정화 R2 통합

기준: `LDA-R-Fixed-List-Free-Camera-UI-Source(1).zip`. 공통 기준 ZIP과 기존 `Studio-Shared-Race-Preflight-Stability-R2-Source.zip`의 실제 바이트 비교를 이용해 통합. 최신 기준의 카메라/곡 선택/내보내기/런타임 변경을 유지함. 충돌 파일은 Dance Studio 한/영 로캘 2개뿐이며 변경 키는 서로 겹치지 않아 합집합으로 병합(삭제 키도 보존). 기존 R2의 종족 사전 선택, 재검색/취소 안정화, Slot 2 및 텍스처 누적 예산 제거, BSA 추출 캐시 제한 제거, 헤어 진단 개선을 복원. 이전 R2 문서는 과거 기준과 결과에 관한 기록임.

- 1차/2차 로그에는 각각 136/87개의 슬라이더 매핑 실패와 4/1개의 틴트 예산 제외가 기록되어 있으며, 최신 기준 ZIP의 코드와 일치하는 오류 문구가 있음. 실행 바이너리의 정확한 출처는 단정하지 않음.
- Windows .NET/WPF 빌드와 MO2 실환경 재현은 별도 필요. 두 Studio의 전체 배포 폴더를 함께 갱신. 이 통합으로 게임 런타임/ESP/Papyrus 변경은 하지 않음.
- 기존 R2에서 수정한 부분을 가져온 것으로 눈/속눈썹 및 SMP 헤어 렌더링의 모든 문제를 해결했다는 의미가 아님.

```powershell
dotnet build facial_studio/App/FacialStudio.csproj -c Release
dotnet build editor/DanceStudio.csproj -c Release
```

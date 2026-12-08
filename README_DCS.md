# DCS — ARI 전시장 + Reachy 2 인포데스크 (2026-11-26)

`~/Ari_project`(ARI 도슨트 시뮬레이션)를 복제한 새 작업 프로젝트입니다.
원본 `~/Ari_project`는 건드리지 않았습니다.

- Unity 6000.6.7f1 · URP 17.6 (ARI와 같음)
- 씬: `Assets/Scenes/ARI_Exhibition.unity`

## 0. 새 PC에서 받기 · 시연 준비 (Windows, 2026-12-08)

필요한 프로그램: Git for Windows, Unity Hub + Unity `6000.6.7f1`, Python 3.12 (설치할 때 **Add python.exe to PATH** 체크)

브랜치: `main` = 개발용, `main-preview` = 전시용. 전시 PC는 `-b main-preview`로 받습니다.

PowerShell에서:

```powershell
# 전시용 PC
git clone -b main-preview https://github.com/yeoeun0402/design_computing_simulation.git $HOME\DCS
# 개발용 PC
git clone https://github.com/yeoeun0402/design_computing_simulation.git $HOME\DCS

cd $HOME\DCS
python -m pip install -r AriManagementApp\requirements.txt
```

1. Unity Hub ▸ **Projects** ▸ **Add ▸ Add project from disk** ▸ `DCS` 폴더를 골라 엽니다. 처음에는 `Library`를 만드느라 몇 분~수십 분 걸립니다.
2. 메뉴줄 **시연용 ▸ 시연 패널 열기**를 누르고 **① 최종 세팅 → ② 앱 연결 → ③ ▶ 시연 시작 → ④ 조종 화면 열기** 순서로 누릅니다.
   - 상태 줄의 ● 네 개(씬 · 앱 서버 · Unity↔앱 · 태블릿)가 초록이면 준비 완료입니다.
   - ② 앱 연결은 작업 표시줄에 최소화된 python 창(앱 서버)을 띄웁니다. 시연 중에는 닫지 말고, 끌 때는 패널의 **앱 서버 끄기**를 누릅니다.
   - 태블릿 주소는 Play 중 패널 아래에 나옵니다(**복사** 버튼). 태블릿은 같은 Wi-Fi에서 열고, 안 열리면 Windows 방화벽에서 Unity(포트 8090)를 허용합니다.
   - ① 최종 세팅은 저장된 씬을 열고 점검만 합니다. 씬을 다시 만드는 **ARI Lab ▸ 0. 전체 만들기**와 다릅니다.

이미 받은 폴더를 최신으로 맞출 때는 `git pull`을 실행합니다.
100 MB가 넘는 녹화·데이터 파일 6개는 저장소에 없습니다(`.gitignore`, 원래 PC에만 있음).

## 1. Reachy 2 배치

출처: `~/Downloads/Reachy2_Exhibition_unity_2026-11-18_cs17.zip`
(Reachy 팀 Unity 2022.3 프로젝트, changeset 17)

### 위치

| 항목 | 내용 |
| --- | --- |
| Reachy 위치 | ARI 안내데스크(InfoDesk_L) 긴 카운터 뒤 가운데, (10.25, 0, 9.93). 카운터에서 0.30 m |
| 방향 | 남쪽(왼쪽 입구) |
| 데스크 | Reachy 전용 데스크 없음. ARI 안내데스크를 그대로 씀 |
| 받침 | 카운터 뒤에 26 cm 받침(ARI 카운터와 같은 석재). 그 위에 Reachy가 섭니다 |
| 팜플렛 | ARI 카운터 상판 위, Reachy 앞 0.70 m (6장) |
| ARI 로봇과의 관계 | ARI 로봇은 원래 로비에 들어가지 않습니다(`ExhibitionLayout.RobotForbidden`). 그래서 서로의 동선이 겹치지 않습니다. |
| ARI 관람객과의 관계 | 카운터 뒤를 지나가는 ARI 관람객은 Reachy를 피해 갑니다(보이지 않는 Obstacle 상자). |

받침을 두는 이유: ARI 카운터 상판(0.94 m)은 원본 Reachy 데스크의 로봇 쪽 상판(0.68 m)보다 26 cm 높습니다.
그만큼 Reachy를 올리면 Reachy 기준의 상판 높이·팜플렛 위치가 원본과 같아서 녹화된 팔 동작이 그대로 맞습니다.
카운터 앞면까지 거리(1.16 m)도 원본(1.17 m)과 거의 같아서 관람객이 서는 자리도 원본 그대로입니다.
키가 작은 관람객도 손이 카운터 위에 오도록 수령 높이를 카운터 + 12 cm 아래로는 내리지 않습니다.

### 옮겨 온 Reachy 팀 작업 (동작은 원본 그대로)

- **팜플렛 전달**
  - 실제 시연에서 잘라낸 5.11 s 오른팔 클립을 재생합니다.
  - 손과 종이가 실제로 닿아야 집고, 관람객 손에 실제로 닿아야 전달됩니다.
  - 전달한 뒤 팔은 코드로 복귀합니다(팔꿈치 −55°).
  - 실패하면 종이를 데스크에 되돌리고 다시 시도합니다.
- **관람객 무리**
  - 1~7명 무리가 5~16 s 간격으로 들어옵니다.
  - 실내 정원은 예약 인원 포함 30명입니다. 넘으면 밖에서 줄을 서고, 최대 3무리까지 기다립니다.
  - 무리 대표가 팜플렛을 받으면 무리가 함께 Main 전시장으로 이동합니다.
  - 관람객마다 키(1.50~1.91 m)와 상의 색이 다릅니다.
- **세션 기록**: Play마다 `Datasets/Reachy/Demonstrations/*.jsonl`을 새로 씁니다(10 Hz).
  - `controlMode: recorded_clip_and_code`는 녹화 클립 재생에 코드 보정을 더한 것입니다. 새로운 사람 시연이 아닙니다.

### ARI 전시장에 맞춰 바꾼 것

- **관람객 동선**: 건물 밖 줄 → 왼쪽 입구 → 로비 대기(12.8, 5.2) → ARI 안내데스크 앞 → 라운지·서브디스플레이 사이 통로(z ≈ 8) → Main 전시장
  - 동선은 `Reachy_InfoStation` 오브젝트(ReachyStation)의 Inspector에서 고칠 수 있습니다.
- **Main 전시장에서 머무를 자리**: Play 중에 고릅니다. 벽·작품·다른 무리와 겹치지 않고, 입구에서 곧게 갈 수 있는 곳입니다.
- **화면**: 원본은 Play하면 항상 화면이 반반(Reachy 눈 | 관람객 시점)이었습니다. DCS에서는 `[5]`를 누를 때만 보입니다.
- **재질**: Built-in Standard를 URP Lit으로 바꿨습니다. 관람객 상의 색도 URP Lit 재질로 처리합니다.

### 뺀 것 (데스크톱 시뮬레이션에 필요 없음)

- Quest VR 조종(XR 패키지)
- gRPC 실물 로봇 연결: 오프라인 stub으로 바꿨고, 프리팹 GUID는 유지했습니다.
- Dataset Studio 씬
- 수동 전달 키 P/N: ARI의 P(관람객 일시정지)와 겹칩니다.

### 다시 배치하기

메뉴 **DCS ▸ Reachy ▸ 1. 씬에 배치**를 실행합니다.

1. 기존 `Reachy_InfoStation`을 지우고 새로 만듭니다.
2. ARI 카운터(`Information/InfoDesk_L/Desk_Long/Top`)의 위치·높이를 읽어 Reachy 자리와 받침 높이를 정합니다. ARI 카운터를 옮겨도 이 메뉴만 다시 실행하면 따라갑니다.
3. 동선 충돌을 점검합니다.
4. 씬을 저장합니다.

## 2. 단축키 (Play 중, Game 창을 한 번 클릭한 뒤)

| 키 | 기능 |
| --- | --- |
| **5** (숫자패드 5) | Reachy 화면 전환: ARI 기본 → Reachy 눈 \| 관람객 시점 → 인포데스크 전경 → ARI 기본 |
| **F11** | 사진. Game 창 그대로, 화면 정보 포함 |
| **Shift+F11** | 고해상도 사진(2배) |
| **F12** | 영상 녹화 시작 / 끝. `.mp4` H.264, 30 fps |

그 밖의 ARI 키(1~4, 9, 0, V/F/N/T/C, H/I/K/M/G/O/L, F1~F6, F8/F9 …)는 그대로입니다. `[K]` 조작 안내와 맨 아래 줄에 5·F11·F12를 추가했습니다.

## 3. 촬영 저장 공간

ARI 자동 촬영(F8 발표자료, F9 기록 영상)이 쓰는 `Captures/`와는 따로 둡니다.

```
~/DCS/SimCaptures/
├── Photos/2026-11-26/143015_ARI_Exhibition_Reachy-눈-관람객-시점.png
├── Videos/2026-11-26/143102_ARI_Exhibition_자유-이동.mp4
├── capture_log.csv   ← 촬영마다 한 줄 (시각·종류·파일·크기·길이·장면·화면·시뮬 시간)
└── README.txt
```

- 파일 이름은 `시각_장면_화면`입니다. 같은 이름이 있으면 `_2`, `_3`을 붙입니다.
- `Assets` 밖에 있어서 Unity가 가져오지 않습니다.
- **관리**: 메뉴 **DCS ▸ 촬영 ▸ 촬영 보관함**
  - 날짜별 목록, 개수·용량, 열기 / 위치 보기
  - Play 중에는 사진·녹화 버튼도 있습니다.
- **녹화 방식**: 녹화 중에는 시간을 1/30 s 고정 간격으로 진행합니다. ARI F9와 같은 방식입니다.
  - 장점: PC가 느려도 영상이 끊기지 않습니다.
  - 단점: 녹화 중에는 화면이 느려 보일 수 있습니다.
- **녹화 표시**: 영상에 찍히지 않도록 화면에는 그리지 않습니다. 대신 에디터 **Game 탭 제목**이 `● REC 00:12`로 바뀝니다.
- **녹화 중 Game 창 크기를 바꾸면** 그때까지 찍은 내용을 저장하고 녹화를 멈춥니다.
- **F8/F9 자동 촬영 중에는** F12 녹화가 시작되지 않습니다. 둘 다 시간 간격을 바꾸기 때문입니다.

## 3-b. 센서 소개 · 센서 작동 · 도슨트 수정 (2026-11-30)

| 키 | 기능 |
| --- | --- |
| **4** | 센서 소개: "아리(ARI)의 센서" 전체 보기에서 **멈춰 있음** (자동으로 넘어가지 않음, 카메라 고정) |
| **1~6** (센서 소개 중) | 그 센서를 쓰는 상황을 실제로 실행. 오른쪽 카드 = 센서 설명 + 시나리오(지금 단계 강조) + 지금 센서가 하는 일 |
| **0** / Backspace | 센서 소개 전체 보기로 |
| **Space** / **Tab** | 지금 시나리오 처음부터 / 다음 센서 |
| **Esc** | 센서 소개 끝 (센서 소개 안에서는 4 = LiDAR 이므로) |
| **J** | 센서 작동 패널(오른쪽 아래) 켜기/끄기. 기본 켜짐 |

센서 소개 중에는 1·2·3·5·0·9·Esc 의 원래 기능(도슨트 · 상황 · 사람 시점 · Reachy 화면 …)이 잠시 쉽니다.

| 센서 | 시나리오 | 화면에 보이는 것 |
| --- | --- | --- |
| 1 정면 RGB 카메라 | 상황 ① 다음 작품 앞 혼잡 → 다음 작품 먼저 | 시야 부채꼴 · 사각뿔, 인식한 사람 상자와 거리 |
| 2 RGB-D 깊이 카메라 | 조각상(다이) 쪽으로 이동 | 시야 사각뿔, 바닥 감지 범위, 깊이 점(보라) vs LiDAR 선(흰색) |
| 3 후면 카메라 | 참가자와 이동, 뒤처지면 기다림 | 뒤쪽 163° 부채꼴, 따라오는 사람 상자 |
| 4 2D LiDAR | 상황 ③ 돌진 → 긴급 정지 (3번 반복) | 360° 스캔, 0.5/1.0/1.5 m 링(들어온 링 강조), 가장 가까운 사람 거리 |
| 5 LED | 상황 ② 해설 끝 · 붐빔 → 주황/초록 깜빡이며 길 요청 | 귀 · 등 LED 빛, 상태 색 범례 |
| 6 터치스크린 | 집결 → 인사 → 참가자가 "출발" 버튼을 직접 누름 | 아리 화면(실시간), 터치 지점 (집결 동안은 ×4 빨리 감기) |

- 시점은 센서마다 작동이 잘 보이는 자리에 고정됩니다 (로봇 주위를 돌지 않음). 로봇 옆이 벽이면 반대쪽에서 봅니다.
- **센서 작동 패널 (J)**: 도슨트 · 상황 중 지금 쓰는 센서(● 주로 · ○ 보조)와 값. 긴급 정지 · 돌진 · 둘러싸임 · 작품 앞 혼잡 · 길 요청 · 배터리 같은 주요 상황은 제목과 판단 근거를 강조하고, 3D 로 시야 부채꼴 · 거리 링 · 가장 가까운 사람까지 선을 보여 줍니다.
- **터치**: 출발 버튼도 설문처럼 화면 기준 거리(화면에서 약 0.45~0.5 m, 예전 0.74 m)에 서고, 팔이 모자라면 상체를 숙여 손가락이 화면에 닿습니다.
- **조각상**: 네페르티티 흉상이 다이 위에 얼굴을 바닥으로 하고 누워 있던 것을 세워 관람객 쪽을 보게 했습니다 (씬 저장됨). 다시 하려면 메뉴 **DCS ▸ 작품 ▸ 조각상 바로 세우기**.
- **F9 기록 영상의 LED 장면**: 로봇 둘레를 돌던 카메라를 귀 LED 와 등 LED 가 함께 보이는 고정 시점으로 바꿨습니다.
- **사람끼리 겹침**: `CrowdSeparation` 이 ARI 관람객과 Reachy 관람객이 서로 통과하지 않게 밀어 줍니다.

## 3-c. 시뮬레이션 영상 (1배속 · 벽이 적게 보이는 시점, 2026-11-30)

- 실행: 메뉴 **DCS ▸ 촬영 ▸ 시뮬레이션 영상 촬영** · Play 중 **Shift+F9** · 명령줄 `-executeMethod ARILab.EditorTools.ARICaptureLauncher.Run -captureShots dcs -captureQuit`
  (`dcs:docent2_gather_greet_start,situation3_rush_stop` 처럼 이름을 붙이면 그것만)
- 저장: `Captures/DCS_Simulation_날짜/` — 0_전시장_Reachy(3) · 1_도슨트(5) · 2_예외상황(6) · 3_센서(6) · 4_사람시점(1), 1920×1080 30 fps mp4 + 장면 사진
- 배속 없음: 녹화 구간은 모두 1배속. 참가자가 걸어오는 동안처럼 보여 줄 게 없는 구간만 녹화 전에 미리 돌려 두고 영상에서 뺌
- 자동 시점(`CaptureDirector.Dcs.cs`): 1.5 s 마다 주인공 둘레 24 방향 × 2 높이 후보를 광선으로 훑어 벽·가벽·천장이 가장 적게 보이는 자리를 고름 + 장면별 각도(터치 → 옆, 혼잡 → 뒤에서 앞쪽, 돌진 → 옆). 작은 변화는 천천히, 큰 변화는 컷 (6 s 안에 다시 안 바꿈). 촬영 중 3 m 위 카메라에서 천장 레일을 숨김
- 예외 상황·도슨트 영상에는 센서 작동 패널(오른쪽 아래)과 로봇 화면(오른쪽 위)이 함께 찍힘. 센서 영상은 [4] 센서 소개 화면 그대로
- 같이 고친 것: 돌진 감지가 걷는 사람·가장 가까운 사람이 바뀌는 순간을 돌진으로 잘못 읽던 문제 → 같은 사람(방향 20° 이내)일 때만 속도 계산, 기준 1.4 → 2.0 m/s (`ARINavigator`)

## 3-d. 탑뷰 이동 경로 사진 · 화면(뷰)별 영상 (2026-12-01)

- **탑뷰 이동 경로 사진**: 메뉴 **DCS ▸ 촬영 ▸ 탑뷰 이동 경로 사진** · 명령줄 `-captureShots paths` → `Captures/DCS_TopView_날짜/`
  - ① 계획 경로 (도크 → 집결 → 작품 순서 → 배웅 → 도크, waypoint 표시) ② 투어 한 바퀴 실제 궤적 (로봇 구간별 색 + 참가자)
    ③ 예외 ① 혼잡 작품을 건너뛴 경로 ④ 앱 화면 그대로 [T] 탑뷰 + [L] 경로
  - ①~③ 은 위에서 수직으로 보는 정사영 카메라 (벽은 윗면 선으로만 보임). ② 는 사진이라 투어를 ×4 로 미리 돌린 뒤 찍음
- **화면(뷰)별 영상**: 메뉴 **DCS ▸ 촬영 ▸ 화면(뷰)별 영상** · 명령줄 `-captureShots views` → `Captures/DCS_Views_날짜/`
  - 앱 화면 그대로(화면 정보 포함) · 시나리오를 켠 순간부터 1배속 녹화 (미리 돌리기 없음). 첫 5 초만 가운데 위에 화면 이름표
  - 1_시작화면 · 2_카메라시점([F] [V] [T] [N] [3]) · 3_화면정보([O], 전부 켬) · 4_센서소개([4] 전체 · [6] 처음부터) · 5_Reachy데스크([5] 반반 · 전경) · 6_도슨트전체(처음 ~ 도킹)
  - 각 영상 설명은 저장 폴더의 `화면_안내.md`
- 같이 고친 것 (`VisitorBody`, `ARIFonts`): 투어 참가자 배지가 가슴에서 떠 보이던 문제
  - 사람 모델(cm 단위 FBX)에서 BakeMesh 정점이 cm 그대로 나와 가슴 표면 찾기가 늘 실패 → 어림 위치에 달려, 달 때 자세에 따라 몸 앞·옆으로 뜸.
    렌더러 경계 상자와 맞는 변환을 골라 실제 가슴판에 붙이고, 옆 위치는 그때 몸통 가운데 기준
  - 배지 글씨가 깊이 검사 없이 그려져 벽·몸 너머에서도 보이던 것 → 깊이 검사 켠 글꼴 재질

## 4. 점검

메뉴 **DCS ▸ 점검 ▸ Play 점검**을 실행하면 Play를 자동으로 진행하면서 다음을 확인합니다.

- Reachy 전달 2회
- 관람객 이동
- 사진·영상 저장

결과는 `Logs/smoke_result.txt`에 남습니다.

명령줄로 실행할 수도 있습니다(이 프로젝트를 연 Unity가 없을 때).

```bash
~/Unity/Hub/Editor/6000.6.7f1/Editor/Unity -batchmode -projectPath ~/DCS -executeMethod ReachyExhibition.EditorTools.DcsSmokeTest.Run -logFile -
```

## 파일

| 경로 | 내용 |
| --- | --- |
| `Assets/Reachy2/`, `Assets/AmazingHand/Models/` | Reachy 2 프리팹·메시·재질·관절 제어 (Apache 2.0, `LICENSE_Reachy2-UnityDigitalTwin.txt`) |
| `Assets/ReachyExhibition/Scripts/` | ReachyStation(좌표·동선), Reachy2PamphletHandoverTest, ReachyHandoverReplay, ExhibitionCrowd, ExhibitionVisitorModel, ReachyDemonstrationRecorder, ReachyViewController |
| `Assets/ReachyExhibition/Resources/` | 녹화 클립 `MotionClips/PamphletOffer.json`, 관람객 모델 `ReachyExhibition/Visitor_Xbot.fbx` |
| `Assets/ReachyExhibition/Editor/` | ReachyDcsSetup(ARI 안내데스크에 배치), DcsSmokeTest(점검) |
| `Assets/DCS/Capture/` | SimCapture(F11/F12), 촬영 보관함 창 |
| `Assets/Scripts/Runtime/SimHUD.cs` | 키 안내 (5 · F11 · F12 · J) |
| `Assets/Scripts/Runtime/SensorShowcase.cs` · `SensorActivityPanel.cs` · `SensorVizKit.cs` | 센서 소개(4, 1~6) · 센서 작동 패널(J) · 공용 3D/화면 표시 (2026-11-30) |
| `Assets/ReachyExhibition/Scripts/CrowdSeparation.cs` | 사람끼리 겹치지 않게 (2026-11-30) |
| `Assets/DCS/Editor/DcsStatueFix.cs` | 조각상 바로 세우기 메뉴 (2026-11-30) |
| `Assets/DCS/Editor/DcsDemoPanel.cs` | 시연용 패널: 최종 세팅 · 앱 연결 · Play · 조종 화면 · 태블릿 주소 · 연결 상태 (2026-12-08) |
| `AriManagementApp/` | 아리 관리 앱 (전시 운영 · 아리 조종 웹 앱, `ari-desktop-handoff` 브랜치에서 가져옴) |

## ARI 데스크탑 인수인계

현재 로봇 스테이션, 아리 조종 앱과 태블릿 화면, 전체 탑뷰를 실행하는 방법은 [데스크탑 시연 안내](AriManagementApp/README.md)를 참고하세요. 시연 직전에는 위 **0.**의 시연용 패널을 쓰면 됩니다.

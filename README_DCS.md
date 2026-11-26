# DCS — ARI 전시장 + Reachy 2 인포데스크 (2026-11-26)

`~/Ari_project`(ARI 도슨트 시뮬레이션)를 복제한 새 작업 프로젝트입니다.
원본 `~/Ari_project`는 건드리지 않았습니다.

- Unity 6000.6.7f1 · URP 17.6 (ARI와 같음)
- 씬: `Assets/Scenes/ARI_Exhibition.unity`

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
| `Assets/Scripts/Runtime/SimHUD.cs` | ARI 코드 중 유일하게 고친 파일. 키 안내 두 줄만 바꿈 |

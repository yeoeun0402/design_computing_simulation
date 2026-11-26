# ARI Unity Lab (정리판)

Unity 6 (6000.3) / 2022.3 LTS 용 아리(ARI, PAL Robotics) 도슨트 로봇 시뮬레이션.
**ARI Lab 메뉴 = 환경 설정**, **숫자키 = 상황 시나리오** 로 역할을 나눴다.

## 설치
1. 이 폴더(ARI_Unity_Lab)를 통째로 `Assets/` 에 넣기 → 메뉴바에 "ARI Lab" 이 생김
2. URDF Importer 패키지는 필요 없음 (메뉴 2 가 URDF 를 직접 읽음)

## 전시장 (도면 기준 66.5 × 34.1 m)
- 왼쪽 열 x 0~26.5: 위 Storage(z 20.6~34.1) / 가운데 **Robot Station**(z 13.1~20.6, 충전 도크 2개) / 아래 Information · Sub Display(z 0~13.1)
- 오른쪽 x 26.5~66.5: **Main Display zone** (가벽 6, 중앙 단, 받침대 4, 작품 7). Information 과 Main 사이는 벽 없이 열려 있음
- 문: Station→Information 2.5 m(x 1~3.5), Storage↔Station 6 m, Storage→Main 3.5 m. 출입구: 아래 벽 x 6~14, x 52~60
- 로봇 동선: Dock(8/13, 17.5) → Station 남쪽 문 → Information → **GatherPoint**(20, 5.5, 안내 데스크 앞) → 작품 1~7 → **ExitPoint**(56, 7, 오른쪽 출입구 앞) → 도크

## 환경 설정 (ARI Lab 메뉴, 순서대로)
| 메뉴 | 만드는 것 |
| --- | --- |
| 1. 전시장 씬 만들기 | 바닥·구역·벽·가벽, Dock1·Dock2, GatherPoint, ExitPoint, **NavGrid**(전역 경로 플래너) |
| 2. 아리 로봇 2대 불러오기 | ARI_1·ARI_2 (URDF + 구동·충돌·팔 + 센서 5종 + RouteNavigator + DocentTour + RobotController) + 씬의 **Scenario** 오브젝트 + HUD. 각각 Dock1·Dock2 에서 충전 상태로 시작 |
| 3. 작품 배치 + 투어 경로 생성 | 작품 7개(유형별 바운더리) + TourPath Stop1~7 (방문 순서대로). 로봇이 있으면 자동 연결 |
| 4. 관람객 만들기 | 무작위 관람객 6명 + **Visitor_Player**(주황, 조종용) |
| 5. 선택 오브젝트 장애물화 | 외부 3D 에셋용 |

순서: **1 → 2 → 3 → 4 → Ctrl+S → Play → 숫자키 1**. (2 와 3 은 순서가 바뀌어도 됨)

## 운영 설정과 상황 시나리오 (Play 중 숫자키, 씬의 Scenario 오브젝트)
운영 설계: 로봇 3대 중 2대는 Robot Station 에서 충전 대기, 1대는 상시 배회(아직 미구현). 30분마다 배터리가 가장 많은 로봇이 집결 지점으로 나가 도슨트 한 회차를 돌고 돌아와 도킹한다.

| 키 | 시나리오 | 흐름 |
| --- | --- | --- |
| 0 | 정지 | 모든 로봇 자동 동작 끔 (WASD 수동) |
| 1 | **전체 사이클 1회** | 충전 중 → 도크 분리 → 집결 지점(인사·손 흔들기, 관람객 2명 또는 Enter) → 작품 1~7 (작품 앞 정지 → 관객 쪽으로 돌아서기 → 작품 쪽 팔 들어 소개하며 설명) → 출구 앞 작별·설문 → 도크로 복귀 → 후진 도킹·충전 |
| 2 | 시간표 모드 토글 | `tourInterval`(기본 300 s, 운영은 1800) 마다 자동 배차. HUD 에 다음 출발 카운트다운 |
| 3 | 작품 3 혼잡 | 관람객 4명을 Stop3 앞에 세워 두고 1 실행 |
| 4 | 투어 중 배터리 부족 | 배터리를 출발 기준 바로 위로 맞추고 1 실행 → 투어 중 20 % 아래면 중단·복귀 |
| 5 | 관람객 없음 | 관람객을 치우고 1 실행 → 집결 지점에서 30 s 뒤 복귀 |
| 6 | 긴급 정지 토글 | 운행 중 로봇 비상 정지 / 해제 |
| 7 | **관람객 조종 모드** 토글 | 방향키로 Visitor_Player 이동(Shift 달리기), 카메라가 관람객을 따라감. 로봇에 접근해 APF 회피 → 긴급 정지(0.5 m) 반응 확인 |

새 상황 추가: `ScenarioSelector.cs` 의 `Scenario` enum → `Start...()` → `Update()` 키 매핑 한 줄. 로봇 한 대의 단계(Docked → Departing → Gathering → Touring → Farewell → Returning → Docking)는 `RobotController` 에 있음.

기타 키: W/A/S/D 로봇 수동, Space 정지, R 시작 위치, C 3인칭↔탑뷰, P 관람객 일시정지, **Enter = 터치스크린 버튼**.

## 내비게이션: 전역 경로 고정 + 로컬 APF (RouteNavigator)
1. **전역**: 목표가 정해지면 `GridPlanner`(0.5 m 격자 A*, 정적 장애물만, 팽창 0.45 m)로 경로를 한 번 계산해 고정. 관람객은 지도에 없음. Scene 창에 하늘색 선.
2. **로컬 APF**: 경로 위 1.5 m 앞점(노란 원)으로 끌어당기는 인력 + 1.5 m 안 스캔 점(사람·벽)이 밀어내는 척력. 사람이 없으면 척력 0 → 경로 그대로. 정면 대치 교착은 접선 성분으로 비켜 감.
3. **긴급 상황** (APF 로 해결 못 하는 경우, 시나리오 S10): CloseApproach(정면 0.5 m) 즉시 정지 → 0.9 m 열리면 재개 / Surrounded(전방 180° 모두 1.2 m 미만 3 s) / LocalMinimum(5 s 무진전 → 0.5 m 후진 재시도, 2회 실패면 Unreachable). HUD `Nav:` 줄에 표시.
- 튜닝: `kRepulse`, `influenceDistance`, `stopDistance`, `lookAhead`. 이전 TangentBugNavigator 는 비교용으로 파일만 남김(미부착).

## 센서 (실제 아리 구성 중 5종만 사용)
| 센서 | 스크립트 | 장착 위치 (URDF 링크) | 역할 |
| --- | --- | --- | --- |
| 정면 카메라 — 깊이 | `DepthCameraSensor` | torso_front_camera_link (높이 1.10 m, 아래 42.5°) | 정면 87° 장애물 → 2D 스캔 (약 4 m) |
| 정면 카메라 — RGB | `RobotCameraView` + `VisitorDetector` | head_front_camera_link (1.59 m) | 로봇 시점 영상, 관람객 찾기 (62°, 8 m) |
| 후면 카메라 | `VisitorDetector` | torso_back_camera_pose_frame (1.16 m, 뒤) | 뒤따르는 그룹 확인 (120°, 8 m) |
| LiDAR | `RangeSensor2D` | 베이스 뒤 x −0.40 m, 높이 0.39 m | 뒤·옆 2D 스캔 (−145°~+100°, 15 m, 10 Hz, 잡음 1 cm). 관람객은 0.5 m 더 멀리 인식 |
| LED | `StatusLed` | head_2_link 위 | 상태 색: 충전 파랑 / 이동 초록 / 설명 노랑 / 대기 보라 / 긴급 빨강 |
| 터치스크린 | `ScreenDisplay` | (HUD 오른쪽 위 패널) | 인사·안내·작품 해설(수어 표시)·설문·버튼. 마이크·스피커 역할을 대신함 |

- `ScanFusion` 이 정면 카메라 깊이 + LiDAR 를 360° 스캔 하나로 합쳐 `TangentBugNavigator.scanSource` 로 넣는다 (실제 아리의 /scan 에 해당).
- Scene 창 Gizmo: 파란 피라미드 = 정면 카메라 시야, 주황 점 = 깊이로 찾은 장애물, 빨간 선 = LiDAR, 초록 선 = 카메라가 본 관람객, 색 원 = 작품 바운더리.

## 작품과 바운더리
- `Exhibit`: title, description, viewing(Touch 0.35 / Close 1.0 / Distant 2.5 m), dwellTime, approachDir. 자식 "Boundary" 가 보이지 않는 콜라이더(Obstacle 레이어)라 로봇·관람객 모두 못 들어감.
- 로봇 정지점 = 작품 + approachDir × (바운더리 + standoff 0.7). 작품을 옮기면 메뉴 3 을 다시 눌러 TourPath 재생성.
- 관람객 바운더리: LiDAR 가 관람객을 0.5 m 가깝게 보고(벽보다 멀리 피함), 관람객도 로봇 1.2 m 앞으로 다가가지 않음 (`RandomWalker.robotKeepDistance`).

## 폴더
- `Scripts/Editor` : ARILabMenu(환경 메뉴), ARIUrdfLoader(URDF 로더)
- `Scripts/Runtime` : DiffDriveController, DocentTour, RobotController(로봇 1대 상태기계·배터리), ScenarioSelector(숫자키·배차·시간표), VisitorController(관람객 조종), Exhibit/TourStop, RandomWalker, CollisionMonitor, SimHUD, FollowCamera, ARIArmSwing/ARIArmGesture(Present·Wave·Point), ARILabUtil, TangentBugNavigator·MoveToPoseFollower(이전 알고리즘, 미부착)
- `Scripts/Runtime/Navigation` : GridPlanner(격자 A*), RouteNavigator(경로 추종 + APF 회피 + 긴급 판정)
- `Scripts/Runtime/Sensors` : RangeScanSource(공통), RangeSensor2D, DepthCameraSensor, ScanFusion, VisitorDetector, RobotCameraView, StatusLed, ScreenDisplay
- `URDF/ari` : ari.urdf + 메쉬

## 이전 판에서 뺀 것
연습 씬, URDF Importer 경로, 간이 로봇, HumanWalker/HumanFollower, ClickGoalSetter, ARIModeSelector, OdometrySensor, ScanSourceSelector, Goal/RobotPath 오브젝트. 117×40 전시장은 66.5×34.1 도면으로 교체.

## 출처
- URDF: pal-robotics/ari_robot (melodic-devel), D435 메쉬: IntelRealSense/realsense-ros
- TangentBugNavigator: filipelbc/tangentbug (MIT) + Choset "Principles of Robot Motion"
- MoveToPoseFollower: AtsushiSakai/PythonRobotics (MIT)

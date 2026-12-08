# 시연용 패널 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** 메뉴줄 `시연용`에서 여는 에디터 창 하나로 최종 세팅 · 앱 연결 · Play · 조종 화면 · 태블릿 주소를 처리하고 연결 상태를 보여 준다.

**Architecture:** 에디터 전용 `EditorWindow` 1개(`DcsDemoPanel`)가 기존 런타임 기능(`TabletDisplayServer`, `ARILabAppConnection`)과 관리 앱(`AriManagementApp/setup_unity.py`, `server.py`)을 호출만 한다. 런타임 쪽 변경은 연결 여부를 읽는 정적 속성 1개.

**Tech Stack:** Unity 6000.6.7f1 에디터 C# (UnityEditor, System.Diagnostics.Process, System.Net.Sockets), Python 3.12 + websockets 17 (이미 설치)

**Spec:** `docs/superpowers/specs/2026-12-08-demo-panel-design.md`

## Global Constraints

- 씬 경로 `Assets/Scenes/ARI_Exhibition.unity`. 씬을 다시 만들지 않는다 (`ARILabMenu.BuildAll` 호출 금지).
- 기존 `ARI Lab` · `DCS` 메뉴 항목은 건드리지 않는다.
- 앱 주소 `http://127.0.0.1:8765`, 조종 화면 `http://127.0.0.1:8765/control.html`, Unity 브리지 `ws://127.0.0.1:8766/unity`, 태블릿 기본 포트 8090.
- 방화벽은 바꾸지 않는다. 안내 문구만.
- 화면 글은 한국어. 이 프로젝트에는 Unity Test Framework 패키지가 없으므로 자동 테스트 대신 컴파일(Editor.log `error CS` 0건) + 에디터에서 직접 확인.

## Review Focus

1. Play 진입 시 도메인 리로드 → 정적 필드가 사라짐. 앱 서버 PID 는 `SessionState` 에 두어 리로드 뒤에도 "끄기"가 동작해야 함.
2. 앱 서버가 이미 다른 창에서 켜져 있음(8765 응답) → 다시 켜지 않고 "이미 켜져 있음".
3. `setup_unity.py` 가 기존 설정과 달라 종료 코드 ≠ 0 → 그 출력 그대로 패널에 표시, 서버 켜기는 계속 진행.
4. Play 를 먼저 누르고 나서 앱 연결 → `ARILabAppConnection` 은 Start 때만 설정을 읽으므로 "Play 를 다시 시작하세요" 안내.
5. 저장 안 된 다른 씬이 열려 있음 → 저장 여부를 묻고, 취소하면 아무것도 하지 않음.

---

### Task 1: 관리 앱 폴더 가져오기

**Files:** Create `AriManagementApp/` (← `origin/ari-desktop-handoff:AriManagementApp`)

- [ ] `git restore --source=origin/ari-desktop-handoff --worktree -- AriManagementApp` (스테이징 안 함)
- [ ] 확인: `AriManagementApp/server.py`, `setup_unity.py`, `.gitignore`(`/ari-data/`) 존재. `git status` 에 untracked 로만 보임.

### Task 2: 연결 여부 공개 속성

**Files:** Modify `Assets/Scripts/Runtime/AriManagement/ARILabAppConnection.cs` (`ReleaseForTour` 위)

**Produces:** `public static bool ARILab.ARILabAppConnection.IsConnected { get; }` — `instance` 있고, `connection` 있고, `announced` 이고, 소켓이 Open 일 때 true. 읽기만, 동작 변화 없음.

### Task 3: 시연용 패널

**Files:** Create `Assets/DCS/Editor/DcsDemoPanel.cs` (namespace `DCS.EditorTools`)

**Consumes:** Task 2 `IsConnected`; `ARILab.TabletDisplayServer.Url` / `.Viewers`; `ARILab.SceneQuery.FindAll<T>()` / `FindFirst<T>()`; `ARILab.RobotController.robotId`; `ARILab.ScenarioSelector`; `ReachyExhibition.ReachyStation`; `ARILab.SimLayers.Obstacle/Visitor/KeepOut`.

- [ ] `[MenuItem("시연용/시연 패널 열기", false, 0)]` → `GetWindow<DcsDemoPanel>("시연용")`.
- [ ] `① 최종 세팅`: Play 중이면 안내만. `SaveCurrentModifiedScenesIfUserWantsTo()` false → 중단. 씬이 다르면 `OpenScene(ScenePath, Single)`. 점검 목록(✔/✖ + 설명): 씬, 아리 2대(robotId 1·2), 시나리오, Reachy 데스크, 레이어 3개, 앱 폴더.
- [ ] `② 앱 연결`: `python setup_unity.py` (작업 폴더 `AriManagementApp`, 최대 20 s, 출력 캡처해 표시) → 8765 가 이미 열려 있으면 건너뜀, 아니면 `python server.py` 를 최소화한 콘솔 창으로 시작하고 PID 를 `SessionState` 에 저장. `앱 서버 끄기` 버튼은 그 PID 만 종료.
- [ ] `③ ▶ 시연 시작` / Play 중엔 `■ 시연 끝`: 씬이 안 열려 있으면 ①을 먼저.
- [ ] `④ 조종 화면 열기`: `Application.OpenURL(control.html)`.
- [ ] 태블릿: Play 중 `Url` + [복사](`EditorGUIUtility.systemCopyBuffer`) + 보는 기기 수. Play 전엔 "Play 하면 나타납니다". 방화벽 안내 한 줄.
- [ ] 상태 줄 1 s 마다 갱신: 씬 열림 · 앱 서버(8765 TCP 연결, 비동기) · Unity↔앱(`IsConnected`, Play 중만) · 태블릿.
- [ ] 확인: Unity 가 다시 컴파일한 뒤 `%LOCALAPPDATA%/Unity/Editor/Editor.log` 에 `error CS` 없음. 메뉴줄에 `시연용` 이 보이고 각 버튼이 위 동작을 함.

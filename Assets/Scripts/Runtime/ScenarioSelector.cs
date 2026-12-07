// ARI Unity Lab - ScenarioSelector: 시뮬레이션 모드 전환 (2026-11 개편, 씬의 "Scenario" 오브젝트)
//   Play 시작       : 수동 조작 모드 — 방향키(또는 WASD)로 "선택된 로봇" 조종, Space 정지
//   0              : 조종할 로봇 전환 (ARI_1 ↔ ARI_2), 카메라도 따라감
//   1              : 도슨트 시나리오 시작 (선택된 로봇) / 진행 중에 다시 1 = 중지
//   2              : 특정 상황 시뮬레이션 시작 / 상황 모드에서 다시 2 = 다음 상황
//                    ① 작품 앞 혼잡 → 다음 작품  ② 해설 끝 이동 안내(음성·LED)  ③ 돌진 → 긴급 정지
//                    ④ 관람객 사이 수동 조종(방향키, B = 안전 보조)  ⑤ 배터리 부족  ⑥ 긴급 정지 버튼
//   3              : 사람 시점 (2026-11-11) — 투어 참가자가 되어 도슨트를 1인칭으로 따라감. 투어가 안 돌고 있으면 도슨트 시작.
//                    기본 자동 따라가기, Esc 또는 Space = 방향키로 직접 걷기 ↔ 자동. 다시 3 = 사람 시점 끝 (자유 이동 카메라)
//   Esc            : 시나리오 중지 → 수동 조작 모드. 단, 사람 시점(3)에서는 사람 직접 조작 ↔ 자동 전환 (투어는 계속)
//   9              : 시나리오 중지 → 수동 조작 모드 (사람 시점에서도)
//   R              : 선택된 로봇을 도크로 되돌리기 (수동 모드)
//   카메라 (FollowCamera): Play 시작 = 자유 이동. V 로봇 시점, F 로봇 추적, T 탑뷰 (같은 키 다시 = 자유 이동), C 순환
//   자유 이동·탑뷰 카메라에서는 방향키가 카메라를 움직이므로 로봇 키보드 조종은 꺼지고, V/F 로 로봇 쪽으로 넘어가면 켜진다.
//   P 관람객 일시정지, Enter 터치스크린 버튼
//   (DCS 2026-11-30) 4 센서 소개 중에는 이 키들이 쉬고, 1~6 = 센서별 시나리오, 0 = 전체 보기, Esc = 센서 소개 끝 (SensorShowcase)
using System.Collections.Generic;
using UnityEngine;

namespace ARILab
{
    public class ScenarioSelector : MonoBehaviour
    {
        public enum SimMode { Manual, Docent, Situation }

        public List<RobotController> robots = new List<RobotController>();
        public FollowCamera followCamera;
        public DocentTour docent;
        public SituationScenario situation;
        [Tooltip("Play 시작 때 선택된 로봇 (0 = ARI_1)")]
        public int activeIndex = 0;

        public SimMode Mode { get; private set; }
        public RobotController Active { get { return activeIndex >= 0 && activeIndex < robots.Count ? robots[activeIndex] : null; } }
        /// <summary>시나리오가 돌고 있는 로봇 (조종 로봇을 바꿔도 시나리오는 그 로봇에서 계속)</summary>
        public RobotController ScenarioRobot { get; private set; }
        public string LastMessage { get; private set; } = "";

        void Start()
        {
            robots.RemoveAll(r => r == null);
            if (docent == null) docent = GetComponent<DocentTour>();
            if (situation == null) situation = GetComponent<SituationScenario>();
            activeIndex = Mathf.Clamp(activeIndex, 0, Mathf.Max(0, robots.Count - 1));
            SetMode(SimMode.Manual);
            ApplyControl();
        }

        void Update()
        {
            // DCS 2026-11-30: 센서 소개(키 4) 중에는 숫자 키 = 센서 번호, Esc = 센서 소개 끝 → 여기 키는 잠시 쉼 (시나리오 완료 처리는 계속)
            if (SensorShowcase.Active) { FinishDocentIfDone(); UpdateKeyboardOwner(); return; }
            if (InputCompat.Down(KeyCode.Alpha0) || InputCompat.Down(KeyCode.Keypad0)) SwitchRobot();
            if (InputCompat.Down(KeyCode.Alpha1) || InputCompat.Down(KeyCode.Keypad1))
            {
                if (Mode == SimMode.Docent) StopScenario();
                else StartDocent();
            }
            if (InputCompat.Down(KeyCode.Alpha2) || InputCompat.Down(KeyCode.Keypad2))
            {
                if (Mode == SimMode.Situation && situation != null && ScenarioRobot != null)
                {
                    if (docent != null && docent.Running) docent.Stop();
                    situation.Next(ScenarioRobot);
                    LastMessage = "상황: " + SituationScenario.Label(situation.current);
                    ApplyControl();
                    AfterSituationStart();
                }
                else StartSituation();
            }
            if (InputCompat.Down(KeyCode.Alpha3) || InputCompat.Down(KeyCode.Keypad3)) ToggleVisitorView();
            bool povView = followCamera != null && followCamera.mode == FollowCamera.Mode.Visitor;
            if (InputCompat.Down(KeyCode.Escape))
            {
                // 사람 시점에서는 Esc = 사람 직접 조작(방향키) ↔ 자동 따라가기. 투어를 끊지 않음
                if (povView) { followCamera.TogglePovManual(); LastMessage = followCamera.PovManual ? "사람 직접 조작: 방향키로 걷기 ([Esc] 자동으로)" : "사람 자동 따라가기 ([Esc] 직접 조작)"; }
                else StopScenario();
            }
            if (InputCompat.Down(KeyCode.Alpha9)) StopScenario();
            if (Mode == SimMode.Manual && InputCompat.Down(KeyCode.R) && Active != null) Active.ReturnToDock();
            FinishDocentIfDone();
            UpdateKeyboardOwner();
        }

        void FinishDocentIfDone()
        {
            if (Mode == SimMode.Docent && docent != null && !docent.Running && docent.CurrentStep == DocentTour.Step.Done)
            {
                LastMessage = "도슨트 투어 완료 → 수동 조작";
                SetMode(SimMode.Manual);
                ApplyControl();
            }
        }

        /// <summary>매 프레임: 방향키를 로봇이 쓸지 카메라가 쓸지, 머리 카메라는 선택 로봇만 렌더</summary>
        void UpdateKeyboardOwner()
        {
            bool camOwnsKeys = followCamera != null && followCamera.CapturesKeyboard;
            for (int i = 0; i < robots.Count; i++)
            {
                var r = robots[i];
                if (r == null) continue;
                bool scenarioOwned = ScenarioOwns(r);
                if (r.drive != null) r.drive.keyboardControl = (i == activeIndex) && !scenarioOwned && !camOwnsKeys;
                if (r.cameraView != null) r.cameraView.active = (i == activeIndex);
            }
        }

        public void SwitchRobot()
        {
            if (robots.Count == 0) return;
            activeIndex = (activeIndex + 1) % robots.Count;
            ApplyControl();
            LastMessage = "조종 로봇: " + Active.robotName;
        }

        public void StartDocent()
        {
            if (Active == null || docent == null) return;
            ARILabAppConnection.ReleaseForTour();
            StopScenario();
            ScenarioRobot = Active;
            SetMode(SimMode.Docent);
            ApplyControl();
            docent.Begin(ScenarioRobot);
            LastMessage = ScenarioRobot.robotName + " 도슨트 시나리오 시작";
        }

        /// <summary>키 3: 사람 시점으로 도슨트 따라가기 (투어가 없으면 선택 로봇으로 시작) / 다시 누르면 끝</summary>
        public void ToggleVisitorView()
        {
            if (followCamera == null) return;
            if (followCamera.mode == FollowCamera.Mode.Visitor)
            {
                followCamera.SetMode(FollowCamera.Mode.Free);
                LastMessage = "사람 시점 끝 → 자유 이동 카메라";
                return;
            }
            if (docent == null) return;
            if (Mode != SimMode.Docent || !docent.Running) StartDocent();
            if (!docent.Running) return;
            followCamera.EnterVisitorView(docent);
            LastMessage = "사람 시점: 투어 참가자가 되어 " + (docent.Robot != null ? docent.Robot.robotName : "아리") + " 를 따라갑니다 ([Esc]/[Space] 직접 조작 · [3] 끝)";
            UpdateKeyboardOwner();
        }

        public void StartSituation()
        {
            if (Active == null || situation == null) return;
            ARILabAppConnection.ReleaseForTour();
            StopScenario();
            ScenarioRobot = Active;
            SetMode(SimMode.Situation);
            ApplyControl();
            situation.Begin(ScenarioRobot, situation.current);
            LastMessage = "상황: " + SituationScenario.Label(situation.current);
            ApplyControl();
            AfterSituationStart();
        }

        /// <summary>시나리오가 로봇을 맡고 있어 방향키를 주지 않는지 (상황 ④ 수동 조종은 예외)</summary>
        bool ScenarioOwns(RobotController r)
        {
            if (Mode == SimMode.Manual || r != ScenarioRobot) return false;
            if (Mode == SimMode.Situation && situation != null && situation.ManualDriving) return false;
            return true;
        }

        /// <summary>상황 ④ 처럼 방향키로 조종하는 상황이면 카메라를 로봇 추적으로 (자유 이동 카메라는 방향키를 가져감)</summary>
        void AfterSituationStart()
        {
            if (situation != null && situation.ManualDriving && followCamera != null && followCamera.CapturesKeyboard)
                followCamera.SetMode(FollowCamera.Mode.Follow);
        }

        public void StopScenario()
        {
            if (docent != null && docent.Running) docent.Stop();
            if (situation != null && situation.Running) situation.Stop();
            ScenarioRobot = null;
            SetMode(SimMode.Manual);
            ApplyControl();
        }

        void SetMode(SimMode m) { Mode = m; }

        /// <summary>키보드 조종은 수동 모드의 선택 로봇만. 카메라는 선택 로봇을 따라감</summary>
        void ApplyControl()
        {
            for (int i = 0; i < robots.Count; i++)
            {
                var r = robots[i];
                if (r == null || r.drive == null) continue;
                bool scenarioOwned = ScenarioOwns(r);
                r.drive.keyboardControl = (i == activeIndex) && !scenarioOwned;
                if (Mode == SimMode.Manual && r.CurrentActivity != RobotController.Activity.Docked) r.CurrentActivity = RobotController.Activity.Manual;
            }
            if (followCamera != null && Active != null)
            {
                followCamera.target = Active.transform;
                followCamera.eyeTarget = Active.cameraView != null ? Active.cameraView.transform : null;
            }
            UpdateKeyboardOwner();
        }
    }
}

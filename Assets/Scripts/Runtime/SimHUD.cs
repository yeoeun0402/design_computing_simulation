// ARI Unity Lab - SimHUD: 화면 상태 표시 (2026-11 개편: 패널별 켜기/끄기, 작은 화면에서도 안 겹치게)
//   패널                         단축키 (F1~F4 도 같음)   처음 상태
//   상태 정보 (왼쪽 위)           I  (F1)                 켜짐
//   조작 키 안내 (왼쪽 아래)      K  (F2)                 꺼짐 (한 줄 요약만)
//   터치스크린 화면 (오른쪽 위)   M  (F3)                 보통 → 크게 → 꺼짐 (와이어프레임 화면, 마우스로 버튼 클릭 가능)
//   카메라 영상 (오른쪽 아래)     G  (F4)                 꺼짐
//   경로·waypoint 표시 (바닥 선)  L  (F5)                 켜짐  — 도슨트 경로점·로봇이 가는 길·집결 구역 원
//   센서 인식 (왼쪽 아래)         O  (F6)                 꺼짐  — 정면 카메라 객체 인식 상자 · LiDAR 거리 지도 · 3D 스캔선 (SensorView)
//   시뮬레이션 배속               ] 빠르게 / [ 느리게      ×1  (×0.5 · 1 · 2 · 4 · 8, Time.timeScale)
//     카메라 조작·음성은 실제 시간 그대로. 물리 스텝 간격(0.02 s)은 그대로라 ×8 에서는 계산이 8배 → PC 가 느리면 실제 배속이 덜 나올 수 있음
//   전체 숨기기/보이기            H
//   맨 아래 두 줄: ① 화면 패널 단축키와 켜짐/꺼짐  ② 배속 · 카메라 · 시나리오 키 · 지금 눌린 키
using UnityEngine;

namespace ARILab
{
    public class SimHUD : MonoBehaviour
    {
        public ScenarioSelector scenario;
        public bool show = true;
        [Header("패널 (Play 중 단축키로 켜고 끔)")]
        public bool showStatus = true;
        public bool showKeys = false;
        public bool showScreen = true;
        [Tooltip("터치스크린 패널 크기 0 꺼짐 · 1 보통 · 2 크게 (M 키로 돌아가며)")]
        [Range(0, 2)] public int screenSize = 1;
        public bool showCamera = false;
        [Tooltip("글자 크기. 화면이 작으면 자동으로 조금 줄어듦")]
        public int fontSize = 13;

        GUIStyle box, small, screenTitle, screenBody, hint;
        static readonly float[] Speeds = { 0.5f, 1f, 2f, 4f, 8f };
        int speedIndex = 1;
        float simAcc, realAcc, measuredSpeed = 1f;

        void SetSpeed(int i)
        {
            speedIndex = Mathf.Clamp(i, 0, Speeds.Length - 1);
            Time.timeScale = Speeds[speedIndex];
            Debug.Log("[ARI Lab] 시뮬레이션 배속 ×" + Speeds[speedIndex]);
        }

        void OnDisable() { Time.timeScale = 1f; }

        SensorView sensorView;
        SensorView Sensors
        {
            get
            {
                if (sensorView == null) { sensorView = GetComponent<SensorView>(); if (sensorView == null) sensorView = gameObject.AddComponent<SensorView>(); }
                return sensorView;
            }
        }
        int styleSize = -1;
        GUIStyle topViewButton;
        /// <summary>촬영 모드(CaptureDirector): 센서 인식 패널·3D 라벨만 그림</summary>
        public static bool CaptureMinimal;
        /// <summary>자동 촬영 중 "[H] 화면 정보 보이기" 안내를 숨김 (CaptureDirector)</summary>
        public static bool HideHint;
        string lastKeys = "-";

        void Update()
        {
            if (InputCompat.Down(KeyCode.H)) show = !show;
            if (InputCompat.Down(KeyCode.I) || InputCompat.Down(KeyCode.F1)) showStatus = !showStatus;
            if (InputCompat.Down(KeyCode.K) || InputCompat.Down(KeyCode.F2)) showKeys = !showKeys;
            if (InputCompat.Down(KeyCode.M) || InputCompat.Down(KeyCode.F3)) { screenSize = (screenSize + 1) % 3; showScreen = screenSize > 0; }
            if (InputCompat.Down(KeyCode.G) || InputCompat.Down(KeyCode.F4)) showCamera = !showCamera;
            if (InputCompat.Down(KeyCode.L) || InputCompat.Down(KeyCode.F5)) ARINavigator.ShowLines = !ARINavigator.ShowLines;   // 경로·waypoint 표시
            if (InputCompat.Down(KeyCode.O) || InputCompat.Down(KeyCode.F6)) SensorView.Show = !SensorView.Show;                 // 센서 인식 보기
            Sensors.Robot = scenario != null ? scenario.Active : null;
            if (InputCompat.Down(KeyCode.RightBracket)) SetSpeed(speedIndex + 1);
            if (InputCompat.Down(KeyCode.LeftBracket)) SetSpeed(speedIndex - 1);
            if (Time.timeScale > 0f)
            {
                // 실제 배속 측정 (시뮬레이션 시간 / 실제 시간)
                simAcc += Time.deltaTime; realAcc += Time.unscaledDeltaTime;
                if (realAcc > 1f) { measuredSpeed = simAcc / realAcc; simAcc = realAcc = 0f; }
            }
            lastKeys = InputCompat.PressedKeysText();
        }

        int FontSize { get { return Screen.height < 600 ? Mathf.Max(10, fontSize - 2) : fontSize; } }

        void MakeStyles()
        {
            int fs = FontSize;
            styleSize = fs;
            var f = ARIFonts.Korean;
            topViewButton = new GUIStyle(GUI.skin.button) { fontSize = fs };
            box = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, fontSize = fs, wordWrap = true, richText = true, padding = new RectOffset(8, 8, 6, 6) };
            box.normal.textColor = Color.white;
            small = new GUIStyle(GUI.skin.label) { fontSize = fs - 1, richText = true };
            small.normal.textColor = Color.white;
            hint = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleLeft, fontSize = fs - 1, richText = true, wordWrap = false, padding = new RectOffset(6, 6, 2, 2) };
            hint.normal.textColor = new Color(0.9f, 0.9f, 0.9f);
            screenTitle = new GUIStyle(GUI.skin.label) { fontSize = fs + 3, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            screenTitle.normal.textColor = Color.white;
            screenBody = new GUIStyle(GUI.skin.label) { fontSize = fs - 1, wordWrap = true, alignment = TextAnchor.UpperLeft };
            screenBody.normal.textColor = Color.white;
            if (f != null) { box.font = f; small.font = f; hint.font = f; screenTitle.font = f; screenBody.font = f; topViewButton.font = f; }
        }

        static string Hex(Color c) { return ColorUtility.ToHtmlStringRGB(c); }
        static string On(bool b) { return b ? "<color=#7CFC9A>켜짐</color>" : "<color=#999999>꺼짐</color>"; }

        void OnGUI()
        {
            if (box == null || styleSize != FontSize) MakeStyles();
            if (!show)
            {
                if (!HideHint) GUI.Label(new Rect(8, Screen.height - 22, 300, 20), "[H] 화면 정보 보이기", small);
                return;
            }
            RobotController a = scenario != null ? scenario.Active : null;
            RobotController sr = scenario != null && scenario.ScenarioRobot != null ? scenario.ScenarioRobot : a;
            var fc = scenario != null ? scenario.followCamera : null;
            if (CaptureMinimal)
            {
                Sensors.DrawWorldLabels(small);
                if (SensorView.Show && a != null)
                {
                    float aw = Mathf.Min(Screen.width * 0.5f, 900f), ah = Mathf.Clamp(Screen.height * 0.45f, 180f, 480f);
                    Sensors.DrawPanels(new Rect(10f, Screen.height - ah - 10f, aw, ah), small, scenario != null && scenario.docent != null ? scenario.docent.Group : null);
                }
                return;
            }

            float margin = 8f;
            float rightColW = Mathf.Clamp(Screen.width * 0.26f, 200f, 300f);
            bool rightUsed = (showScreen && sr != null && sr.screen != null) || (showCamera && a != null);
            float scrW = screenSize >= 2 ? Mathf.Clamp(Screen.width * 0.5f, rightColW, 1000f) : Mathf.Clamp(Screen.width * 0.3f, 220f, 420f);
            float leftMaxW = Screen.width - margin * 3f - (rightUsed ? Mathf.Max(rightColW, showScreen ? scrW : 0f) : 0f);
            float leftW = Mathf.Clamp(leftMaxW, 220f, 560f);
            float bottomBar = 42f;

            // ---------------- 왼쪽 위: 상태 정보
            float y = margin;
            if (showStatus)
            {
                string text = StatusText(a, fc);
                float h = box.CalcHeight(new GUIContent(text), leftW);
                GUI.Box(new Rect(margin, y, leftW, h), text, box);
                y += h + 4f;
            }
            if (!HideHint && fc != null && fc.isActiveAndEnabled)
            {
                if (fc.mode == FollowCamera.Mode.TopDown)
                {
                    if (GUI.Button(new Rect(margin, y, 36f, 29f), "−", topViewButton)) fc.ZoomTopView(-1f);
                    if (GUI.Button(new Rect(margin + 40f, y, 36f, 29f), "+", topViewButton)) fc.ZoomTopView(1f);
                    if (GUI.Button(new Rect(margin + 80f, y, 104f, 29f), "전체 보기", topViewButton)) fc.ResetTopView();
                    if (GUI.Button(new Rect(margin + 188f, y, 104f, 29f), "탑뷰 닫기", topViewButton)) fc.ToggleTopView();
                }
                else if (GUI.Button(new Rect(margin, y, 128f, 29f), "전시장 탑뷰", topViewButton))
                    fc.ToggleTopView();
                y += 33f;
            }

            // ---------------- 3D 화면 위 센서 라벨 (O)
            Sensors.DrawWorldLabels(small);

            // ---------------- 왼쪽 아래: 센서 인식 패널 (O) → 그 위에 조작 키 안내 (K)
            float bottomY = Screen.height - bottomBar - margin;
            if (SensorView.Show && a != null)
            {
                float areaW = Mathf.Min(Screen.width - margin * 3f - (rightUsed ? rightColW : 0f), 680f);
                float areaH = Mathf.Clamp(Screen.height * 0.42f, 180f, 330f);
                bottomY -= Sensors.DrawPanels(new Rect(margin + 4f, bottomY - areaH, areaW, areaH), small, scenario != null && scenario.docent != null ? scenario.docent.Group : null) + 4f;
            }
            if (showKeys)
            {
                string text = KeysText();
                float h = box.CalcHeight(new GUIContent(text), leftW);
                float top = Mathf.Max(y, bottomY - h);
                GUI.Box(new Rect(margin, top, leftW, h), text, box);
            }

            // ---------------- 맨 아래 두 줄: ① 화면 패널 단축키  ② 시뮬레이션·카메라·시나리오 키
            string spd = "<b>×" + Speeds[speedIndex] + "</b>" + (Speeds[speedIndex] > 1f && measuredSpeed < Speeds[speedIndex] * 0.8f ? " (실제 ×" + measuredSpeed.ToString("F1") + ")" : "");
            string bar = "<b>화면</b>  [H] 전체  [I] 상태 " + On(showStatus) + "  [K] 조작 안내 " + On(showKeys) + "  [M] 터치스크린 " + (screenSize == 0 ? On(false) : screenSize == 1 ? "<color=#7CFC9A>보통</color>" : "<color=#7CFC9A>크게</color>") +
                         "  [G] 카메라 영상 " + On(showCamera) + "  <b>[O] 센서 인식</b> " + On(SensorView.Show) + "  <b>[J] 센서 작동</b> " + On(SensorActivityPanel.Show) + "  [L] 경로·waypoint " + On(ARINavigator.ShowLines) +
                         "\n<b>시뮬</b>  [ / ] 배속 " + spd + "   |  카메라 " + (fc != null ? fc.ModeLabel : "-") + " [V] 로봇 시점 [F] 추적 [N] 촬영 [T] 탑뷰   |  [1] 도슨트 [2] 상황 [3] 사람 시점 [4] 센서 소개 [0] 로봇 전환 [Esc] 수동  |  <b>[5] Reachy 데스크</b>  <b>[F11] 사진 [F12] 녹화</b>" +
                         "   |  눌린 키: " + lastKeys;
            GUI.Box(new Rect(margin, Screen.height - bottomBar - 2f, Screen.width - margin * 2f, bottomBar), bar, hint);

            // ---------------- 오른쪽 열: 터치스크린 → 깊이 → 정면 카메라 (위에서 아래로 쌓고, 모자라면 축소)
            if (!rightUsed) return;
            float availH = Screen.height - margin * 2f - bottomBar - 4f;
            bool scr = showScreen && sr != null && sr.screen != null;
            bool camV = showCamera && a != null && a.cameraView != null && a.cameraView.Texture != null;
            bool depV = showCamera && a != null && a.frontDepth != null && a.frontDepth.DepthTexture != null;
            float labelH = 18f;
            float scrH = scr ? scrW / 1.5f + labelH : 0f;
            float depH = depV ? rightColW * 0.25f + labelH : 0f;
            float camH = camV ? rightColW * 0.75f + labelH : 0f;
            float total = scrH + depH + camH + 8f;
            float s = total > availH ? Mathf.Max(0.4f, availH / total) : 1f;
            float w = rightColW * s;
            float x = Screen.width - w - margin;
            float yy = margin;

            if (scr)
            {
                float sw = scrW * s, hh = sw / 1.5f;
                float sx = Screen.width - sw - margin;
                GUI.Label(new Rect(sx, yy, sw, labelH), (sr.led != null ? "<color=#" + Hex(sr.led.CurrentColor) + ">●</color> " : "") + sr.robotName + " 터치스크린 10.1\"  · 클릭 = 누르기 · Enter = 기본 버튼 · [M] " + (screenSize >= 2 ? "끄기" : "크게"), small);
                yy += labelH;
                var r = new Rect(sx, yy, sw, hh);
                if (sr.screen.Texture != null)
                {
                    GUI.DrawTexture(r, sr.screen.Texture, ScaleMode.StretchToFill, false);
                    var e = Event.current;
                    if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
                    {
                        sr.screen.Click((e.mousePosition.x - r.x) / r.width, (e.mousePosition.y - r.y) / r.height);
                        e.Use();
                    }
                }
                else
                {
                    GUI.Box(r, "");
                    GUI.Label(new Rect(r.x, r.y + 4, sw, 24), sr.screen.Title, screenTitle);
                    GUI.Label(new Rect(r.x + 8, r.y + 30, sw - 16, hh - 38), sr.screen.Body, screenBody);
                }
                yy += hh + 4f;
            }
            if (depV)
            {
                float hh = rightColW * 0.25f * s;
                GUI.Label(new Rect(x, yy, w, labelH), "RGB-D 깊이 (밝을수록 가까움)", small);
                yy += labelH;
                GUI.DrawTexture(new Rect(x, yy, w, hh), a.frontDepth.DepthTexture, ScaleMode.StretchToFill, false);
                yy += hh + 4f;
            }
            if (camV)
            {
                float hh = rightColW * 0.75f * s;
                GUI.Label(new Rect(x, yy, w, labelH), "정면 카메라 (머리 RGB)", small);
                yy += labelH;
                GUI.DrawTexture(new Rect(x, yy, w, hh), a.cameraView.Texture, ScaleMode.StretchToFill, false);
            }
        }

        string StatusText(RobotController a, FollowCamera fc)
        {
            var sb = new System.Text.StringBuilder();
            if (scenario != null)
            {
                string mode = scenario.Mode == ScenarioSelector.SimMode.Manual ? "수동 조작" :
                              scenario.Mode == ScenarioSelector.SimMode.Docent ? "도슨트 시나리오" : "특정 상황";
                bool robotKeys = a != null && a.drive != null && a.drive.keyboardControl;
                sb.AppendLine("<b>" + mode + "</b>  조종: " + (a != null ? a.robotName : "-") + "  카메라: " + (fc != null ? fc.ModeLabel : "-") +
                              (robotKeys ? "  <color=#7CFC9A>(방향키 = 로봇)</color>" : "  <color=#FFD27F>(방향키 = 카메라, V/F 로 로봇 조종)</color>"));
                if (fc != null && fc.mode == FollowCamera.Mode.Visitor && !string.IsNullOrEmpty(fc.PovStatus)) sb.AppendLine("  <color=#9AD8FF>" + fc.PovStatus + "</color>");
                foreach (var r in scenario.robots)
                {
                    if (r == null) continue;
                    var st = r.led != null ? r.led.Current : StatusLed.State.Off;
                    sb.AppendLine((r == a ? "▶ " : "   ") + r.robotName + " <color=#" + Hex(StatusLed.ColorOf(st)) + ">●</color> " + StatusLed.LabelOf(st) +
                                  "  배터리 " + r.battery.ToString("F0") + "%  " + r.CurrentActivity);
                }
                if (!string.IsNullOrEmpty(scenario.LastMessage)) sb.AppendLine("» " + scenario.LastMessage);
            }
            if (scenario != null && scenario.docent != null &&
                (scenario.Mode == ScenarioSelector.SimMode.Docent || (scenario.Mode == ScenarioSelector.SimMode.Situation && scenario.docent.Running)))
            {
                var d = scenario.docent;
                bool showEx = d.CurrentExhibit != null && (d.CurrentStep == DocentTour.Step.Move || d.CurrentStep == DocentTour.Step.Align || d.CurrentStep == DocentTour.Step.Explain);
                bool timed = d.CurrentStep == DocentTour.Step.Explain || d.CurrentStep == DocentTour.Step.Standby || d.CurrentStep == DocentTour.Step.Greet;
                sb.AppendLine("<b>도슨트 " + DocentTour.StepLabel(d.CurrentStep) + "</b>" + (showEx ? "  [" + (d.ExhibitIndex + 1) + "/" + d.Exhibits.Count + "] " + d.CurrentExhibit.titleKo : "") +
                              (timed && d.StepRemaining > 0f ? "  " + d.StepRemaining.ToString("F0") + " s" : ""));
                if (!string.IsNullOrEmpty(d.MotionInfo)) sb.AppendLine("  <color=#9AD8FF>이동 알고리즘: " + d.MotionInfo + "</color>");
                if (!string.IsNullOrEmpty(d.SensorLine)) sb.AppendLine("  " + d.SensorLine);
                if (!string.IsNullOrEmpty(d.DetailLine)) sb.AppendLine("  " + d.DetailLine);
                if (!string.IsNullOrEmpty(d.AnnouncementLine)) sb.AppendLine("  <color=#FFB347><b>" + d.AnnouncementLine + "</b></color>");
                if (TourMetrics.Instance != null && !string.IsNullOrEmpty(TourMetrics.Instance.Line)) sb.AppendLine("  <color=#C8E6C9>" + TourMetrics.Instance.Line + "</color>");
            }
            if (scenario != null && scenario.Mode == ScenarioSelector.SimMode.Situation && scenario.situation != null)
                sb.AppendLine("<b>상황 " + SituationScenario.Label(scenario.situation.current) + "</b>  ([2] 다음 상황 · [Esc] 끝)\n  " + scenario.situation.Info);
            if (a != null)
            {
                if (a.drive != null) sb.AppendLine("v " + a.drive.CurrentLinear.ToString("F2") + " m/s  w " + a.drive.CurrentAngular.ToString("F2") + " rad/s  주행 " + a.drive.Odometer.ToString("F1") + " m" + (a.drive.ManualOverride ? "  ** 수동 **" : ""));
                string near = float.IsInfinity(a.NearestPerson) ? "-" : a.NearestPerson.ToString("F2") + " m";
                int front = a.frontDetector != null ? a.frontDetector.VisibleCount : 0;
                int rear = a.rearDetector != null ? a.rearDetector.VisibleCount : 0;
                sb.AppendLine("가까운 사람 " + near + "  카메라 사람 정면 " + front + " · 후면 " + rear + "  충돌 " + (a.monitor != null ? a.monitor.CollisionCount : 0));
            }
            sb.Append("관람객 " + RandomWalker.All.Count + "명");
            return sb.ToString();
        }

        static string KeysText()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("<b>카메라</b>  [V] 로봇 시점  [F] 로봇 추적  [N] 촬영 모드  [T] 탑뷰  (같은 키 다시 = 자유 이동)  [C] 순환");
            sb.AppendLine("  자유 이동: 방향키·WASD·숫자패드 8/4/6/2 이동, Q/E 아래/위, Shift 빠르게, 마우스 드래그 둘러보기, 휠 앞뒤");
            sb.AppendLine("  로봇 추적/시점: 방향키·WASD = 로봇 조종, 마우스 드래그 = 시점 돌리기, 휠 = 확대");
            sb.AppendLine("<b>사람 시점</b>  [3] 투어 참가자 1인칭으로 도슨트 따라가기 (다시 3 = 끝)  [Esc]/[Space] 자동 ↔ 직접 조작 (↑↓ 걷기 · ←→ 돌기 · Shift 빠르게) · 이때 시나리오 중지는 [9]");
            sb.AppendLine("<b>센서 인식</b>  [O] 정면 카메라 객체 인식(사람·작품 상자) · 2D LiDAR 거리 지도 · 바닥 스캔선 · 사람 머리 위 거리");
            sb.AppendLine("<b>센서 작동</b>  [J] 오른쪽 아래 패널: 지금 상황(긴급 정지 · 돌진 · 둘러싸임 · 혼잡 …)에서 쓰는 센서와 값 + 3D 시야 · 거리 링");
            sb.AppendLine("<b>센서 소개</b>  [4] 센서 6종 화면 → [1]~[6] 그 센서를 쓰는 상황 실행 · [0] 전체 보기 · [Space] 다시 · [Esc] 끝");
            sb.AppendLine("<b>시뮬레이션</b>  [0] 로봇 전환  [1] 도슨트  [2] 상황 (다시 2 = 다음)  [4] 센서 소개  [Esc]/[9] 수동으로  [R] 도크로  [Space] 정지");
            sb.AppendLine("  상황: ① 작품 앞 혼잡 → 다음 작품  ② 해설 끝 이동 안내(음성·LED)  ③ 돌진 → 긴급 정지  ④ 수동 조종으로 피하기 ([B] 안전 보조)  ⑤ 배터리  ⑥ 긴급 버튼");
            sb.AppendLine("<b>Reachy 2 인포데스크</b>  [5] 화면 전환: ARI 기본 → Reachy 눈 | 관람객 시점 → 인포데스크 전경 (로비에서 팜플렛 전달, 관람객 무리 자동 입장)");
            sb.AppendLine("<b>촬영</b>  [F11] 사진  [Shift+F11] 고해상도 사진  [F12] 영상 녹화 시작/끝  → 프로젝트/SimCaptures/ (메뉴 DCS ▸ 촬영 ▸ 촬영 보관함)");
            sb.Append("<b>기타</b>  [P] 관람객 일시정지  [Enter] 터치스크린 버튼(출발·질문·설문)  [L] 경로·waypoint 보이기/숨기기  [ / ] 배속 (×0.5~×8)");
            return sb.ToString();
        }
    }
}

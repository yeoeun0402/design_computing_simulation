// DCS: 센서 작동 패널 (키 J, 2026-11-30)
//   도슨트 투어(키 1) · 특정 상황(키 2) 중에 "지금 어떤 센서가 무엇을 하고 있는지"를 오른쪽 아래에 정리하고,
//   주요 상황(긴급 정지 · 돌진 · 둘러싸임 · 작품 앞 혼잡 · 길 요청 · 배터리 · 도킹)에는 제목과 판단 근거를 크게 보여 준다.
//   3D: 지금 주로 쓰는(●) 센서의 시야 부채꼴, LiDAR 안전 거리 링(사람이 들어온 링은 굵게, 0.5 m 는 깜빡), 가장 가까운 사람까지 선
//   [J] 켜기/끄기 (기본 켜짐). 센서 소개(키 4) 중이거나 [H] 로 화면 정보를 숨기면 안 보임.
//   Play 하면 씬에 자동으로 붙는다 (씬 수정 없음).
using UnityEngine;

namespace ARILab
{
    public class SensorActivityPanel : MonoBehaviour
    {
        public static bool Show = true;
        /// <summary>영상 촬영(CaptureDirector) 중 화면 정보가 꺼져 있어도 이 패널은 보이기 (아래 키 안내 줄이 없으므로 맨 아래 여백만)</summary>
        public static bool ForceShow;
        public static float PanelWidth { get { return Mathf.Clamp(Screen.width * 0.24f, 320f, 420f); } }
        [Tooltip("3D 표시 (시야 부채꼴 · 거리 링)")] public bool show3D = true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SceneQuery.FindFirst<ScenarioSelector>() == null) return;
            if (SceneQuery.FindFirst<SensorActivityPanel>() != null) return;
            new GameObject("SensorActivityPanel (센서 작동, 키 J)").AddComponent<SensorActivityPanel>();
        }

        ScenarioSelector sel;
        SimHUD hud;
        SensorVizKit kit;
        GUIStyle head, body, small, key;
        int styleH = -1;

        // 0 정면 RGB · 1 깊이 · 2 후면 · 3 LiDAR · 4 LED · 5 터치
        static readonly string[] Names = { "정면 RGB 카메라", "깊이 카메라", "후면 카메라", "2D LiDAR", "LED", "터치스크린" };
        static readonly Color[] Colors =
        {
            new Color(0.30f, 0.80f, 1f), new Color(0.62f, 0.55f, 1f), new Color(1f, 0.75f, 0.25f),
            new Color(1f, 0.35f, 0.35f), new Color(0.35f, 1f, 0.45f), new Color(0.85f, 0.55f, 1f),
        };

        void Update()
        {
            if (InputCompat.Down(KeyCode.J)) Show = !Show;
        }

        void OnDestroy() { if (kit != null) kit.Destroy(); }

        RobotController Robot
        {
            get
            {
                if (sel == null) sel = SceneQuery.FindFirst<ScenarioSelector>();
                if (sel == null) return null;
                return sel.ScenarioRobot != null ? sel.ScenarioRobot : sel.Active;
            }
        }

        bool Visible
        {
            get
            {
                if (ForceShow) return !SensorShowcase.Active;
                if (!Show || SensorShowcase.Active || SimHUD.CaptureMinimal) return false;
                if (hud == null) hud = SceneQuery.FindFirst<SimHUD>();
                return hud == null || hud.show;
            }
        }

        // ============================================================ 지금 상황 판단
        struct Ctx
        {
            public string title, why;   // 제목 · 판단 근거
            public Color tone;
            public bool key;            // 주요 상황 (제목 강조)
            public int[] use;           // 센서별 0 안 씀 · 1 보조 · 2 주로
        }

        Ctx Context(RobotController r)
        {
            var c = new Ctx { tone = new Color(0.55f, 0.75f, 1f), use = new[] { 0, 0, 0, 1, 1, 0 } };
            var nav = r.GetComponent<ARINavigator>();
            var d = sel != null ? sel.docent : null;
            bool docent = d != null && d.Running && d.Robot == r;
            var sit = sel != null && sel.situation != null && sel.situation.Running && sel.Mode == ScenarioSelector.SimMode.Situation ? sel.situation : null;
            string ann = docent ? d.AnnouncementLine ?? "" : "";

            if (nav != null && nav.EmergencyActive || r.EmergencyLatched)
            {
                bool rush = nav != null && nav.RushDetected;
                c.title = rush ? "긴급 정지 — 관람객 돌진" : "긴급 정지";
                c.why = nav != null && !string.IsNullOrEmpty(nav.EmergencyReason) ? nav.EmergencyReason : r.EmergencyLatched ? "긴급 정지 버튼" : "0.5 m 안에 사람";
                c.tone = new Color(1f, 0.3f, 0.3f); c.key = true;
                c.use = new[] { 2, 1, 0, 2, 2, 1 };
                return c;
            }
            if (nav != null && nav.RushDetected)
            {
                c.title = "돌진 감지"; c.why = "다가오는 속도 " + nav.PersonApproachSpeed.ToString("F1") + " m/s (LiDAR 거리 변화)";
                c.tone = new Color(1f, 0.6f, 0.2f); c.key = true; c.use = new[] { 2, 1, 0, 2, 1, 0 };
                return c;
            }
            if (nav != null && nav.Surrounded)
            {
                c.title = "둘러싸임 — 길 요청"; c.why = "사람 때문에 " + nav.PeopleBlockedTime.ToString("F0") + " s 못 감 · 앞쪽 막힌 구역 " + nav.BlockedSectors + "/5";
                c.tone = new Color(1f, 0.65f, 0.2f); c.key = true; c.use = new[] { 2, 1, 0, 2, 2, 1 };
                return c;
            }
            if (ann.Contains(RobotVoice.CrowdSkipText))
            {
                c.title = "작품 앞 혼잡 → 다음 작품 먼저"; c.why = "정면 카메라로 센 작품 앞 인원 " + d.LastCrowdCount + "명 (기준 5명)";
                c.tone = new Color(1f, 0.65f, 0.2f); c.key = true; c.use = new[] { 2, 1, 0, 1, 2, 2 };
                return c;
            }
            if (docent && d.DepartNoticeActive)
            {
                c.title = "해설 끝 · 주변 붐빔 → 길 요청"; c.why = "음성 + LED 주황/초록 깜빡임, 길이 열리면 출발";
                c.tone = new Color(1f, 0.65f, 0.2f); c.key = true; c.use = new[] { 2, 0, 0, 2, 2, 1 };
                return c;
            }
            if (r.battery < 20f)
            {
                c.title = "배터리 부족"; c.why = "배터리 " + r.battery.ToString("F0") + " % → 주의 LED · 복귀 안내";
                c.tone = new Color(1f, 0.65f, 0.2f); c.key = true; c.use = new[] { 0, 0, 0, 1, 2, 2 };
                return c;
            }
            if (docent)
            {
                c.title = "도슨트 " + DocentTour.StepLabel(d.CurrentStep);
                c.use = Use(d.CurrentStep, r);
                c.why = StepWhy(d, nav);
                c.key = d.CurrentStep == DocentTour.Step.Docking;
                if (c.key) c.tone = new Color(0.5f, 0.8f, 1f);
                return c;
            }
            if (sit != null)
            {
                c.title = SituationScenario.Label(sit.current);
                c.why = "";
                if (sit.current == SituationScenario.Situation.ManualAvoid) c.use = new[] { 1, 2, 0, 2, 1, 0 };
                return c;
            }
            c.title = r.IsDocked ? "도크에서 충전 중" : "수동 조작";
            c.why = "";
            c.use = r.IsDocked ? new[] { 0, 0, 0, 0, 2, 1 } : new[] { 1, 1, 0, 2, 1, 0 };
            return c;
        }

        /// <summary>도슨트 단계별 센서 사용 (DocentTour 의 발표자료 표 + 깊이 카메라는 이동할 때 LiDAR 와 합쳐 씀)</summary>
        static int[] Use(DocentTour.Step s, RobotController r)
        {
            switch (s)
            {
                case DocentTour.Step.Standby: return new[] { 0, 0, 0, 0, 1, 2 };
                case DocentTour.Step.Depart: return new[] { 0, 1, 1, 2, 0, 0 };
                case DocentTour.Step.Gather: return new[] { 1, 0, 0, 2, 0, 0 };
                case DocentTour.Step.Greet: return new[] { 2, 0, 0, 1, 1, 2 };
                case DocentTour.Step.Move: return new[] { 2, 2, 2, 2, 1, 0 };
                case DocentTour.Step.Align: return new[] { 2, 1, 0, 1, 0, 0 };
                case DocentTour.Step.Explain: return new[] { 1, 0, 0, 0, 1, 2 };
                case DocentTour.Step.Farewell: return new[] { 1, 0, 2, 2, 0, 2 };
                case DocentTour.Step.Return: return new[] { 2, 2, 0, 2, 0, 0 };
                case DocentTour.Step.Docking: return new[] { 0, 0, 2, 2, 1, 1 };
            }
            return new[] { 0, 0, 0, 0, 0, 0 };
        }

        static string StepWhy(DocentTour d, ARINavigator nav)
        {
            switch (d.CurrentStep)
            {
                case DocentTour.Step.Gather: return "모인 인원 " + d.PeopleCounted + " / " + d.TourSize + "명";
                case DocentTour.Step.Move:
                case DocentTour.Step.Return:
                    if (nav != null && nav.CurrentPhase == ARINavigator.Phase.WaitGroup) return "후면 카메라: 참가자가 뒤처져 기다리는 중";
                    if (nav != null && nav.ApfActive) return "사람이 1.5 m 안 → 피해서 이동 (APF)";
                    return string.IsNullOrEmpty(d.MotionInfo) ? "" : d.MotionInfo;
                case DocentTour.Step.Docking: return "후면 카메라로 도크 표식을 보며 후진 결합";
                case DocentTour.Step.Explain: return d.CurrentExhibit != null ? "해설: " + d.CurrentExhibit.titleKo : "";
            }
            return "";
        }

        /// <summary>센서별 지금 값 (짧게)</summary>
        static string Live(int i, RobotController r)
        {
            switch (i)
            {
                case 0: return r.frontDetector != null ? "사람 " + r.frontDetector.VisibleCount + "명" : "-";
                case 1:
                    if (r.frontDepth == null || !r.frontDepth.Ready) return "-";
                    return r.frontDepth.MinRange >= r.frontDepth.maxRange - 0.05f ? "앞 막힘 없음" : "앞 " + r.frontDepth.MinRange.ToString("F1") + " m";
                case 2: return r.rearDetector != null ? "뒤 사람 " + r.rearDetector.VisibleCount + "명" : "-";
                case 3:
                {
                    float d = r.NearestPerson;
                    if (float.IsInfinity(d) || d > 20f) return "주변 사람 없음";
                    string col = d < 0.5f ? "ff5a5a" : d < 1f ? "ff9a1a" : d < 1.5f ? "ffe14d" : "d8dee6";
                    return "<color=#" + col + ">사람 " + d.ToString("F2") + " m</color>";
                }
                case 4:
                    if (r.led == null) return "-";
                    Color c = r.led.Current == StatusLed.State.Idle ? new Color(0.6f, 0.65f, 0.72f) : StatusLed.ColorOf(r.led.Current);
                    return "<color=#" + ColorUtility.ToHtmlStringRGB(c) + ">● " + StatusLed.LabelOf(r.led.Current) + "</color>";
                case 5: return r.screen != null && r.screen.Page != null ? r.screen.Page.title : "-";
            }
            return "";
        }

        // ============================================================ 3D
        void LateUpdate()
        {
            var r = Robot;
            bool on = Visible && show3D && r != null;
            if (!on) { if (kit != null) { kit.Begin(); kit.End(); } return; }
            if (kit == null) kit = new SensorVizKit("SensorActivity_Viz");
            var c = Context(r);
            bool running = sel != null && sel.Mode != ScenarioSelector.SimMode.Manual;
            kit.Begin();
            if (running || c.key || r.NearestPerson < 1.5f)
            {
                Vector3 f = NavMath.Flat(r.transform.forward).normalized;
                if (c.use[0] == 2 && r.frontDetector != null)
                    kit.Fan(NavMath.Flat(r.frontDetector.transform.position) + Vector3.up * 0.04f, NavMath.Flat(r.frontDetector.transform.forward), 62f, 4.0f, Alpha(Colors[0], 0.07f), Alpha(Colors[0], 0.6f), 0.018f);
                if (c.use[2] == 2 && r.rearDetector != null)
                    kit.Fan(NavMath.Flat(r.rearDetector.transform.position) + Vector3.up * 0.04f, NavMath.Flat(r.rearDetector.transform.forward), 163f, 3.0f, Alpha(Colors[2], 0.06f), Alpha(Colors[2], 0.55f), 0.018f);
                if (c.use[1] == 2 && r.frontDepth != null)
                    kit.Fan(NavMath.Flat(r.frontDepth.transform.position) + Vector3.up * 0.05f, f, 87f, 1.8f, Alpha(Colors[1], 0.07f), Alpha(Colors[1], 0.55f), 0.015f);
                if (c.use[3] >= 1)
                {
                    SensorShowcase.SafetyRings(r, kit, r.NearestPerson, c.key ? 1f : 0.7f);
                    if (c.key || r.NearestPerson < 1.5f) SensorShowcase.NearestPersonLine(r, kit);
                }
            }
            kit.End();
        }

        static Color Alpha(Color c, float a) { c.a = a; return c; }

        static readonly System.Text.RegularExpressions.Regex Tags = new System.Text.RegularExpressions.Regex("<[^>]+>");

        /// <summary>칸보다 길면 뒤를 "…" 로 줄임 (예: 터치스크린 화면 제목)</summary>
        string Fit(string text, float width)
        {
            if (string.IsNullOrEmpty(text) || body.CalcSize(new GUIContent(text)).x <= width) return text;
            string plain = Tags.Replace(text, "");
            int n = plain.Length;
            while (n > 1 && body.CalcSize(new GUIContent(plain.Substring(0, n) + "…")).x > width) n--;
            return plain.Substring(0, n).TrimEnd() + "…";
        }

        // ============================================================ 패널 (오른쪽 아래)
        void Styles()
        {
            int fs = Mathf.Clamp(Mathf.RoundToInt(Screen.height / 78f), 11, 17);
            if (head != null && styleH == fs) return;
            styleH = fs;
            var f = ARIFonts.Korean;
            head = new GUIStyle(GUI.skin.label) { fontSize = fs + 3, fontStyle = FontStyle.Bold, richText = true, wordWrap = true };
            body = new GUIStyle(GUI.skin.label) { fontSize = fs, richText = true, wordWrap = false, clipping = TextClipping.Overflow, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(0, 0, 0, 0) };
            small = new GUIStyle(GUI.skin.label) { fontSize = fs - 1, richText = true, wordWrap = true };
            key = new GUIStyle(GUI.skin.label) { fontSize = fs - 1, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, richText = true };
            foreach (var s in new[] { head, body, small, key }) { s.normal.textColor = Color.white; if (f != null) s.font = f; }
        }

        void OnGUI()
        {
            var r = Robot;
            if (!Visible || r == null) return;
            Styles();
            var c = Context(r);
            float w = PanelWidth;
            float inner = w - 28f;
            // 글자 높이는 실제 글꼴로 재서 (한글 글꼴은 줄 높이가 커서 고정값이면 위아래가 잘림)
            float headerH = small.CalcHeight(new GUIContent("센서 작동 [J]"), inner) + 2f;
            float lineH = body.CalcHeight(new GUIContent("가 Ag"), 1000f);
            float rowH = Mathf.Max(24f, lineH + 8f);
            float titleH = head.CalcHeight(new GUIContent((c.key ? "⚠ " : "") + c.title), inner - 10f);
            float whyH = string.IsNullOrEmpty(c.why) ? 0f : small.CalcHeight(new GUIContent(c.why), inner) + 4f;
            float h = 10f + headerH + titleH + 2f + whyH + 8f + rowH * Names.Length + 10f;

            // 자리: 오른쪽 아래 (맨 아래 키 안내 줄 위). 오른쪽 열에 카메라 영상(G)을 켰으면 그 왼쪽으로
            float bottomBar = ForceShow ? Screen.height * 0.02f - 4f : 42f + 8f;
            float x = ForceShow ? Screen.width - w - Screen.height * 0.02f : Screen.width - w - 8f;
            if (!ForceShow && hud != null && hud.showCamera) x -= Mathf.Clamp(Screen.width * 0.26f, 200f, 300f) + 8f;
            var rect = new Rect(x, Screen.height - bottomBar - h - 4f, w, h);

            SensorVizKit.Fill(rect, new Color(0.04f, 0.05f, 0.07f, 0.84f));
            SensorVizKit.Fill(new Rect(rect.x, rect.y, 4f, rect.height), c.tone);
            float y = rect.y + 10f, x0 = rect.x + 14f;
            GUI.Label(new Rect(x0, y, inner, headerH), "<color=#9aa4b2><b>센서 작동</b>  [J] 숨기기</color>", small);
            y += headerH;
            if (c.key)
            {
                float blink = c.tone.r > 0.9f && c.tone.g < 0.4f ? 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 8f) : 1f;
                SensorVizKit.Fill(new Rect(x0 - 6f, y, inner + 10f, titleH + 2f), new Color(c.tone.r * 0.4f, c.tone.g * 0.4f, c.tone.b * 0.4f, 0.9f * blink));
            }
            GUI.Label(new Rect(x0, y + 1f, inner - 10f, titleH), (c.key ? "⚠ " : "") + c.title, head);
            y += titleH + 2f;
            if (whyH > 0f) { GUI.Label(new Rect(x0, y, inner, whyH), "<color=#c9d1db>" + c.why + "</color>", small); y += whyH; }
            y += 8f;
            float nameX = x0 + 28f, nameW = inner * 0.44f;
            float liveX = nameX + nameW + 6f, liveW = rect.xMax - 10f - liveX;
            for (int i = 0; i < Names.Length; i++)
            {
                int u = c.use[i];
                var row = new Rect(x0 - 6f, y, inner + 10f, rowH - 2f);
                if (u == 2) SensorVizKit.Fill(row, new Color(Colors[i].r, Colors[i].g, Colors[i].b, 0.18f));
                // 사용 표시: ● 주로 = 색 채움 · ○ 보조 = 흐린 색 · 안 씀 = 회색 (글자 대신 사각형 · 점으로 그려 줄 맞춤 문제 없음)
                var chip = new Rect(x0, y + (rowH - 2f - 18f) * 0.5f, 18f, 18f);
                SensorVizKit.Fill(chip, u == 2 ? Colors[i] : u == 1 ? Alpha(Colors[i], 0.45f) : new Color(1f, 1f, 1f, 0.1f));
                if (u > 0)
                {
                    GUI.color = u == 2 ? new Color(0.05f, 0.05f, 0.08f) : Color.white;
                    GUI.DrawTexture(new Rect(chip.x + 4f, chip.y + 4f, 10f, 10f), SensorVizKit.Dot);
                    GUI.color = Color.white;
                }
                var cell = new Rect(nameX, y, nameW, rowH - 2f);
                string nm = u == 0 ? "<color=#6c7480>" + Names[i] + "</color>" : u == 2 ? "<b>" + Names[i] + "</b>" : Names[i];
                GUI.Label(cell, nm, body);
                string live = u == 0 ? "<color=#6c7480>쉬는 중</color>" : Live(i, r);
                GUI.Label(new Rect(liveX, y, liveW, rowH - 2f), Fit(live, liveW), body);
                y += rowH;
            }
        }
    }
}

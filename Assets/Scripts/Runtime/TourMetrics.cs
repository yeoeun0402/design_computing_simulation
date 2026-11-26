// ARI Unity Lab - TourMetrics: 도슨트 투어 한 회차의 안전 지표 측정 (2026-11-12, 포스터 Result 수치용)
//   씬에 따로 붙일 필요 없음 — Play 를 누르면 자동으로 생긴다 (RuntimeInitializeOnLoadMethod).
//   도슨트 투어(키 1 · 키 3 · 키 2 상황)가 시작되면 측정을 시작하고, 끝나면(Running → false) 결과를
//     Console 에 한 줄 요약 + 프로젝트 폴더 Results/ARI_tour_metrics.csv 에 한 줄 추가한다.
//
//   거리 정의 (매 프레임, 위에서 본 수평 거리)
//     표면 간 거리 = (로봇 중심 ↔ 사람 중심) − 로봇 반지름(ARINavigator.robotRadius, 0.3 m) − 사람 반지름(CapsuleCollider, 어른 0.25 · 어린이 0.2 m)
//     → 0 이하면 몸이 닿은 것. 포스터의 "사람과의 최소 거리" 는 이 값의 최솟값.
//   제외: 터치스크린을 쓰러 일부러 다가온 참가자(출발 버튼 · 설문, RandomWalker.allowCloseToRobot) — 의도된 접근
//   함께 기록: 로봇이 움직이는 중의 최소 거리, 0.5 m 안 근접 횟수, 몸 닿음 횟수, 긴급 정지 횟수, 충돌 횟수(CollisionMonitor), 소요 시간
//   시뮬레이션 배속을 크게 올리면(×4 이상) 프레임 사이에 사람이 많이 움직여 최솟값을 놓칠 수 있으니 ×1~×2 권장.
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace ARILab
{
    public class TourMetrics : MonoBehaviour
    {
        public static TourMetrics Instance { get; private set; }

        [Tooltip("이 거리(표면 간) 안으로 들어오면 근접 1회로 셈 m")]
        public float closeThreshold = 0.5f;
        [Tooltip("로봇이 움직이는 중으로 보는 속도 m/s")]
        public float movingSpeed = 0.05f;

        public bool Recording { get; private set; }
        /// <summary>HUD 용 한 줄 (측정 중이면 실시간, 끝나면 마지막 결과)</summary>
        public string Line { get; private set; } = "";
        public string LastSummary { get; private set; } = "";

        DocentTour docent;
        SituationScenario situation;
        float searchTimer;

        // 한 회차 값
        RobotController robot;
        string label;
        float startTime, minSurface, minSurfaceMoving, minCenter;
        string minWho = "-", minWhere = "-";
        int closeEvents, contactEvents, emergencyStops, collisionsAtStart, visitorsMax;
        bool wasClose, wasContact, wasEmergency;
        readonly System.Collections.Generic.HashSet<RandomWalker> closeNow = new System.Collections.Generic.HashSet<RandomWalker>();
        readonly System.Collections.Generic.HashSet<RandomWalker> contactNow = new System.Collections.Generic.HashSet<RandomWalker>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (Instance != null) return;
            var go = new GameObject("TourMetrics");
            go.AddComponent<TourMetrics>();
        }

        void Awake() { Instance = this; }
        void OnDestroy() { if (Instance == this) Instance = null; }

        void LateUpdate()
        {
            if (docent == null || situation == null)
            {
                searchTimer -= Time.unscaledDeltaTime;
                if (searchTimer <= 0f)
                {
                    searchTimer = 1f;
                    if (docent == null) { var d = SceneQuery.FindAll<DocentTour>(); if (d.Count > 0) docent = d[0]; }
                    if (situation == null) { var s = SceneQuery.FindAll<SituationScenario>(); if (s.Count > 0) situation = s[0]; }
                }
                if (docent == null) return;
            }
            bool running = docent.Running && docent.Robot != null;
            if (running && !Recording) Begin();
            else if (!running && Recording) End();
            if (Recording) Sample();
        }

        void Begin()
        {
            robot = docent.Robot;
            label = situation != null && situation.Running ? "상황 " + SituationScenario.Label(situation.current) : "도슨트 투어";
            startTime = Time.time;
            minSurface = minSurfaceMoving = minCenter = float.PositiveInfinity;
            minWho = minWhere = "-";
            closeEvents = contactEvents = emergencyStops = visitorsMax = 0;
            wasEmergency = false;
            closeNow.Clear(); contactNow.Clear();
            collisionsAtStart = robot.monitor != null ? robot.monitor.CollisionCount : 0;
            Recording = true;
            Debug.Log("[TourMetrics] 측정 시작: " + robot.robotName + " · " + label);
        }

        void Sample()
        {
            if (robot == null) { Recording = false; return; }
            float robotR = docent.Nav != null ? docent.Nav.robotRadius : 0.3f;
            Vector3 rp = NavMath.Flat(robot.transform.position);
            bool moving = robot.drive != null && Mathf.Abs(robot.drive.CurrentLinear) > movingSpeed;
            int n = 0;
            foreach (var w in RandomWalker.All)
            {
                if (w == null || !w.isActiveAndEnabled) continue;
                n++;
                bool intended = w.allowCloseToRobot;     // 터치스크린을 쓰러 온 참가자
                float pr = 0.25f;
                var cap = w.GetComponent<CapsuleCollider>();
                if (cap != null) pr = cap.radius * Mathf.Max(Mathf.Abs(w.transform.lossyScale.x), Mathf.Abs(w.transform.lossyScale.z));
                float center = NavMath.Flat(w.transform.position - rp).magnitude;
                float surface = center - robotR - pr;
                if (intended) { closeNow.Remove(w); contactNow.Remove(w); continue; }
                if (surface < minSurface)
                {
                    minSurface = surface; minCenter = center; minWho = w.name;
                    minWhere = DocentTour.StepLabel(docent.CurrentStep) + (docent.CurrentExhibit != null ? " · " + docent.CurrentExhibit.titleKo : "");
                }
                if (moving && surface < minSurfaceMoving) minSurfaceMoving = surface;
                // 들어올 때 한 번씩 셈 (사람별)
                if (surface < closeThreshold) { if (closeNow.Add(w)) closeEvents++; }
                else if (surface > closeThreshold + 0.1f) closeNow.Remove(w);
                if (surface <= 0f) { if (contactNow.Add(w)) contactEvents++; }
                else if (surface > 0.05f) contactNow.Remove(w);
            }
            visitorsMax = Mathf.Max(visitorsMax, n);
            bool em = docent.Nav != null && docent.Nav.EmergencyActive;
            if (em && !wasEmergency) emergencyStops++;
            wasEmergency = em;
            Line = "측정 중 · 사람과 최소 거리 " + Fmt(minSurface) + " m (이동 중 " + Fmt(minSurfaceMoving) + " m) · 0.5 m 안 " + closeEvents + "회 · 닿음 " + contactEvents + "회 · 긴급 정지 " + emergencyStops + "회";
        }

        void End()
        {
            Recording = false;
            if (robot == null) return;
            float dur = Time.time - startTime;
            int collisions = (robot.monitor != null ? robot.monitor.CollisionCount : 0) - collisionsAtStart;
            bool completed = docent.CurrentStep == DocentTour.Step.Done;
            LastSummary = label + (completed ? " 완료" : " 중단") + " · 소요 " + (dur / 60f).ToString("F1") + "분 · 사람과 최소 거리(표면 간) " + Fmt(minSurface) + " m" +
                          " [중심 간 " + Fmt(minCenter) + " m, " + minWho + ", " + minWhere + "] · 로봇 이동 중 최소 " + Fmt(minSurfaceMoving) + " m · 0.5 m 안 근접 " + closeEvents + "회 · 몸 닿음 " + contactEvents + "회 · 긴급 정지 " + emergencyStops + "회 · 충돌(CollisionMonitor) " + collisions + "회";
            Line = "지난 측정: " + LastSummary;
            Debug.Log("[TourMetrics] " + LastSummary);
            WriteCsv(completed, dur, collisions);
        }

        static string Fmt(float v) { return float.IsInfinity(v) ? "-" : v.ToString("F2", CultureInfo.InvariantCulture); }

        void WriteCsv(bool completed, float dur, int collisions)
        {
            try
            {
                string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Results"));
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "ARI_tour_metrics.csv");
                bool header = !File.Exists(path);
                var sb = new StringBuilder();
                if (header) sb.AppendLine("datetime,robot,run,completed,duration_min,visitors,min_surface_m,min_center_m,min_person,min_where,min_surface_moving_m,close_lt_0.5m,contacts,emergency_stops,collisions,time_scale");
                sb.Append(System.DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")).Append(',')
                  .Append(Csv(robot.robotName)).Append(',').Append(Csv(label)).Append(',').Append(completed ? "1" : "0").Append(',')
                  .Append((dur / 60f).ToString("F2", CultureInfo.InvariantCulture)).Append(',').Append(visitorsMax).Append(',')
                  .Append(Fmt(minSurface)).Append(',').Append(Fmt(minCenter)).Append(',').Append(Csv(minWho)).Append(',').Append(Csv(minWhere)).Append(',')
                  .Append(Fmt(minSurfaceMoving)).Append(',').Append(closeEvents).Append(',').Append(contactEvents).Append(',')
                  .Append(emergencyStops).Append(',').Append(collisions).Append(',').Append(Time.timeScale.ToString("F1", CultureInfo.InvariantCulture)).AppendLine();
                File.AppendAllText(path, sb.ToString(), new UTF8Encoding(header));
                Debug.Log("[TourMetrics] 저장: " + path);
            }
            catch (System.Exception e) { Debug.LogWarning("[TourMetrics] CSV 저장 실패: " + e.Message); }
        }

        static string Csv(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.IndexOfAny(new[] { ',', '"', '\n' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }
    }
}

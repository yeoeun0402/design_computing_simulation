// ARI Unity Lab - SensorShowcase: 센서 소개 모드 (키 4, 2026-11-25)
//   아리를 천천히 돌아보며 어디에 어떤 센서가 달려 있는지 · 어느 단계에서 쓰는지 보여 준다.
//     전체 보기 → 정면 RGB 카메라 → RGB-D 깊이 카메라 → 후면 카메라 → 2D LiDAR → LED → 터치스크린 → (반복)
//   - 화면: 센서 위치 점 + 이름표, 오른쪽 카드 (제원 · 하는 일 · 작동 단계 ●주로 ○보조 · 지금 값)
//   - 3D : 카메라 시야(부채꼴 · 시야 사각뿔), LiDAR 360° 스캔 점과 안전 거리 링 (0.5 긴급 · 1.0 주의 · 1.5 회피)
//   - 도슨트 투어 중에 켜면 지금 단계가 카드에 강조된다 (로봇은 투어를 계속한다)
//   키: [4] 켜기/끄기 · [Tab] 다음 센서 · [Shift+Tab] 이전 · [Space] 자동 넘김 멈춤/계속
//   Play 하면 씬에 자동으로 붙는다 (씬 수정 없음). 켜는 동안 FollowCamera 는 잠시 꺼지고, 끄면 원래 시점으로 돌아간다.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ARILab
{
    public class SensorShowcase : MonoBehaviour
    {
        public static bool Active { get; private set; }

        [Tooltip("전체 보기 시간 s")] public float overviewSeconds = 9f;
        [Tooltip("센서 하나 보여주는 시간 s")] public float sensorSeconds = 8f;
        [Tooltip("카메라 이동 부드러움 (클수록 빨리 따라감)")] public float cameraSmooth = 2.2f;

        // ------------------------------------------------------------ 자동으로 씬에 붙이기
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SceneQuery.FindFirst<ScenarioSelector>() == null) return;
            if (SceneQuery.FindFirst<SensorShowcase>() != null) return;
            new GameObject("SensorShowcase (센서 소개, 키 4)").AddComponent<SensorShowcase>();
        }

        enum Viz { CameraFov, Lidar, Led, Screen }

        class Item
        {
            public string name, spec, role, example;
            public Color color;
            public Viz viz;
            public float hfov, vfov, range;
            public string[] uses;              // 11칸: ①~⑩ + 긴급, "●" 주로 · "○" 보조 · "" 안 씀
            public Vector3 camOffset;          // 로봇 기준 (오른쪽, 위, 앞) m
            public System.Func<Transform> anchor;
            public System.Func<string> live;
        }

        static readonly string[] StepNames = { "① 대기", "② 출발", "③ 집결", "④ 맞이", "⑤ 이동", "⑥ 정렬", "⑦ 해설", "⑧ 배웅", "⑨ 복귀", "⑩ 도킹", "긴급 정지" };

        ScenarioSelector selector;
        RobotController robot;
        FollowCamera fc;
        bool fcWasEnabled;
        FollowCamera.Mode fcMode;
        bool hudMinimalWas, hudHintWas, sensorViewWas;
        Camera cam;
        readonly List<Item> items = new List<Item>();
        int index = -1;                       // -1 = 전체 보기
        float stageTime;
        bool autoAdvance = true;
        float orbitT;

        // 3D 표시
        GameObject vizRoot;
        LineRenderer frustumLine, arcLine, scanLine;
        readonly List<LineRenderer> rings = new List<LineRenderer>();
        MeshFilter fanFilter; MeshRenderer fanRenderer; Mesh fanMesh;
        Material fanMat;

        // GUI
        GUIStyle cardStyle, titleStyle, bodyStyle, smallStyle, chipStyle, tagStyle, hintStyle;
        Texture2D dotTex;
        readonly List<Vector3> tmp = new List<Vector3>();

        void Update()
        {
            if (InputCompat.Down(KeyCode.Alpha4)) { if (Active) Exit(); else Enter(); }
            if (!Active) return;
            if (robot == null || cam == null) { Exit(); return; }
            bool shift = InputCompat.Held(KeyCode.LeftShift) || InputCompat.Held(KeyCode.RightShift);
            if (InputCompat.Down(KeyCode.Tab)) Go(shift ? index - 1 : index + 1);
            if (InputCompat.Down(KeyCode.Space)) autoAdvance = !autoAdvance;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            stageTime += dt;
            orbitT += dt;
            if (autoAdvance && stageTime > (index < 0 ? overviewSeconds : sensorSeconds)) Go(index + 1);
        }

        void Go(int i)
        {
            int n = items.Count;
            if (i > n - 1) i = -1;
            if (i < -1) i = n - 1;
            index = i; stageTime = 0f;
            BuildViz();
        }

        // ============================================================ 켜기 · 끄기
        void Enter()
        {
            selector = SceneQuery.FindFirst<ScenarioSelector>();
            robot = selector != null && selector.Active != null ? selector.Active : SceneQuery.FindFirst<RobotController>();
            cam = Camera.main;
            if (robot == null || cam == null) { Debug.LogWarning("[센서 소개] 로봇 또는 카메라가 없습니다"); return; }
            fc = cam.GetComponent<FollowCamera>();
            if (fc != null) { fcWasEnabled = fc.enabled; fcMode = fc.mode; fc.enabled = false; }
            hudMinimalWas = SimHUD.CaptureMinimal; hudHintWas = SimHUD.HideHint; sensorViewWas = SensorView.Show;
            SimHUD.CaptureMinimal = true; SimHUD.HideHint = true; SensorView.Show = false;
            BuildItems();
            vizRoot = new GameObject("SensorShowcase_Viz");
            Active = true; autoAdvance = true; orbitT = 0f;
            Go(-1);
            Debug.Log("[센서 소개] " + robot.robotName + " 센서 소개 시작 ([Tab] 다음 · [Space] 자동 넘김 · [4] 끝)");
        }

        void Exit()
        {
            Active = false;
            if (vizRoot != null) Destroy(vizRoot);
            vizRoot = null; frustumLine = arcLine = scanLine = null; rings.Clear(); fanFilter = null; fanRenderer = null;
            SimHUD.CaptureMinimal = hudMinimalWas; SimHUD.HideHint = hudHintWas; SensorView.Show = sensorViewWas;
            if (fc != null)
            {
                fc.enabled = fcWasEnabled;
                // 지금 카메라 자리에서 원래 시점으로 이어지게 (같은 모드면 SetMode 가 무시하므로 한 번 바꿨다가 돌아감)
                fc.SetMode(fcMode == FollowCamera.Mode.Free ? FollowCamera.Mode.Follow : FollowCamera.Mode.Free);
                fc.SetMode(fcMode);
            }
            Debug.Log("[센서 소개] 끝");
        }

        void OnDisable() { if (Active) Exit(); }

        // ============================================================ 센서 목록
        Transform Find(string n, Transform fallback) { var t = robot != null ? NavMath.FindDeep(robot.transform, n) : null; return t != null ? t : fallback; }

        void BuildItems()
        {
            items.Clear();
            var r = robot;
            Transform head = r.frontDetector != null ? r.frontDetector.transform : Find("head_front_camera_link", r.transform);
            Transform depth = r.frontDepth != null ? r.frontDepth.transform : Find("torso_front_camera_link", r.transform);
            Transform rear = r.rearDetector != null ? r.rearDetector.transform : Find("torso_back_camera_pose_frame", r.transform);
            Transform lidar = r.lidar != null ? r.lidar.transform : r.transform;
            Transform ear = Find("ear_led_left_frame", head);
            Transform scr = Find("torso_touchscreen_display_link", depth);

            items.Add(new Item
            {
                name = "정면 RGB 카메라", spec = "머리 · 시야 62° · 8 m", color = new Color(0.30f, 0.80f, 1f),
                role = "사람과 작품을 알아봄. 모인 인원을 세고, 해설할 때 관람객이 있는 쪽으로 몸과 고개를 돌림",
                example = "집결: 인원 세기 · 이동: 다음 작품 앞 혼잡(5명 이상) 감지 · 해설: 관람객 방향 찾기",
                viz = Viz.CameraFov, hfov = 62f, vfov = 46f, range = 8f, camOffset = new Vector3(0.95f, 1.75f, 1.55f),
                uses = new[] { "", "", "○", "●", "●", "●", "○", "○", "●", "", "●" }, anchor = () => head,
                live = () => r.frontDetector != null ? "지금 정면 카메라에 사람 " + r.frontDetector.VisibleCount + "명" : "",
            });
            items.Add(new Item
            {
                name = "RGB-D 깊이 카메라 (D435i)", spec = "가슴 · 시야 87° × 58° · 6 m", color = new Color(0.55f, 0.55f, 1f),
                role = "앞쪽을 3D 거리로 봄. LiDAR(바닥 30 cm 높이)가 못 보는 다이 모서리 · 테이블 같은 높은 장애물을 함께 잡아 길을 찾음",
                example = "이동 · 복귀: LiDAR 와 합친 스캔으로 Tangent Bug 길 찾기 · APF 장애물 회피",
                viz = Viz.CameraFov, hfov = 87f, vfov = 58f, range = 6f, camOffset = new Vector3(-0.95f, 1.30f, 1.50f),
                uses = new[] { "", "○", "", "", "●", "○", "", "○", "●", "", "○" }, anchor = () => depth,
                live = () =>
                {
                    if (r.frontDepth == null) return "";
                    r.frontDepth.Scan();
                    float m = r.frontDepth.Ready ? r.frontDepth.MinRange : float.PositiveInfinity;
                    return float.IsInfinity(m) || m >= r.frontDepth.maxRange - 0.01f ? "지금 앞 6 m 안 장애물 없음" : "지금 가장 가까운 앞 장애물 " + m.ToString("F2") + " m";
                },
            });
            items.Add(new Item
            {
                name = "후면 카메라 (T265)", spec = "등 · 시야 163° · 8 m", color = new Color(1f, 0.75f, 0.25f),
                role = "뒤를 봄. 투어 참가자가 잘 따라오는지 확인하고, 도크 표식을 보며 후진으로 결합",
                example = "이동 · 배웅: 따라오는 사람 수 확인 · 도킹: 후진 결합",
                viz = Viz.CameraFov, hfov = 163f, vfov = 100f, range = 8f, camOffset = new Vector3(1.05f, 1.55f, -1.85f),
                uses = new[] { "", "○", "", "", "●", "", "", "●", "", "●", "" }, anchor = () => rear,
                live = () => r.rearDetector != null ? "지금 뒤에 사람 " + r.rearDetector.VisibleCount + "명" : "",
            });
            items.Add(new Item
            {
                name = "2D LiDAR", spec = "바닥 0.3 m 높이 · 360° · 5 m · 10 Hz", color = new Color(1f, 0.35f, 0.35f),
                role = "주변 360°의 벽 · 사람까지 거리. 0.5 m 안 사람 → 긴급 정지, 1.0 m → 주의, 1.5 m 부터 회피(APF)",
                example = "모든 이동 · 도킹, 돌진하는 사람 긴급 정지",
                viz = Viz.Lidar, hfov = 360f, range = 5f, camOffset = new Vector3(2.6f, 3.6f, 2.6f),
                uses = new[] { "", "●", "●", "○", "●", "○", "", "●", "●", "●", "●" }, anchor = () => lidar,
                live = () =>
                {
                    if (r.lidar == null) return "";
                    r.lidar.Scan();
                    string p = float.IsInfinity(r.NearestPerson) ? "주변 사람 없음" : "가장 가까운 사람 " + r.NearestPerson.ToString("F2") + " m";
                    float m = r.lidar.Ready ? r.lidar.MinRange : float.PositiveInfinity;
                    return "지금 " + p + (float.IsInfinity(m) ? "" : " · 가장 가까운 물체 " + m.ToString("F2") + " m");
                },
            });
            items.Add(new Item
            {
                name = "LED (귀 2 · 등 1)", spec = "출력 · 상태를 색으로", color = new Color(0.35f, 1f, 0.45f),
                role = "멀리서도 아리 상태를 알 수 있게 색으로 보여 줌: 이동 초록 · 해설 흰색 · 주의 주황 · 긴급 빨강 깜빡임 · 충전 파랑",
                example = "이동 중 초록, 사람이 1 m 안으로 오면 주황, 0.5 m 면 빨강",
                viz = Viz.Led, camOffset = new Vector3(-1.15f, 1.70f, -0.55f),
                uses = new[] { "○", "", "", "○", "○", "", "○", "", "", "○", "●" }, anchor = () => ear,
                live = () => r.led != null ? "지금 LED: " + StatusLed.LabelOf(r.led.Current) : "",
            });
            items.Add(new Item
            {
                name = "터치스크린 10.1\"", spec = "가슴 · 출력 + 입력(터치)", color = new Color(0.85f, 0.55f, 1f),
                role = "단계마다 안내 화면 · 해설 영상과 수어 · 출발 버튼 · 질문 · 설문",
                example = "맞이: 출발 버튼 · 해설: 영상 + 자막 · 배웅: 만족도 설문",
                viz = Viz.Screen, camOffset = new Vector3(0.45f, 1.30f, 1.15f),
                uses = new[] { "●", "", "", "●", "", "", "●", "●", "", "○", "○" }, anchor = () => scr,
                live = () => r.screen != null && r.screen.Page != null ? "지금 화면: " + r.screen.Page.title : "",
            });
        }

        // ============================================================ 카메라
        Vector3 Front
        {
            get
            {
                Vector3 f = robot.frontDetector != null ? robot.frontDetector.transform.forward : robot.transform.forward;
                f.y = 0f;
                return f.sqrMagnitude > 1e-4f ? f.normalized : Vector3.forward;
            }
        }

        void LateUpdate()
        {
            if (!Active || robot == null || cam == null) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            Vector3 f = Front, rgt = Vector3.Cross(Vector3.up, f), b = robot.transform.position;
            Vector3 pos, look;
            if (index < 0)
            {
                // 전체 보기: 비스듬한 앞에서 좌우로 천천히 돌아봄
                float a = (35f * Mathf.Sin(orbitT * 0.22f) + 25f) * Mathf.Deg2Rad;
                Vector3 dir = f * Mathf.Cos(a) + rgt * Mathf.Sin(a);
                pos = b + dir * 2.7f + Vector3.up * 1.55f;
                look = b + Vector3.up * 1.0f;
            }
            else
            {
                var it = items[index];
                Transform an = it.anchor();
                Vector3 ap = an != null ? an.position : b + Vector3.up;
                float sway = Mathf.Sin(orbitT * 0.35f) * 0.25f;   // 살짝 흔들어 입체감
                pos = b + rgt * (it.camOffset.x + sway) + Vector3.up * it.camOffset.y + f * it.camOffset.z;
                look = it.viz == Viz.Lidar ? b + Vector3.up * 0.3f : Vector3.Lerp(ap, b + Vector3.up * ap.y, 0.25f);
            }
            pos = ClampToWalls(look, pos);
            float k = 1f - Mathf.Exp(-cameraSmooth * dt);
            cam.transform.position = Vector3.Lerp(cam.transform.position, pos, k);
            Vector3 lv = look - cam.transform.position;
            if (lv.sqrMagnitude > 1e-4f) cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, Quaternion.LookRotation(lv, Vector3.up), k);
            UpdateViz();
        }

        readonly RaycastHit[] hits = new RaycastHit[16];
        Vector3 ClampToWalls(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from; float len = d.magnitude;
            if (len < 1e-3f) return to;
            d /= len;
            int n = Physics.SphereCastNonAlloc(from, 0.2f, d, hits, len, SimLayers.ObstacleMask, QueryTriggerInteraction.Ignore);
            float free = len;
            for (int i = 0; i < n; i++)
            {
                var h = hits[i];
                if (h.collider == null || h.distance <= 0f || h.collider.transform.IsChildOf(robot.transform)) continue;
                free = Mathf.Min(free, h.distance - 0.15f);
            }
            return from + d * Mathf.Max(0.6f, free);
        }

        // ============================================================ 3D 표시 (시야 · 스캔)
        static Material Transparent(Color c)
        {
            var m = ARIMaterials.Unlit(c);
            if (m.HasProperty("_Surface"))
            {
                m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            return m;
        }

        LineRenderer NewLine(string n, Color c, float w, bool loop)
        {
            var go = new GameObject(n);
            go.transform.SetParent(vizRoot.transform, false);
            var l = go.AddComponent<LineRenderer>();
            l.useWorldSpace = true; l.loop = loop; l.widthMultiplier = w;
            l.shadowCastingMode = ShadowCastingMode.Off; l.receiveShadows = false;
            l.sharedMaterial = ARIMaterials.Unlit(c);
            l.startColor = l.endColor = c;
            l.positionCount = 0;
            return l;
        }

        void BuildViz()
        {
            if (vizRoot == null) return;
            for (int i = vizRoot.transform.childCount - 1; i >= 0; i--) Destroy(vizRoot.transform.GetChild(i).gameObject);
            frustumLine = arcLine = scanLine = null; rings.Clear(); fanFilter = null; fanRenderer = null;
            if (index < 0) return;
            var it = items[index];
            if (it.viz == Viz.CameraFov || it.viz == Viz.Lidar)
            {
                var go = new GameObject("Fan");
                go.transform.SetParent(vizRoot.transform, false);
                fanFilter = go.AddComponent<MeshFilter>();
                fanRenderer = go.AddComponent<MeshRenderer>();
                fanRenderer.shadowCastingMode = ShadowCastingMode.Off; fanRenderer.receiveShadows = false;
                Color fc2 = it.color; fc2.a = it.viz == Viz.Lidar ? 0.10f : 0.16f;
                fanMat = Transparent(fc2);
                fanRenderer.sharedMaterial = fanMat;
                if (fanMesh == null) { fanMesh = new Mesh(); fanMesh.MarkDynamic(); }
                fanFilter.sharedMesh = fanMesh;
                arcLine = NewLine("Arc", it.color, 0.02f, it.viz == Viz.Lidar);
            }
            if (it.viz == Viz.CameraFov && it.hfov < 120f) frustumLine = NewLine("Frustum", it.color, 0.012f, false);
            if (it.viz == Viz.Lidar)
            {
                scanLine = NewLine("Scan", new Color(1f, 1f, 1f), 0.025f, true);
                rings.Add(NewLine("Ring_0.5", new Color(1f, 0.15f, 0.15f), 0.03f, true));
                rings.Add(NewLine("Ring_1.0", new Color(1f, 0.6f, 0.1f), 0.03f, true));
                rings.Add(NewLine("Ring_1.5", new Color(1f, 0.95f, 0.3f), 0.03f, true));
            }
        }

        void UpdateViz()
        {
            if (index < 0 || vizRoot == null) return;
            var it = items[index];
            Transform an = it.anchor();
            if (an == null) return;
            if (it.viz == Viz.CameraFov)
            {
                Vector3 o = an.position;
                Vector3 fwd = an.forward;
                Vector3 flat = fwd; flat.y = 0f; flat = flat.sqrMagnitude > 1e-4f ? flat.normalized : Front;
                float L = Mathf.Min(it.range, 2.6f);
                Fan(o, flat, it.hfov, L, 0f);
                if (frustumLine != null)
                {
                    Quaternion q = Quaternion.LookRotation(fwd, Vector3.up);
                    float tx = Mathf.Tan(it.hfov * 0.5f * Mathf.Deg2Rad), ty = Mathf.Tan(it.vfov * 0.5f * Mathf.Deg2Rad);
                    Vector3 c0 = o + q * new Vector3(-tx, -ty, 1f) * L, c1 = o + q * new Vector3(tx, -ty, 1f) * L;
                    Vector3 c2 = o + q * new Vector3(tx, ty, 1f) * L, c3 = o + q * new Vector3(-tx, ty, 1f) * L;
                    var p = new[] { o, c0, c1, o, c1, c2, o, c2, c3, o, c3, c0 };
                    frustumLine.positionCount = p.Length; frustumLine.SetPositions(p);
                }
            }
            else if (it.viz == Viz.Lidar && robot.lidar != null)
            {
                var l = robot.lidar;
                Vector3 o = l.SensorOrigin;
                Fan(o, Front, 360f, l.maxRange, 0f);
                if (scanLine != null && l.Ready && l.Points != null)
                {
                    int n = l.Points.Length;
                    if (scanLine.positionCount != n) scanLine.positionCount = n;
                    for (int i = 0; i < n; i++) scanLine.SetPosition(i, l.Points[i] + Vector3.up * 0.01f);
                }
                float[] rr = { 0.5f, 1.0f, 1.5f };
                for (int k = 0; k < rings.Count && k < rr.Length; k++) Circle(rings[k], NavMath.Flat(robot.transform.position) + Vector3.up * 0.03f, rr[k]);
            }
        }

        void Circle(LineRenderer l, Vector3 c, float r)
        {
            const int N = 64;
            if (l.positionCount != N) l.positionCount = N;
            for (int i = 0; i < N; i++) { float a = i * Mathf.PI * 2f / N; l.SetPosition(i, c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r); }
        }

        /// <summary>수평 부채꼴 (원점 o, 정면 f, 전체 각 deg, 반지름 r) + 테두리 호</summary>
        void Fan(Vector3 o, Vector3 f, float deg, float r, float yOff)
        {
            if (fanMesh == null) return;
            int seg = Mathf.Clamp(Mathf.CeilToInt(deg / 4f), 8, 90);
            var v = new Vector3[seg + 2];
            var t = new int[seg * 3];
            v[0] = o + Vector3.up * yOff;
            for (int i = 0; i <= seg; i++)
            {
                float a = -deg * 0.5f + deg * i / seg;
                v[i + 1] = o + Quaternion.AngleAxis(a, Vector3.up) * f * r + Vector3.up * yOff;
            }
            for (int i = 0; i < seg; i++) { t[i * 3] = 0; t[i * 3 + 1] = i + 1; t[i * 3 + 2] = i + 2; }
            fanMesh.Clear();
            fanMesh.vertices = v; fanMesh.triangles = t;
            fanMesh.RecalculateBounds();
            if (arcLine != null)
            {
                bool full = deg >= 359f;
                int n = full ? seg : seg + 3;
                if (arcLine.positionCount != n) arcLine.positionCount = n;
                int k = 0;
                if (!full) arcLine.SetPosition(k++, v[0]);
                for (int i = 1; i <= seg + (full ? 0 : 1); i++) arcLine.SetPosition(k++, v[i]);
                if (!full) arcLine.SetPosition(k++, v[0]);
            }
        }

        // ============================================================ 화면 (이름표 · 카드)
        void Styles()
        {
            if (cardStyle != null) return;
            var f = ARIFonts.Korean;
            int fs = Screen.height < 700 ? 13 : 16;
            cardStyle = new GUIStyle(GUI.skin.box) { padding = new RectOffset(16, 16, 12, 12) };
            titleStyle = new GUIStyle(GUI.skin.label) { fontSize = fs + 6, fontStyle = FontStyle.Bold, richText = true, wordWrap = true };
            bodyStyle = new GUIStyle(GUI.skin.label) { fontSize = fs, richText = true, wordWrap = true };
            smallStyle = new GUIStyle(GUI.skin.label) { fontSize = fs - 2, richText = true, wordWrap = true };
            chipStyle = new GUIStyle(GUI.skin.label) { fontSize = fs - 2, alignment = TextAnchor.MiddleCenter, richText = true };
            tagStyle = new GUIStyle(GUI.skin.label) { fontSize = fs, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, richText = true, padding = new RectOffset(8, 8, 3, 3) };
            hintStyle = new GUIStyle(GUI.skin.label) { fontSize = fs - 2, alignment = TextAnchor.MiddleCenter, richText = true };
            foreach (var s in new[] { titleStyle, bodyStyle, smallStyle, chipStyle, tagStyle, hintStyle }) { s.normal.textColor = Color.white; if (f != null) s.font = f; }
            dotTex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(32f, 32f)) / 32f;
                    float a = Mathf.Clamp01((1f - d) * 6f);
                    dotTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            dotTex.Apply();
        }

        static void Fill(Rect r, Color c) { Color o = GUI.color; GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = o; }

        static void GuiLine(Vector2 a, Vector2 b, Color c, float w)
        {
            Vector2 d = b - a; float len = d.magnitude;
            if (len < 1f) return;
            Matrix4x4 m = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
            Fill(new Rect(a.x, a.y - w * 0.5f, len, w), c);
            GUI.matrix = m;
        }

        bool ToGui(Vector3 world, out Vector2 p, out bool behindRobot)
        {
            Vector3 s = cam.WorldToScreenPoint(world);
            p = new Vector2(s.x, Screen.height - s.y);
            float dRobot = (robot.transform.position + Vector3.up * world.y - cam.transform.position).magnitude;
            behindRobot = (world - cam.transform.position).magnitude > dRobot + 0.12f;
            return s.z > 0.05f;
        }

        void OnGUI()
        {
            if (!Active || robot == null || cam == null) return;
            Styles();
            DrawCallouts();
            if (index < 0) DrawOverviewCard(); else DrawSensorCard(items[index]);
            string hint = "<b>센서 소개</b>   [Tab] 다음 · [Shift+Tab] 이전 · [Space] 자동 넘김 " + (autoAdvance ? "켜짐" : "멈춤") + " · [4] 끝";
            var hr = new Rect(Screen.width * 0.5f - 330f, Screen.height - 40f, 660f, 30f);
            Fill(hr, new Color(0f, 0f, 0f, 0.55f));
            GUI.Label(hr, hint, hintStyle);
            // 진행 점
            int n = items.Count + 1;
            float x0 = Screen.width * 0.5f - n * 9f;
            for (int i = 0; i < n; i++)
            {
                bool on = i == index + 1;
                Color c = i == 0 ? Color.white : items[i - 1].color;
                c.a = on ? 1f : 0.35f;
                GUI.color = c;
                GUI.DrawTexture(new Rect(x0 + i * 18f, Screen.height - 58f, on ? 13f : 9f, on ? 13f : 9f), dotTex);
            }
            GUI.color = Color.white;
        }

        void DrawCallouts()
        {
            var left = new List<KeyValuePair<int, Vector2>>(); var right = new List<KeyValuePair<int, Vector2>>();
            Vector2 center; bool dummy;
            if (!ToGui(robot.transform.position + Vector3.up * 1.0f, out center, out dummy)) return;
            float pulse = 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 5f);
            for (int i = 0; i < items.Count; i++)
            {
                bool sel = i == index, show = index < 0 || sel;
                Transform an = items[i].anchor();
                if (an == null) continue;
                Vector2 p; bool behind;
                if (!ToGui(an.position, out p, out behind)) continue;
                Color c = items[i].color;
                c.a = show ? (behind ? 0.55f : 1f) : 0.3f;
                float s = (sel ? 26f : 18f) * (show ? pulse : 0.8f);
                GUI.color = c;
                GUI.DrawTexture(new Rect(p.x - s * 0.5f, p.y - s * 0.5f, s, s), dotTex);
                GUI.color = new Color(1f, 1f, 1f, c.a);
                GUI.DrawTexture(new Rect(p.x - 3f, p.y - 3f, 6f, 6f), dotTex);
                GUI.color = Color.white;
                if (!show) continue;
                if (p.x < center.x) left.Add(new KeyValuePair<int, Vector2>(i, p)); else right.Add(new KeyValuePair<int, Vector2>(i, p));
            }
            Tags(left, center.x - (index < 0 ? 230f : 190f), true);
            Tags(right, center.x + (index < 0 ? 230f : 190f), false);
        }

        void Tags(List<KeyValuePair<int, Vector2>> list, float x, bool leftSide)
        {
            list.Sort((a, b) => a.Value.y.CompareTo(b.Value.y));
            float lastY = -999f;
            foreach (var kv in list)
            {
                var it = items[kv.Key];
                float y = Mathf.Max(kv.Value.y, lastY + 40f);
                lastY = y;
                var content = new GUIContent((index < 0 ? (kv.Key + 1) + ". " : "") + it.name);
                Vector2 sz = tagStyle.CalcSize(content);
                Rect r = new Rect(leftSide ? x - sz.x : x, y - sz.y * 0.5f, sz.x, sz.y);
                r.x = Mathf.Clamp(r.x, 8f, Screen.width - sz.x - (index < 0 ? 8f : 470f));
                Vector2 end = new Vector2(leftSide ? r.xMax : r.x, y);
                GuiLine(kv.Value, end, new Color(it.color.r, it.color.g, it.color.b, 0.9f), 2f);
                Fill(r, new Color(0.05f, 0.06f, 0.08f, 0.78f));
                Fill(new Rect(leftSide ? r.xMax - 4f : r.x, r.y, 4f, r.height), it.color);
                GUI.Label(r, content, tagStyle);
            }
        }

        int CurrentStepIndex(out bool emergency)
        {
            emergency = false;
            var nav = robot.GetComponent<ARINavigator>();
            if (nav != null && nav.EmergencyActive) { emergency = true; return 10; }
            var d = selector != null ? selector.docent : null;
            if (d == null || !d.Running || d.Robot != robot) return -1;
            switch (d.CurrentStep)
            {
                case DocentTour.Step.Standby: return 0;
                case DocentTour.Step.Depart: return 1;
                case DocentTour.Step.Gather: return 2;
                case DocentTour.Step.Greet: return 3;
                case DocentTour.Step.Move: return 4;
                case DocentTour.Step.Align: return 5;
                case DocentTour.Step.Explain: return 6;
                case DocentTour.Step.Farewell: return 7;
                case DocentTour.Step.Return: return 8;
                case DocentTour.Step.Docking: return 9;
            }
            return -1;
        }

        Rect CardRect(float h) { float w = Mathf.Min(450f, Screen.width * 0.36f); return new Rect(Screen.width - w - 18f, Mathf.Max(18f, Screen.height * 0.5f - h * 0.5f - 20f), w, h); }

        void DrawOverviewCard()
        {
            Rect r = CardRect(360f);
            Fill(r, new Color(0.04f, 0.05f, 0.07f, 0.82f));
            GUILayout.BeginArea(new Rect(r.x + 18f, r.y + 14f, r.width - 36f, r.height - 24f));
            GUILayout.Label("아리(ARI)의 센서", titleStyle);
            GUILayout.Label("보고 · 재고 · 알려 주는 장치 6가지. 입력 4종으로 주변을 알고, 출력 2종으로 상태와 안내를 보여 줍니다.", smallStyle);
            GUILayout.Space(8f);
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                GUILayout.BeginHorizontal();
                GUI.color = it.color; GUILayout.Label(dotTex, GUILayout.Width(14f), GUILayout.Height(14f)); GUI.color = Color.white;
                GUILayout.Label("<b>" + (i + 1) + ". " + it.name + "</b>  <color=#b8c0cc>" + it.spec + "</color>", bodyStyle);
                GUILayout.EndHorizontal();
            }
            GUILayout.EndArea();
        }

        void DrawSensorCard(Item it)
        {
            bool em;
            int step = CurrentStepIndex(out em);
            Rect r = CardRect(470f);
            Fill(r, new Color(0.04f, 0.05f, 0.07f, 0.84f));
            Fill(new Rect(r.x, r.y, 5f, r.height), it.color);
            GUILayout.BeginArea(new Rect(r.x + 20f, r.y + 14f, r.width - 36f, r.height - 22f));
            GUILayout.Label("<color=#" + ColorUtility.ToHtmlStringRGB(it.color) + ">" + (index + 1) + "/" + items.Count + "</color>  " + it.name, titleStyle);
            GUILayout.Label("<color=#b8c0cc>" + it.spec + "</color>", bodyStyle);
            GUILayout.Space(6f);
            GUILayout.Label(it.role, bodyStyle);
            GUILayout.Space(10f);
            GUILayout.Label("<b>작동하는 상황</b>  <color=#b8c0cc>● 주로 사용 · ○ 보조</color>", smallStyle);
            GUILayout.Space(4f);
            // 단계 칩 (2줄)
            Rect area = GUILayoutUtility.GetRect(r.width - 36f, 64f);
            float cw = (area.width - 5 * 4f) / 6f, ch = 28f;
            for (int i = 0; i < StepNames.Length; i++)
            {
                int row = i < 6 ? 0 : 1, col = i < 6 ? i : i - 6;
                Rect c = new Rect(area.x + col * (cw + 4f), area.y + row * (ch + 6f), i == 10 ? cw * 1.5f : cw, ch);
                string u = it.uses[i];
                bool now = i == step;
                Color bg = u == "●" ? new Color(it.color.r, it.color.g, it.color.b, 0.85f) : u == "○" ? new Color(it.color.r, it.color.g, it.color.b, 0.30f) : new Color(1f, 1f, 1f, 0.06f);
                Fill(c, bg);
                if (now) { Fill(new Rect(c.x, c.yMax - 3f, c.width, 3f), Color.white); Fill(new Rect(c.x, c.y, c.width, 2f), Color.white); }
                string txt = StepNames[i] + (u != "" ? " " + u : "");
                chipStyle.normal.textColor = u == "●" ? new Color(0.05f, 0.05f, 0.08f) : u == "○" ? Color.white : new Color(1f, 1f, 1f, 0.35f);
                GUI.Label(c, txt, chipStyle);
            }
            chipStyle.normal.textColor = Color.white;
            GUILayout.Space(8f);
            GUILayout.Label("<color=#b8c0cc>예)</color> " + it.example, smallStyle);
            GUILayout.Space(8f);
            string live = it.live != null ? it.live() : "";
            if (!string.IsNullOrEmpty(live)) GUILayout.Label("<color=#9fe8b0>▶ " + live + "</color>", bodyStyle);
            if (step >= 0)
            {
                string u = it.uses[step];
                string st = em ? "긴급 정지 중" : "도슨트 투어 " + StepNames[step] + " 단계";
                GUILayout.Label("<color=#ffffff>지금 " + st + " → " + (u == "●" ? "이 센서를 주로 사용" : u == "○" ? "이 센서를 보조로 사용" : "이 센서는 쉬는 중") + "</color>", smallStyle);
            }
            else GUILayout.Label("<color=#8c94a0>[1] 도슨트 투어 중에 켜면 지금 단계에서 이 센서를 쓰는지 표시됩니다</color>", smallStyle);
            GUILayout.EndArea();
        }
    }
}

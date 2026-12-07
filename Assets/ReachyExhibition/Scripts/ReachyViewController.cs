// DCS - ReachyViewController: Reachy 인포데스크 보기 [5] (2026-11-26)
//   [5] (숫자패드 5 도 같음): ARI 기본 → Reachy 눈 | 관람객 시점 → 인포데스크 전경 → 로비 전체 탑뷰
//   - 반반 화면은 원본 Reachy 프로젝트의 데스크톱 화면 구성 (왼쪽 Reachy 눈 시점, 오른쪽 관람객 시점) 을 그대로 옮긴 것.
//     원본은 Play 하면 항상 반반이었지만, DCS 에서는 ARI 화면을 덮지 않도록 [5] 로 켤 때만 보인다.
//   - Reachy 화면일 때는 ARI 화면 정보(SimHUD)를 잠시 숨기고 Reachy 상태 패널을 보인다. 다시 ARI 로 오면 원래대로.
//   - 메인 카메라(FollowCamera)는 끄지 않는다 (ARI 스크립트가 Camera.main 을 씀). Reachy 카메라가 그 위에 그려질 뿐.
//   - ARI 자동 촬영(F8/F9)이 시작되면 ARI 기본 화면으로 돌아간다.
using ARILab;
using Reachy2Controller;
using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ReachyExhibition
{
    [DefaultExecutionOrder(6000)]
    public sealed class ReachyViewController : MonoBehaviour
    {
        public enum View { Ari, Split, Desk, LobbyTop }
        public View Mode { get; private set; } = View.Ari;
        /// <summary>DCS 시뮬레이션 영상 촬영이 Reachy 화면을 찍을 때: 촬영 중이어도 ARI 화면으로 되돌리지 않음</summary>
        public static bool KeepDuringCapture;
        public static string ModeLabel(View v) => v switch
        {
            View.Split => "Reachy 눈 | 관람객 시점",
            View.Desk => "인포데스크 전경",
            View.LobbyTop => "로비 전체 탑뷰",
            _ => "ARI 기본 화면"
        };

        ReachyStation station;
        Reachy2PamphletHandoverTest handover;
        ReachyHandoverReplay replay;
        ExhibitionCrowd crowd;
        ReachyDemonstrationRecorder recorder;
        Camera eyeCam, povCam, deskCam, lobbyTopCam;
        Bounds lobbyTopBounds;
        Renderer[] treeCrowns = Array.Empty<Renderer>();
        bool[] crownVisibility;
        bool crownsHidden;
        SimHUD hud;
        bool hudWasShown;
        CaptureDirector ariCapture;
        GUIStyle box, label, tagStyle;
        float povFov = 47f;

        void Start()
        {
            station = ReachyStation.Active != null ? ReachyStation.Active : FindAnyObjectByType<ReachyStation>();
            handover = station != null ? station.handover : null;
            if (handover == null) { enabled = false; return; }
            replay = handover.GetComponent<ReachyHandoverReplay>();
            crowd = FindAnyObjectByType<ExhibitionCrowd>();
            recorder = FindAnyObjectByType<ReachyDemonstrationRecorder>();
            hud = FindAnyObjectByType<SimHUD>();

            Transform robot = handover.transform, head = null;
            foreach (var t in robot.GetComponentsInChildren<Transform>(true)) if (t.name == "head") { head = t; break; }
            Vector3 fwd = robot.forward;

            // Reachy 눈: 머리 앞쪽, 데스크 쪽으로 18° 내려다봄 (머리 링크에 붙여 머리와 함께 움직임)
            eyeCam = MakeCamera("Reachy POV - eyes", head != null ? head : robot);
            Vector3 eye = head != null ? head.position + fwd * 0.09f + Vector3.up * 0.03f : robot.position + Vector3.up * 1.4f + fwd * 0.1f;
            eyeCam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(Quaternion.AngleAxis(18f, robot.right) * fwd, Vector3.up));
            eyeCam.fieldOfView = 70f; eyeCam.nearClipPlane = 0.05f;

            povCam = MakeCamera("Visitor POV - group representative", transform);
            povCam.nearClipPlane = 0.12f;

            // 인포데스크 전경: 관람객 쪽 비스듬히 위에서 데스크·Reachy·대기 줄을 함께 봄
            deskCam = MakeCamera("Reachy desk overview", transform);
            Transform s = station.transform;
            deskCam.transform.SetPositionAndRotation(s.TransformPoint(new Vector3(-2.4f, 2.9f, 3.9f)),
                Quaternion.LookRotation(s.TransformPoint(new Vector3(-0.1f, 1.0f, 0.9f)) - s.TransformPoint(new Vector3(-2.4f, 2.9f, 3.9f)), Vector3.up));
            deskCam.fieldOfView = 52f;

            // 바깥 대기열에서 로비를 지나 Main 입구까지 수직으로 내려다본다.
            lobbyTopCam = MakeCamera("Reachy lobby top view", transform);
            const float margin = 0.75f;
            int lastSlot = Mathf.Max(0, station.maxWaitingOutside - 1);
            float queueBackZ = station.QueueSlot(lastSlot).z - 2.4f;  // 마지막 무리의 뒷줄까지 포함
            float front = Mathf.Min(station.doorOutside.z, queueBackZ) - margin;
            lobbyTopBounds = new Bounds();
            lobbyTopBounds.SetMinMax(new Vector3(-margin, 0f, front),
                new Vector3(ExhibitionLayout.Split + margin, 0f, ExhibitionLayout.StationSouth + margin));
            lobbyTopCam.transform.SetPositionAndRotation(lobbyTopBounds.center + Vector3.up * 8f,
                Quaternion.Euler(90f, 0f, 0f));
            lobbyTopCam.orthographic = true;
            var streetTrees = GameObject.Find("StreetTrees");
            if (streetTrees != null)
            {
                treeCrowns = streetTrees.GetComponentsInChildren<Renderer>().Where(r =>
                    r.name.StartsWith("Leaves_", StringComparison.Ordinal) ||
                    (r.sharedMaterial != null && r.sharedMaterial.name == "ARI_D_TreeLeaves")).ToArray();
                crownVisibility = new bool[treeCrowns.Length];
            }
            Apply();
            // 촬영(F11/F12) 파일 이름·기록에 지금 화면 이름이 들어가게
            DCS.Capture.SimCapture.ViewLabel = () => Mode != View.Ari ? ModeLabel(Mode) : null;
        }

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += HideCrownsForLobbyTop;
            RenderPipelineManager.endCameraRendering += RestoreCrownsAfterLobbyTop;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= HideCrownsForLobbyTop;
            RenderPipelineManager.endCameraRendering -= RestoreCrownsAfterLobbyTop;
            RestoreCrownsAfterLobbyTop(default, lobbyTopCam);
        }

        void OnDestroy() { DCS.Capture.SimCapture.ViewLabel = null; }

        void HideCrownsForLobbyTop(ScriptableRenderContext context, Camera camera)
        {
            if (camera != lobbyTopCam || crownsHidden || treeCrowns.Length == 0) return;
            crownsHidden = true;
            for (int i = 0; i < treeCrowns.Length; i++)
            {
                var crown = treeCrowns[i];
                if (crown == null) continue;
                crownVisibility[i] = crown.forceRenderingOff;
                crown.forceRenderingOff = true;
            }
        }

        void RestoreCrownsAfterLobbyTop(ScriptableRenderContext context, Camera camera)
        {
            if (camera != lobbyTopCam || !crownsHidden) return;
            for (int i = 0; i < treeCrowns.Length; i++)
                if (treeCrowns[i] != null) treeCrowns[i].forceRenderingOff = crownVisibility[i];
            crownsHidden = false;
        }

        Camera MakeCamera(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var cam = go.AddComponent<Camera>();
            var main = Camera.main;
            if (main != null) cam.CopyFrom(main);
            cam.targetTexture = null;
            cam.depth = 50f;
            cam.enabled = false;
            var data = cam.GetUniversalAdditionalCameraData();
            var md = main != null ? main.GetUniversalAdditionalCameraData() : null;
            if (data != null)
            {
                data.renderType = CameraRenderType.Base;
                data.renderPostProcessing = md != null ? md.renderPostProcessing : true;
                if (md != null) { data.antialiasing = md.antialiasing; data.renderShadows = md.renderShadows; }
            }
            return cam;
        }

        void Update()
        {
            // 센서 소개(키 4) 중에는 5 = "5. LED" 센서 (SensorShowcase)
            if (!SensorShowcase.Active && (InputCompat.Down(KeyCode.Alpha5) || InputCompat.Down(KeyCode.Keypad5)))
                SetMode(Mode == View.LobbyTop ? View.Ari : (View)((int)Mode + 1));
            if (Mode != View.Ari)
            {
                if (ariCapture == null) ariCapture = FindAnyObjectByType<CaptureDirector>();
                if (ariCapture != null && ariCapture.Running && !KeepDuringCapture) SetMode(View.Ari);
            }
        }

        public void SetMode(View v)
        {
            if (v == Mode) return;
            if (hud != null)
            {
                if (Mode == View.Ari) hudWasShown = hud.show;
                hud.show = v == View.Ari ? hudWasShown : false;
            }
            Mode = v;
            Apply();
            Debug.Log("[Reachy view] " + ModeLabel(v));
        }

        void Apply()
        {
            if (eyeCam == null) return;
            eyeCam.enabled = Mode == View.Split;
            povCam.enabled = Mode == View.Split;
            deskCam.enabled = Mode == View.Desk;
            lobbyTopCam.enabled = Mode == View.LobbyTop;
            eyeCam.rect = new Rect(0f, 0f, 0.5f, 1f);
            povCam.rect = new Rect(0.5f, 0f, 0.5f, 1f);
            deskCam.rect = new Rect(0f, 0f, 1f, 1f);
            lobbyTopCam.rect = new Rect(0f, 0f, 1f, 1f);
            if (lobbyTopCam.enabled)
                lobbyTopCam.orthographicSize = FollowCamera.FitTopBounds(lobbyTopBounds, lobbyTopCam.aspect);
        }

        void LateUpdate()
        {
            if (Mode == View.LobbyTop)
                lobbyTopCam.orthographicSize = FollowCamera.FitTopBounds(lobbyTopBounds, lobbyTopCam.aspect);
            if (Mode != View.Split || crowd == null) return;
            var v = crowd.CurrentReceiver;
            if (v == null && crowd.Visitors.Count > 0) v = crowd.Visitors[0];
            if (v == null) { povCam.transform.SetPositionAndRotation(station.DeskApproach + Vector3.up * 1.6f, station.FacingDesk); return; }
            v.PovPose(out var p, out var r, out var fov);
            povFov = Mathf.Lerp(povFov, fov, 1f - Mathf.Exp(-5f * Time.deltaTime));
            povCam.fieldOfView = povFov;
            povCam.transform.SetPositionAndRotation(p, r);
        }

        void OnGUI()
        {
            if (Mode == View.Ari || handover == null) return;
            if (box == null)
            {
                box = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.UpperLeft, richText = true, fontSize = 13, padding = new RectOffset(10, 10, 8, 8) };
                box.normal.textColor = Color.white;
                label = new GUIStyle(GUI.skin.label) { richText = true, fontSize = 14, fontStyle = FontStyle.Bold };
                label.normal.textColor = Color.white;
                tagStyle = new GUIStyle(GUI.skin.box) { richText = true, fontSize = 13, alignment = TextAnchor.MiddleCenter };
                tagStyle.normal.textColor = Color.white;
            }
            if (Mode == View.Split)
            {
                GUI.Box(new Rect(Screen.width * 0.25f - 90f, 8f, 180f, 24f), "Reachy 눈 시점", tagStyle);
                GUI.Box(new Rect(Screen.width * 0.75f - 110f, 8f, 220f, 24f), "관람객 (무리 대표) 시점", tagStyle);
            }
            var sb = new System.Text.StringBuilder();
            sb.Append("<b>Reachy 2 인포데스크</b>   <color=#9ad>[5] 화면 전환 · 지금 = ").Append(ModeLabel(Mode)).Append("</color>\n");
            sb.Append("팔 동작: ").Append(replay != null ? replay.Status : "IK").Append(handover.IsAutomaticHandoverRunning ? "  <color=#7CFC9A>●</color>" : "").Append('\n');
            sb.Append("팜플렛 전달: ").Append(handover.HandedOver).Append(" 성공 / ").Append(handover.Attempts).Append(" 시도 · 최근: ").Append(handover.LastResult).Append('\n');
            if (crowd != null)
            {
                sb.Append("관람객: 예약 ").Append(crowd.ReservedCount).Append('/').Append(crowd.Capacity)
                  .Append(" · 실내 ").Append(crowd.InsideCount).Append(" · 무리 ").Append(crowd.GroupCount)
                  .Append(" (밖 대기 ").Append(crowd.WaitingOutside).Append(") · 지금 데스크 = 무리 ").Append(crowd.CurrentGroupNumber).Append('\n');
                sb.Append("리치 관객 유입 ").Append(crowd.ArrivalsRunning ? "진행 중" : "정지")
                  .Append(" · [U] 정지  [Y] 시작\n");
            }
            if (recorder != null && recorder.isActiveAndEnabled)
                sb.Append("세션 기록: ").Append(recorder.Status).Append(" (").Append(recorder.Frames).Append(" 프레임)");
            float w = Mathf.Min(560f, Screen.width - 20f);
            GUI.Box(new Rect(10f, Screen.height - 168f, w, 140f), sb.ToString(), box);   // ARI 의 [H] 안내 줄(맨 아래) 위에
        }
    }
}

// ARI Unity Lab - ScreenDisplay: 아리 가슴의 10.1" 터치스크린 (2026-11-05 와이어프레임 화면)
//   ari.urdf 에 추가한 torso_touchscreen_display_link (1200 x 800, 213 x 142 mm, 지면 1.22 m, 위로 20° 기울어짐) 위에
//   TouchUI 가 그린 화면(RenderTexture)을 붙이고, SimHUD 오른쪽 패널에도 같은 화면을 보여 준다.
//   ShowPage(TouchPage)  : 와이어프레임 화면 (01~19)
//   Show(제목, 본문, 버튼) : 예전 방식 → 공통 틀의 일반 화면으로 그림
//   버튼: HUD 패널 클릭(마우스) 또는 Enter(= 화면의 기본 버튼). 눌린 버튼은 PopAction() 으로 하나씩 꺼내 쓴다.
//   로봇 자기 카메라(머리 카메라 영상, 로봇 시점 V)에는 자기 가슴 화면을 그리지 않는다.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ARILab
{
    public class ScreenDisplay : MonoBehaviour
    {
        public string displayLink = "torso_touchscreen_display_link";
        [Tooltip("화면 표시 영역 m (10.1\", 1200x800 = 3:2)")]
        public Vector2 displaySize = new Vector2(0.2134f, 0.1423f);
        public Color background = new Color(0.06f, 0.09f, 0.16f);

        public string Title { get; private set; } = "";
        public string Body { get; private set; } = "";
        public string Button { get; private set; } = "";
        public bool SignLanguage { get; private set; }
        public float LastButtonTime { get; private set; } = -100f;
        /// <summary>(예전 호환) 이번 프레임에 Enter 로 기본 버튼이 눌림</summary>
        public bool ButtonPressedThisFrame { get; private set; }

        public TouchUI UI { get; private set; }
        public TouchPage Page { get; private set; }
        public RenderTexture Texture { get { return UI != null ? UI.Texture : null; } }
        public string LastAction { get; private set; } = "";

        readonly Queue<string> actions = new Queue<string>();
        Material panelMat;
        Renderer[] ownRenderers;
        bool hiddenNow;
        RobotVoice voice;
        string lastSubtitle = "";

        void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            RenderPipelineManager.endCameraRendering += OnEndCamera;
            Camera.onPreCull += OnPreCullCam;
            Camera.onPostRender += OnPostRenderCam;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            RenderPipelineManager.endCameraRendering -= OnEndCamera;
            Camera.onPreCull -= OnPreCullCam;
            Camera.onPostRender -= OnPostRenderCam;
            SetHidden(false);
        }

        /// <summary>이 카메라가 이 로봇 자신의 눈인가 (머리 카메라 / 로봇 시점 모드의 메인 카메라)</summary>
        bool IsOwnEye(Camera cam)
        {
            if (cam == null) return false;
            if (cam.transform.IsChildOf(transform)) return true;
            var fc = cam.GetComponent<FollowCamera>();
            return fc != null && fc.mode == FollowCamera.Mode.RobotEye && fc.target == transform;
        }

        void SetHidden(bool h)
        {
            if (h == hiddenNow || ownRenderers == null) return;
            hiddenNow = h;
            foreach (var r in ownRenderers) if (r != null) r.enabled = !h;
        }

        void OnBeginCamera(ScriptableRenderContext ctx, Camera cam) { SetHidden(IsOwnEye(cam)); }
        void OnEndCamera(ScriptableRenderContext ctx, Camera cam) { SetHidden(false); }
        void OnPreCullCam(Camera cam) { SetHidden(IsOwnEye(cam)); }
        void OnPostRenderCam(Camera cam) { SetHidden(false); }

        void Awake()
        {
            var rc = GetComponent<RobotController>();
            voice = GetComponent<RobotVoice>();
            UI = gameObject.AddComponent<TouchUI>();
            UI.Init(rc);
            UI.OnAction = id => { actions.Enqueue(id); LastAction = id; LastButtonTime = Time.time; Debug.Log("[Screen] 버튼 '" + id + "'"); };

            Transform link = NavMath.FindDeep(transform, displayLink);
            if (link != null)
            {
                // 앞면이 링크의 forward(= URDF 의 +x, 화면 법선)를 향하도록 (Unity Quad 앞면은 로컬 -Z)
                var panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
                panel.name = "TouchscreenPanel";
                Destroy(panel.GetComponent<Collider>());
                panel.transform.SetParent(link, false);
                panel.transform.localPosition = new Vector3(0f, 0f, 0.0015f);
                panel.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                panel.transform.localScale = new Vector3(displaySize.x, displaySize.y, 1f);
                panelMat = ARIMaterials.Unlit(Color.white, UI.Texture);
                panelMat.name = "ARI_TouchscreenPanel";
                panel.GetComponent<Renderer>().sharedMaterial = panelMat;
                ownRenderers = new Renderer[] { panel.GetComponent<Renderer>() };
            }
            ShowPage(TouchPage.Standby("--:--"));
        }

        // ============================================================ 화면
        public void ShowPage(TouchPage p)
        {
            if (p == null) return;
            Page = p;
            Title = p.title; Body = p.sub; Button = p.primary; SignLanguage = p.sign;
            if (UI != null) UI.Show(p);
        }

        public void Show(string title, string body, string button = "", bool signLanguage = false)
        {
            ShowPage(TouchPage.Generic(title, body, button));
        }

        public void SetCaption(string c) { if (UI != null) UI.SetCaption(c); else if (Page != null) Page.caption = c; }
        public void SetClock(string c) { if (UI != null) UI.SetClock(c); }

        public void Clear() { Show("", ""); }

        public void SetBackground(Color c) { }

        /// <summary>HUD 패널 클릭: u, v = 0~1 (왼쪽 위 원점)</summary>
        public void Click(float u, float v) { if (UI != null) UI.Click(u, v); }

        /// <summary>눌린 버튼 하나 꺼내기 (없으면 null)</summary>
        public string PopAction() { return actions.Count > 0 ? actions.Dequeue() : null; }
        public void ClearActions() { actions.Clear(); }

        void Update()
        {
            ButtonPressedThisFrame = false;
            if (InputCompat.Down(KeyCode.Return) || InputCompat.Down(KeyCode.KeypadEnter))
            {
                string id = UI != null ? UI.PrimaryId : "";
                if (!string.IsNullOrEmpty(id))
                {
                    ButtonPressedThisFrame = true;
                    UI.Press(id);
                }
            }
            // 아리가 말하는 문장 = 아래 자막 바
            if (voice == null) voice = GetComponent<RobotVoice>();
            if (voice != null && voice.Subtitle != lastSubtitle)
            {
                lastSubtitle = voice.Subtitle;
                if (!string.IsNullOrEmpty(lastSubtitle)) SetCaption(lastSubtitle);
            }
        }
    }
}

// ARI Unity Lab - TouchUI: 아리 가슴 터치스크린(10.1", 1200x800)에 와이어프레임 화면을 그린다
//   uGUI Canvas → 전용 카메라 → RenderTexture. ScreenDisplay 가 이 텍스처를 로봇 화면 판과 HUD 패널에 붙인다.
//   좌표는 1920 x 1280 기준(3:2, 와이어프레임 비율)에서 왼쪽 위 원점으로 잡는다.
//
//   (2026-11-19) 디자인 시안 "투어 흐름 14화면 + 주의·긴급 5화면" 적용 — 회색 바탕 위 반투명 유리 카드 스타일.
//   공통 틀: 위 가운데 알약 바(홈 · 뒤로 · "ARI 도슨트 · 화면 이름" · 자막/수어 토글 · 설정 · 배터리)
//           왼쪽 세로 버튼(가 글자 크기 · 소리 · 직원 호출) / 오른쪽 수어 통역 카드(LIVE) / 아래 자막 바(아리 얼굴 · 자막 · 음성 안내 중)
//   본문은 유리 카드(진회색 반투명 + 그림자), 주 버튼 = 흰 알약, 보조 버튼 = 밝은 반투명 알약.
//   주의 화면은 살구색 바탕 + 주황 카드, 긴급 화면은 장밋빛 바탕 + 빨강 카드. 헤더에 LED 상태 칩.
//
//   영상: Assets/StreamingAssets/ARI_Videos/
//     exhibit_<작품번호>.webm   작품 해설 화면 왼쪽 큰 칸 (없으면 작품 이미지)
//     sign/<화면키>.webm        오른쪽 수어 영상 칸 (예: sign/explain_2.webm, 없으면 sign/default.webm, 그것도 없으면 자리 표시)
//     .webm(VP8) 권장 — Linux Unity 는 .mp4(H.264)를 못 읽는 경우가 많다. .mp4 .mov .ogv 도 차례로 찾는다.
//
//   버튼: HUD 터치스크린 패널을 마우스로 클릭하거나 Enter(= 화면의 기본 버튼). 설정 창(05)은 TouchUI 가 직접 처리.
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace ARILab
{
    public class TouchUI : MonoBehaviour
    {
        public const float RW = 1920f, RH = 1280f;
        public int pixelWidth = 1200, pixelHeight = 800;

        // ---- 보기·듣기 설정 (05)
        public bool captionsOn = true, signOn = true, voiceOn = true;
        [Range(0, 2)] public int textSize = 1;   // 0 작게 1 보통 2 크게
        [Range(0, 5)] public int volume = 4;

        public RenderTexture Texture { get; private set; }
        public TouchPage Page { get; private set; }
        public bool SettingsOpen { get; private set; }
        public RobotController Robot { get; private set; }
        /// <summary>버튼 눌림 (설정 창 버튼 제외) → ScreenDisplay 가 큐에 넣음</summary>
        public System.Action<string> OnAction;

        static readonly Color Ink = new Color(0.13f, 0.13f, 0.14f), WarnInk = new Color(0.22f, 0.10f, 0.04f);
        static readonly Color BgGray = new Color(0.776f, 0.776f, 0.776f), BgCaution = new Color(0.83f, 0.66f, 0.57f), BgEmergency = new Color(0.70f, 0.43f, 0.43f);
        static readonly Color Orange = new Color(0.93f, 0.42f, 0.13f), Red = new Color(0.73f, 0.12f, 0.13f);

        Camera cam;
        Canvas canvas;
        RectTransform root, pageRoot, modalRoot;
        Font font;
        Text captionText, clockText, waveText;
        readonly List<KeyValuePair<Rect, string>> buttons = new List<KeyValuePair<Rect, string>>();
        readonly List<KeyValuePair<Rect, string>> modalButtons = new List<KeyValuePair<Rect, string>>();
        readonly List<RectTransform> waveBars = new List<RectTransform>();
        RectTransform robotDot;
        float mapScale; Vector2 mapOrigin;
        VideoPlayer mainVP, signVP;
        RenderTexture mainRT, signRT;
        int uiLayer;
        static int instances;

        // ============================================================ 준비
        public void Init(RobotController robot)
        {
            Robot = robot;
            uiLayer = LayerMask.NameToLayer("UI"); if (uiLayer < 0) uiLayer = 5;
            font = ARIFonts.Korean;
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Texture = new RenderTexture(pixelWidth, pixelHeight, 24) { name = "ARI_Touchscreen", useMipMap = true, autoGenerateMips = true, antiAliasing = 1 };
            int id = instances++;
            var camGo = new GameObject("TouchscreenUI (" + (robot != null ? robot.robotName : "ARI") + ")");
            camGo.transform.position = new Vector3(6000f + id * 300f, -4000f, 0f);
            cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.white;
            cam.cullingMask = 1 << uiLayer;
            cam.orthographic = true;
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 100f;
            cam.targetTexture = Texture;
            cam.depth = -30f;
            cam.allowHDR = false; cam.allowMSAA = false;

            var cgo = new GameObject("Canvas");
            cgo.layer = uiLayer;
            cgo.transform.SetParent(camGo.transform, false);
            canvas = cgo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 10f;
            var scaler = cgo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(RW, RH);
            scaler.matchWidthOrHeight = 0.5f;
            root = (RectTransform)cgo.transform;

            mainRT = new RenderTexture(480, 720, 0) { name = "ARI_ExhibitVideo" };
            signRT = new RenderTexture(360, 640, 0) { name = "ARI_SignVideo" };
            mainVP = MakePlayer(camGo, "ExhibitVideo", mainRT);
            signVP = MakePlayer(camGo, "SignVideo", signRT);
        }

        VideoPlayer MakePlayer(GameObject host, string name, RenderTexture rt)
        {
            var go = new GameObject(name);
            go.transform.SetParent(host.transform, false);
            var vp = go.AddComponent<VideoPlayer>();
            vp.playOnAwake = false; vp.isLooping = true; vp.waitForFirstFrame = true;
            vp.source = VideoSource.Url;
            vp.renderMode = VideoRenderMode.RenderTexture;
            vp.targetTexture = rt;
            vp.audioOutputMode = VideoAudioOutputMode.None;
            vp.timeUpdateMode = VideoTimeUpdateMode.GameTime;   // 촬영(F8)처럼 시간이 고정 간격으로 갈 때도 영상 속도가 맞게
            vp.errorReceived += (p, msg) => { Debug.LogWarning("[TouchUI] 영상 재생 실패 (" + p.url + "): " + msg + "  → .webm(VP8)으로 바꿔 보세요"); p.Stop(); };
            return vp;
        }

        void OnDestroy()
        {
            if (cam != null) Destroy(cam.gameObject);
            if (Texture != null) Texture.Release();
            if (mainRT != null) mainRT.Release();
            if (signRT != null) signRT.Release();
        }

        // ============================================================ 화면 바꾸기
        public void Show(TouchPage p)
        {
            if (p == null) return;
            Page = p;
            Rebuild();
        }

        /// <summary>자막 바 글자만 바꿈 (다시 그리지 않음)</summary>
        public void SetCaption(string c)
        {
            if (Page != null) Page.caption = c ?? "";
            if (captionText != null) captionText.text = c ?? "";
        }

        /// <summary>대기 화면의 시계 글자만 바꿈</summary>
        public void SetClock(string c)
        {
            if (Page != null) Page.clock = c ?? "";
            if (clockText != null) clockText.text = c ?? "";
        }

        public string PrimaryId { get { return SettingsOpen ? "set_done" : Page != null && !string.IsNullOrEmpty(Page.primary) ? Page.primaryId : ""; } }

        /// <summary>u, v = 화면 안 위치 0~1 (왼쪽 위 원점)</summary>
        public void Click(float u, float v)
        {
            Vector2 p = new Vector2(u * RW, v * RH);
            var list = SettingsOpen ? modalButtons : buttons;
            for (int i = list.Count - 1; i >= 0; i--)
                if (list[i].Key.Contains(p)) { Press(list[i].Value); return; }
        }

        public void Press(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            if (id == "settings") { SettingsOpen = true; BuildModal(); return; }
            if (id.StartsWith("set_")) { HandleSetting(id); return; }
            if (OnAction != null) OnAction(id);
        }

        void HandleSetting(string id)
        {
            switch (id)
            {
                case "set_cap_on": captionsOn = true; break;
                case "set_cap_off": captionsOn = false; break;
                case "set_sign_on": signOn = true; break;
                case "set_sign_off": signOn = false; break;
                case "set_txt_0": textSize = 0; break;
                case "set_txt_1": textSize = 1; break;
                case "set_txt_2": textSize = 2; break;
                case "set_vol_dn": volume = Mathf.Max(0, volume - 1); break;
                case "set_vol_up": volume = Mathf.Min(5, volume + 1); break;
                case "set_voice_on": voiceOn = true; break;
                case "set_voice_off": voiceOn = false; break;
                case "set_cap_tog": captionsOn = !captionsOn; break;      // 위 바의 자막 버튼
                case "set_sign_tog": signOn = !signOn; break;            // 위 바의 수어 버튼
                case "set_txt_cycle": textSize = (textSize + 1) % 3; break;   // 왼쪽 "가" 버튼
                case "set_voice_tog": voiceOn = !voiceOn; break;          // 왼쪽 소리 버튼
                case "set_done": SettingsOpen = false; break;
            }
            var v = Robot != null ? Robot.GetComponent<RobotVoice>() : null;
            if (v != null) v.volume = voiceOn ? volume / 5f : 0f;
            Rebuild();
            BuildModal();   // 닫을 때(set_done)도 호출해야 이전 설정 창이 지워짐 (BuildModal 이 지우고, 닫힘이면 그냥 끝)
        }

        // ============================================================ 매 프레임
        void Update()
        {
            if (Page == null) return;
            float t = Time.unscaledTime;
            if (waveBars.Count > 0)
                for (int i = 0; i < waveBars.Count; i++)
                {
                    float h = 14f + 46f * Mathf.Abs(Mathf.Sin(t * 5.3f + i * 0.9f)) * (0.5f + 0.5f * Mathf.Abs(Mathf.Sin(t * 1.7f + i)));
                    waveBars[i].sizeDelta = new Vector2(waveBars[i].sizeDelta.x, h);
                    waveBars[i].anchoredPosition = new Vector2(waveBars[i].anchoredPosition.x, -(waveY - h * 0.5f));
                }
            if (waveText != null) waveText.text = "듣고 있어요" + new string('·', 1 + (int)(t * 2f) % 3);
            if (robotDot != null && Robot != null) robotDot.anchoredPosition = MapPoint(Robot.transform.position) - new Vector2(13f, -13f);
            if (playFill != null && mainVP != null && mainVP.isPlaying && mainVP.length > 0.1)
            {
                float f = Mathf.Clamp01((float)(mainVP.time / mainVP.length));
                playFill.rectTransform.sizeDelta = new Vector2(Mathf.Max(8f, playTrackW * f), playFill.rectTransform.sizeDelta.y);
                if (playTime != null) playTime.text = Mmss(mainVP.time) + " / " + Mmss(mainVP.length);
            }
            UpdateCaptures();
        }
        float waveY;
        Image playFill; Text playTime; float playTrackW;

        static string Mmss(double s)
        {
            int v = Mathf.Max(0, (int)s);
            return (v / 60).ToString("00") + ":" + (v % 60).ToString("00");
        }

        // ============================================================ 그리기 (공통 틀)
        float S(float px) { return px * (textSize == 0 ? 0.88f : textSize == 2 ? 1.14f : 1f); }

        // 화면 상태에 따라 바뀌는 유리 색 (일반 회색 / 주의 갈색 / 긴급 장밋빛)
        Color glass, glassDeep, chrome;
        static readonly Color Faint = new Color(1f, 1f, 1f, 0.66f), Soft = new Color(1f, 1f, 1f, 0.16f);

        void Rebuild()
        {
            if (root == null || Page == null) return;
            if (pageRoot != null) { pageRoot.gameObject.SetActive(false); Destroy(pageRoot.gameObject); }
            buttons.Clear(); waveBars.Clear(); robotDot = null; captionText = null; clockText = null; waveText = null; playFill = null; playTime = null;
            pageRoot = NewRect("Page", root, 0, 0, RW, RH);
            if (modalRoot != null) modalRoot.SetAsLastSibling();
            var p = Page;
            bool red = p.kind == TouchPageKind.Emergency, warn = p.IsWarning;
            Color bg = red ? BgEmergency : warn ? BgCaution : BgGray;
            if (red) { glass = new Color(0.46f, 0.29f, 0.30f, 0.93f); glassDeep = new Color(0.33f, 0.20f, 0.21f, 0.96f); chrome = new Color(0.50f, 0.34f, 0.35f, 0.90f); }
            else if (warn) { glass = new Color(0.46f, 0.36f, 0.32f, 0.93f); glassDeep = new Color(0.33f, 0.25f, 0.22f, 0.96f); chrome = new Color(0.52f, 0.41f, 0.37f, 0.90f); }
            else { glass = new Color(0.40f, 0.40f, 0.41f, 0.93f); glassDeep = new Color(0.28f, 0.28f, 0.29f, 0.96f); chrome = new Color(0.47f, 0.47f, 0.48f, 0.90f); }
            cam.backgroundColor = bg;
            Fill(pageRoot, 0, 0, RW, RH, bg, 0);
            Fill(pageRoot, 0, 0, RW, RH * 0.45f, new Color(1f, 1f, 1f, 0.05f), 0);   // 위쪽이 조금 밝은 느낌

            bool sign = p.sign && signOn;
            BuildTopBar(p, warn, red);
            BuildSideRail();
            if (captionsOn) BuildCaptionBar(p);
            Fill(pageRoot, 884, 1236, 14, 14, new Color(1f, 1f, 1f, 0.7f), 7);   // 아래 화면 표시
            Fill(pageRoot, 912, 1238, 124, 10, new Color(1f, 1f, 1f, 0.7f), 5);
            if (sign) BuildSignPanel(1532f, 150f, 356f, 760f); else signVP.Stop();

            float cx1 = sign ? 1500f : 1750f;
            var c = new Rect(170f, 150f, cx1 - 170f, 1060f - 150f);
            bool mainUsed = false;
            switch (p.kind)
            {
                case TouchPageKind.Standby: BuildStandby(p, c); break;
                case TouchPageKind.Moving: BuildMoving(p, c); break;
                case TouchPageKind.Gather: BuildGather(p, c); break;
                case TouchPageKind.Welcome: BuildWelcome(p, c); break;
                case TouchPageKind.FollowMe: BuildFollow(p, c); break;
                case TouchPageKind.Explain: BuildExplain(p, c); mainUsed = true; break;
                case TouchPageKind.Question: BuildQuestion(p, c); break;
                case TouchPageKind.TourEnd: BuildTourEnd(p, c); break;
                case TouchPageKind.SurveyStart: BuildSurveyStart(p, c); break;
                case TouchPageKind.SurveyQuestion: BuildSurveyQuestion(p, c); break;
                case TouchPageKind.SurveyFree: BuildSurveyFree(p, c); break;
                case TouchPageKind.SurveyDone: BuildSurveyDone(p, c); break;
                case TouchPageKind.Bye: BuildBye(p, c); break;
                case TouchPageKind.CautionMakeWay: BuildWarning(p, c, "warning"); break;
                case TouchPageKind.CautionPause: BuildWarning(p, c, "pause"); break;
                case TouchPageKind.CautionCrowd: BuildWarning(p, c, "people"); break;
                case TouchPageKind.CautionBattery: BuildWarning(p, c, "ic_batt"); break;
                case TouchPageKind.Emergency: BuildWarning(p, c, "stop"); break;
                default: BuildGeneric(p, c); break;
            }
            if (!mainUsed) mainVP.Stop();
        }

        // ---- 위 알약 바: 홈 · 뒤로 · 제목 · 자막 · 수어 · 설정 · 배터리
        void BuildTopBar(TouchPage p, bool warn, bool red)
        {
            float x = 420f, y = 28f, w = 1080f, h = 96f;
            Card(pageRoot, x, y, w, h, chrome, 48f, 0.6f);
            IconBtn(pageRoot, x + 54f, y + 48f, 68f, "ic_home", false, "home");
            IconBtn(pageRoot, x + 132f, y + 48f, 68f, "ic_back", false, "back");
            float tx = x + 178f, tw = 520f;
            Fill(pageRoot, tx, y + 12f, tw, 72f, new Color(1f, 1f, 1f, 0.26f), 36f);
            string chip = warn ? (string.IsNullOrEmpty(p.right) ? (red ? "LED 빨강" : "LED 주황") : p.right) : "";
            float chipW = warn ? TextW(chip, 20f) + 54f : 0f;
            string title = "<b>ARI 도슨트</b>  ·  " + p.center;
            var tt = Txt(pageRoot, tx + 20f, y + 12f, tw - 40f - (warn ? chipW + 10f : 0f), 72f, title, 25f, Color.white, false, warn ? TextAnchor.MiddleRight : TextAnchor.MiddleCenter);
            tt.resizeTextForBestFit = true; tt.resizeTextMinSize = 16; tt.resizeTextMaxSize = 25;
            if (warn)
            {
                float cxp = tx + tw - 16f - chipW;
                Fill(pageRoot, cxp, y + 26f, chipW, 44f, Color.white, 22f);
                Fill(pageRoot, cxp + 16f, y + 41f, 14f, 14f, red ? Red : Orange, 7f);
                Txt(pageRoot, cxp + 36f, y + 26f, chipW - 44f, 44f, chip, 20f, Ink, true, TextAnchor.MiddleLeft);
            }
            IconBtn(pageRoot, x + 744f, y + 48f, 68f, "ic_cc", captionsOn, "set_cap_tog");
            IconBtn(pageRoot, x + 822f, y + 48f, 68f, "ic_hand", signOn, "set_sign_tog");
            IconBtn(pageRoot, x + 900f, y + 48f, 68f, "sliders", false, "settings", true);
            // 배터리
            float bx = x + 946f, by = y + 24f, bs = 48f;
            Icon(pageRoot, "ic_batt", bx, by, bs, new Color(1f, 1f, 1f, 0.85f));
            float lvl = Robot != null ? Mathf.Clamp01(Robot.battery / 100f) : 1f;
            Fill(pageRoot, bx + bs * 0.16f, by + bs * 0.37f, Mathf.Max(2f, bs * 0.6f * lvl), bs * 0.26f, lvl < 0.2f ? new Color(1f, 0.45f, 0.35f) : new Color(1f, 1f, 1f, 0.85f), 2f);
            Txt(pageRoot, bx + 52f, y, 80f, h, (Robot != null ? Robot.battery.ToString("F0") : "100") + "%", 22f, Faint, false, TextAnchor.MiddleLeft);
        }

        // ---- 왼쪽 세로 버튼: 가(글자 크기) · 소리 · 직원 호출
        void BuildSideRail()
        {
            float x = 36f, y = 470f, w = 92f, h = 330f;
            Card(pageRoot, x, y, w, h, chrome, 46f, 0.6f);
            float cx = x + w * 0.5f;
            Fill(pageRoot, cx - 36f, y + 20f, 72f, 72f, Soft, 36f);
            Txt(pageRoot, cx - 36f, y + 20f, 72f, 72f, "가", textSize == 2 ? 34f : textSize == 0 ? 24f : 29f, Color.white, true, TextAnchor.MiddleCenter);
            AddButton(pageRoot, new Rect(cx - 36f, y + 20f, 72f, 72f), "set_txt_cycle");
            IconBtn(pageRoot, cx, y + 165f, 72f, "ic_speaker", voiceOn, "set_voice_tog");
            IconBtn(pageRoot, cx, y + 274f, 72f, "ic_bell", false, "call_staff");
        }

        // ---- 아래 자막 바: 아리 얼굴 · "도슨트 아리 · 자막" · 자막 · 음성 안내 중
        void BuildCaptionBar(TouchPage p)
        {
            float x = 380f, y = 1090f, w = 1120f, h = 104f;
            Card(pageRoot, x, y, w, h, chrome, 52f, 0.7f);
            Fill(pageRoot, x + 14f, y + 14f, 76f, 76f, new Color(0.87f, 0.87f, 0.87f), 38f);
            Icon(pageRoot, "ari_face", x + 24f, y + 24f, 56f, Ink);
            Txt(pageRoot, x + 110f, y + 12f, 400f, 30f, "도슨트 아리 · 자막", 19f, Faint, false, TextAnchor.MiddleLeft);
            string text = p.captionBar ? p.caption : (string.IsNullOrEmpty(p.caption) ? p.note : p.caption);
            captionText = Txt(pageRoot, x + 110f, y + 40f, w - 110f - 230f, 56f, text, S(29f), Color.white, false, TextAnchor.MiddleLeft);
            captionText.resizeTextForBestFit = true; captionText.resizeTextMinSize = 15; captionText.resizeTextMaxSize = (int)S(29f);
            Icon(pageRoot, "ic_wave", x + w - 214f, y + 32f, 40f, new Color(1f, 1f, 1f, 0.85f));
            Txt(pageRoot, x + w - 166f, y, 150f, h, voiceOn ? "음성 안내 중" : "음성 꺼짐", 21f, Faint, false, TextAnchor.MiddleLeft);
        }

        // ---- 오른쪽 수어 통역 카드
        void BuildSignPanel(float x, float y, float w, float h)
        {
            Card(pageRoot, x, y, w, h, glass, 40f, 1f);
            Txt(pageRoot, x + 28f, y + 18f, 200f, 52f, "수어 통역", 23f, new Color(1f, 1f, 1f, 0.85f), true, TextAnchor.MiddleLeft);
            Fill(pageRoot, x + w - 116f, y + 25f, 90f, 38f, new Color(0f, 0f, 0f, 0.35f), 19f);
            Fill(pageRoot, x + w - 102f, y + 38f, 12f, 12f, new Color(0.95f, 0.25f, 0.22f), 6f);
            Txt(pageRoot, x + w - 86f, y + 25f, 56f, 38f, "LIVE", 19f, Color.white, true, TextAnchor.MiddleCenter);
            float ix = x + 16f, iy = y + 80f, iw = w - 32f, ih = h - 96f;
            string path = VideoLibrary.Find("sign/" + Page.signKey);
            if (path == null) path = VideoLibrary.Find("sign/default");
            if (path != null)
            {
                var clip = Clip(pageRoot, ix, iy, iw, ih, 30f, glassDeep);
                var signImg = Raw(clip, 0, 0, iw, ih, signRT, Color.white);
                Cover(signImg, signRT.width, signRT.height, iw, ih);
                PlayIfChanged(signVP, path);
                return;
            }
            signVP.Stop();
            Fill(pageRoot, ix, iy, iw, ih, glassDeep, 30f);
            Icon(pageRoot, "ic_sign", ix + iw * 0.5f - 60f, iy + ih * 0.5f - 110f, 120f, Color.white);
            Txt(pageRoot, ix, iy + ih * 0.5f + 24f, iw, 44f, "수어 영상", 24f, Faint, false, TextAnchor.MiddleCenter);
        }

        static void PlayIfChanged(VideoPlayer vp, string path)
        {
            if (vp.url == path && (vp.isPlaying || vp.isPrepared)) { if (!vp.isPlaying) vp.Play(); return; }
            vp.Stop();
            vp.url = path;
            vp.Play();
        }

        // ============================================================ 화면별 배치
        void BuildGeneric(TouchPage p, Rect c)
        {
            float cw = Mathf.Min(1000f, c.width - 80f), ch = 460f, x = c.center.x - cw * 0.5f, y = c.center.y - ch * 0.5f;
            Card(pageRoot, x, y, cw, ch, glass, 44f, 1f);
            Txt(pageRoot, x + 56f, y + 48f, cw - 112f, 80f, p.title, S(48f), Color.white, true, TextAnchor.MiddleLeft).resizeTextForBestFit = true;
            Txt(pageRoot, x + 56f, y + 140f, cw - 112f, 200f, p.sub, S(28f), Faint, false, TextAnchor.UpperLeft).lineSpacing = 1.15f;
            if (!string.IsNullOrEmpty(p.primary)) Btn(pageRoot, x + 56f, y + ch - 120f, BtnW(p.primary, 30f, false), 72f, p.primary, true, p.primaryId, null);
        }

        // 01 대기 · 충전 중
        void BuildStandby(TouchPage p, Rect c)
        {
            float mid = c.center.x;
            ShadowAt(pageRoot, mid - 100f, 190f, 200f, 200f, 100f, 0.8f);
            Fill(pageRoot, mid - 100f, 190f, 200f, 200f, new Color(0.9f, 0.9f, 0.9f), 100f);
            Icon(pageRoot, "ari_face", mid - 70f, 220f, 140f, Ink);
            TxtS(pageRoot, c.x, 420f, c.width, 90f, p.title, S(58f), Color.white, true, TextAnchor.MiddleCenter);
            TxtS(pageRoot, c.x, 505f, c.width, 46f, p.sub, S(26f), Faint, false, TextAnchor.MiddleCenter);
            // 다음 투어 시계 칩
            float pw = 520f, px = mid - pw * 0.5f;
            Card(pageRoot, px, 572f, pw, 64f, glass, 32f, 0.5f);
            Txt(pageRoot, px + 30f, 572f, 260f, 64f, "다음 도슨트 투어", S(23f), Faint, false, TextAnchor.MiddleLeft);
            clockText = Txt(pageRoot, px + 250f, 572f, pw - 280f, 64f, p.clock, S(27f), Color.white, true, TextAnchor.MiddleRight);
            var list = AllExhibits();
            TxtS(pageRoot, c.x, 670f, c.width, 40f, "오늘 관람 작품" + (list.Count > 0 ? " " + list.Count + "점" : ""), S(22f), Faint, false, TextAnchor.MiddleCenter);
            ThumbRow(pageRoot, list, mid, 724f, 160f, 190f, c.width - 60f, false, null);
        }

        // 02 혼자 이동 중
        void BuildMoving(TouchPage p, Rect c)
        {
            float mid = c.center.x;
            ShadowAt(pageRoot, mid - 90f, 250f, 180f, 180f, 90f, 0.9f);
            Fill(pageRoot, mid - 90f, 250f, 180f, 180f, glass, 90f);
            Icon(pageRoot, "ic_arrow_r", mid - 46f, 296f, 92f, Color.white);
            TxtS(pageRoot, c.x, 460f, c.width, 90f, p.title, S(60f), Color.white, true, TextAnchor.MiddleCenter);
            TxtS(pageRoot, c.x, 548f, c.width, 46f, "목적지 · " + p.destination, S(26f), Faint, false, TextAnchor.MiddleCenter);
            string[] st = { "Station", "셔터", "Storage", "Main" };
            float[] wd = new float[st.Length];
            float total = 24f, arrow = 40f;
            for (int i = 0; i < st.Length; i++) { wd[i] = TextW(st[i], S(23f)) + 52f; total += wd[i]; }
            total += arrow * (st.Length - 1);
            float x = mid - total * 0.5f, y = 628f;
            Card(pageRoot, x, y, total, 84f, glass, 42f, 0.8f);
            x += 12f;
            for (int i = 0; i < st.Length; i++)
            {
                bool on = i == p.routeStage;
                if (on) Fill(pageRoot, x, y + 10f, wd[i], 64f, Color.white, 32f);
                Txt(pageRoot, x, y + 10f, wd[i], 64f, st[i], S(23f), on ? Ink : Faint, on, TextAnchor.MiddleCenter);
                x += wd[i];
                if (i < st.Length - 1) { Txt(pageRoot, x, y, arrow, 84f, "›", 32f, Faint, false, TextAnchor.MiddleCenter); x += arrow; }
            }
        }

        // 03 투어 집결
        void BuildGather(TouchPage p, Rect c)
        {
            float mid = c.center.x, cw = 900f, x = mid - cw * 0.5f, y = 230f, ch = 430f;
            Card(pageRoot, x, y, cw, ch, glass, 44f, 1f);
            Txt(pageRoot, x + 56f, y + 44f, cw - 112f, 60f, p.title, S(42f), Color.white, true, TextAnchor.MiddleLeft);
            Txt(pageRoot, x + 56f, y + 104f, cw - 112f, 40f, p.sub, S(23f), Faint, false, TextAnchor.MiddleLeft);
            string n = p.count.ToString();
            float nw = 92f * n.Length;
            Txt(pageRoot, x + 50f, y + 150f, nw + 20f, 170f, n, 150, Color.white, true, TextAnchor.LowerLeft);
            Txt(pageRoot, x + 64f + nw, y + 150f, 260f, 150f, "/ " + p.needed + "명", S(40f), Faint, false, TextAnchor.LowerLeft);
            int reg = Mathf.Max(p.registered, p.needed);
            float ps = 56f, gap = 10f, px = x + cw - 56f - reg * ps - (reg - 1) * gap;
            for (int i = 0; i < reg; i++) Icon(pageRoot, i < p.count ? "person_fill" : "person_line", px + i * (ps + gap), y + 252f, ps, i < p.count ? Color.white : Faint);
            float frac = p.needed > 0 ? Mathf.Clamp01(p.count / (float)p.needed) : 0f;
            Fill(pageRoot, x + 56f, y + 336f, cw - 112f, 10f, new Color(1f, 1f, 1f, 0.25f), 5f);
            Fill(pageRoot, x + 56f, y + 336f, Mathf.Max(10f, (cw - 112f) * frac), 10f, Color.white, 5f);
            Txt(pageRoot, x + 56f, y + 358f, cw - 112f, 44f, p.note, S(21f), Faint, false, TextAnchor.MiddleLeft);
            var list = p.tour != null && p.tour.Count > 0 ? p.tour : AllExhibits();
            TxtS(pageRoot, c.x, 700f, c.width, 40f, "오늘 관람 작품 " + list.Count + "점", S(22f), Faint, false, TextAnchor.MiddleCenter);
            ThumbRow(pageRoot, list, mid, 752f, 120f, 140f, cw, false, null);
        }

        // 04 투어 시작 (환영)
        void BuildWelcome(TouchPage p, Rect c)
        {
            float mid = c.center.x, cw = 1000f, ch = 640f, x = mid - cw * 0.5f, y = 200f;
            ShadowAt(pageRoot, x, y, cw, ch, 44f, 1f);
            var card = Clip(pageRoot, x, y, cw, ch, 44f, glass);
            var list = AllExhibits();
            int n = Mathf.Min(4, list.Count);
            float sh = 300f;
            for (int i = 0; i < n; i++)
            {
                var th = ThumbOf(list[i]);
                float sw = cw / n;
                if (th == null) { Fill(card, i * sw, 0, sw, sh, glassDeep, 0); continue; }
                var ri = Raw(card, i * sw, 0, sw + 1f, sh, th, Color.white);
                Cover(ri, th.width, th.height, sw + 1f, sh);
            }
            if (n == 0) Fill(card, 0, 0, cw, sh, glassDeep, 0);
            Txt(card, 52f, 326f, cw - 104f, 70f, p.title, S(50f), Color.white, true, TextAnchor.MiddleLeft);
            Txt(card, 52f, 398f, cw - 104f, 44f, p.sub, S(24f), Faint, false, TextAnchor.MiddleLeft);
            Chips(card, 52f, 458f, p.chips, 48f);
            float bw = BtnW(p.primary + "  →", 28f, false);
            Btn(card, 52f, 540f, bw, 72f, p.primary + "  →", true, p.primaryId, null);
            Btn(card, 52f + bw + 16f, 540f, BtnW(p.secondary, 26f, false), 72f, p.secondary, false, p.secondaryId, null);
        }

        // 06 이동 · 다음 작품 (미니맵)
        void BuildFollow(TouchPage p, Rect c)
        {
            float mid = c.center.x, cw = Mathf.Min(1100f, c.width - 40f), ch = 480f, x = mid - cw * 0.5f, y = 300f;
            ShadowAt(pageRoot, x, y, cw, ch, 44f, 1f);
            var card = Clip(pageRoot, x, y, cw, ch, 44f, glass);
            float lw = 400f;
            var th = ThumbOf(p.exhibit);
            if (th != null) { var ri = Raw(card, 0, 0, lw, ch, th, Color.white); Cover(ri, th.width, th.height, lw, ch); }
            else
            {
                Fill(card, 0, 0, lw, ch, glassDeep, 0);
                Icon(card, "ic_arrow_r", lw * 0.5f - 50f, ch * 0.5f - 80f, 100f, Color.white);
                Txt(card, 0, ch * 0.5f + 30f, lw, 50f, "출구", 30f, Faint, true, TextAnchor.MiddleCenter);
            }
            float rx = lw + 40f, rw = cw - rx - 44f;
            int n = p.total > 0 ? p.total : p.tour != null ? p.tour.Count : 0;
            float dx = rx;
            for (int i = 0; i < n; i++)
            {
                bool cur = i == p.index - 1, done = i < p.index - 1;
                if (cur) { Fill(card, dx, 40f, 34f, 12f, Color.white, 6f); dx += 44f; }
                else { Fill(card, dx, 40f, 12f, 12f, done ? Color.white : new Color(1f, 1f, 1f, 0.35f), 6f); dx += 22f; }
            }
            if (n > 0 && p.index > 0) Txt(card, dx + 8f, 26f, 120f, 40f, p.index + " / " + n, 19f, Faint, false, TextAnchor.MiddleLeft);
            Txt(card, rx, 72f, rw, 34f, p.exhibit != null ? "다음 작품" : "다음 목적지", S(20f), Faint, false, TextAnchor.MiddleLeft);
            var tt = Txt(card, rx, 104f, rw, 64f, p.title, S(42f), Color.white, true, TextAnchor.MiddleLeft);
            tt.resizeTextForBestFit = true; tt.resizeTextMinSize = 24;
            Txt(card, rx, 166f, rw, 36f, p.sub, S(21f), Faint, false, TextAnchor.MiddleLeft);
            BuildMiniMap(new Rect(x + rx, y + 218f, rw, 176f), p);
            Icon(card, "ic_arrow_r", rx, 416f, 32f, Color.white);
            Txt(card, rx + 46f, 404f, rw - 46f, 56f, p.note, S(25f), Color.white, true, TextAnchor.MiddleLeft);
        }

        // 07 작품 해설 (가운데 카드 + 양옆 다른 작품)
        void BuildExplain(TouchPage p, Rect c)
        {
            float mid = c.center.x, cw = 660f, ch = 886f, x = mid - cw * 0.5f, y = 140f;
            var list = AllExhibits();
            int k = p.exhibit != null ? list.IndexOf(p.exhibit) : -1;
            if (k >= 0)
            {
                SideCard(k - 2, list, x - 360f, y + 210f, 220f, 470f, 0.4f);
                SideCard(k + 2, list, x + cw + 140f, y + 210f, 220f, 470f, 0.4f);
                SideCard(k - 1, list, x - 230f, y + 130f, 280f, 630f, 0.15f);
                SideCard(k + 1, list, x + cw - 50f, y + 130f, 280f, 630f, 0.15f);
            }
            ShadowAt(pageRoot, x, y, cw, ch, 44f, 1.1f);
            var card = Clip(pageRoot, x, y, cw, ch, 44f, glass);
            // 위: 작품 영상 (없으면 작품 이미지)
            float ih = 430f;
            string vpath = p.exhibit != null ? VideoLibrary.Find("exhibit_" + p.exhibit.order) : null;
            if (vpath != null)
            {
                var mainImg = Raw(card, 0, 0, cw, ih, mainRT, Color.white);
                Cover(mainImg, mainRT.width, mainRT.height, cw, ih);
                PlayIfChanged(mainVP, vpath);
            }
            else
            {
                mainVP.Stop();
                var th = ThumbOf(p.exhibit);
                if (th != null) { var ri = Raw(card, 0, 0, cw, ih, th, Color.white); Cover(ri, th.width, th.height, cw, ih); }
                else { Fill(card, 0, 0, cw, ih, glassDeep, 0); Txt(card, 0, 0, cw, ih, "작품 이미지", 30f, Faint, false, TextAnchor.MiddleCenter); }
            }
            // 이미지 위 작은 버튼 (모양만)
            Color dark = new Color(0f, 0f, 0f, 0.42f);
            Fill(card, 24f, 24f, 60f, 60f, dark, 30f); Icon(card, "ic_back", 40f, 40f, 28f, Color.white);
            Fill(card, cw * 0.5f - 92f, 28f, 184f, 52f, dark, 26f); Icon(card, "ic_expand", cw * 0.5f - 72f, 42f, 24f, Color.white);
            Txt(card, cw * 0.5f - 42f, 28f, 120f, 52f, "크게 보기", 20f, Color.white, true, TextAnchor.MiddleLeft);
            Fill(card, cw - 84f, 24f, 60f, 60f, dark, 30f); Icon(card, "ic_minus", cw - 68f, 40f, 28f, Color.white);
            // 아래: 제목 · 요약 · 정보 · 재생 · 버튼
            var t = Txt(card, 40f, ih + 22f, cw - 200f, 60f, p.title, S(40f), Color.white, true, TextAnchor.MiddleLeft);
            t.resizeTextForBestFit = true; t.resizeTextMinSize = 24; t.resizeTextMaxSize = (int)S(40f);
            Txt(card, cw - 160f, ih + 22f, 120f, 60f, p.exhibit != null ? p.exhibit.year : "", 20f, Faint, true, TextAnchor.MiddleRight);
            var body = Txt(card, 40f, ih + 86f, cw - 80f, 150f, p.sub, S(24f), new Color(1f, 1f, 1f, 0.92f), false, TextAnchor.UpperLeft);
            body.lineSpacing = 1.12f; body.resizeTextForBestFit = true; body.resizeTextMinSize = 15; body.resizeTextMaxSize = (int)S(24f);
            Txt(card, 40f, ih + 240f, cw - 80f, 34f, p.note, S(19f), Faint, false, TextAnchor.MiddleLeft).resizeTextForBestFit = true;
            float py = ih + 286f;
            Fill(card, 40f, py, 56f, 56f, Color.white, 28f);
            if (vpath != null)
            {
                Icon(card, "ic_pause", 54f, py + 14f, 28f, Ink);
                playTrackW = cw - 112f - 200f;
                Fill(card, 112f, py + 24f, playTrackW, 8f, new Color(1f, 1f, 1f, 0.3f), 4f);
                playFill = Fill(card, 112f, py + 24f, 8f, 8f, Color.white, 4f);
                playTime = Txt(card, cw - 190f, py, 150f, 56f, "00:00 / 00:00", 19f, Faint, false, TextAnchor.MiddleRight);
            }
            else
            {
                Icon(card, "ic_wave", 54f, py + 14f, 28f, Ink);
                Txt(card, 112f, py, cw - 152f, 56f, "아리가 해설하고 있어요", S(21f), Faint, false, TextAnchor.MiddleLeft);
            }
            float bw = (cw - 96f) * 0.5f, by = py + 80f;
            Btn(card, 40f, by, bw, 70f, p.primary, true, p.primaryId, null);
            Btn(card, 56f + bw, by, bw, 70f, p.secondary, false, p.secondaryId, null);
        }

        void SideCard(int i, List<Exhibit> list, float x, float y, float w, float h, float dim)
        {
            if (i < 0 || i >= list.Count) return;
            ShadowAt(pageRoot, x, y, w, h, 34f, 0.7f);
            var cl = Pic(pageRoot, x, y, w, h, ThumbOf(list[i]), 34f);
            Fill(cl, 0, 0, w, h, new Color(0.75f, 0.75f, 0.75f, dim), 0);
        }

        // 08 질문하기
        void BuildQuestion(TouchPage p, Rect c)
        {
            float mid = c.center.x, cw = 900f, x = mid - cw * 0.5f;
            int nf = ExhibitContent.Faq.Length;
            bool ans = !string.IsNullOrEmpty(p.answer);
            float ch = 40f + 96f + 20f + 96f + (ans ? 146f : 0f) + 24f + 36f + nf * 84f + 12f + 64f + 40f;
            float y = Mathf.Max(150f, c.center.y - ch * 0.5f);
            ShadowAt(pageRoot, x, y, cw, ch, 44f, 1f);
            var card = Clip(pageRoot, x, y, cw, ch, 44f, glass);
            Pic(card, 40f, 40f, 86f, 86f, ThumbOf(p.exhibit), 18f);
            Txt(card, 146f, 42f, cw - 186f, 32f, (p.exhibit != null ? p.exhibit.titleKo + " · 작품 " + p.exhibit.order : "작품"), S(19f), Faint, false, TextAnchor.MiddleLeft);
            Txt(card, 146f, 72f, cw - 186f, 56f, p.title, S(36f), Color.white, true, TextAnchor.MiddleLeft);
            float by = 156f;
            Fill(card, 40f, by, cw - 80f, 96f, new Color(0f, 0f, 0f, 0.3f), 48f);
            if (p.listening)
            {
                waveY = by + 48f;
                for (int i = 0; i < 10; i++) waveBars.Add(Fill(card, 80f + i * 20f, waveY - 14f, 10f, 28f, Color.white, 5f).rectTransform);
                waveText = Txt(card, 300f, by, cw - 560f, 96f, "듣고 있어요…", S(25f), Faint, false, TextAnchor.MiddleLeft);
            }
            else
            {
                Icon(card, "mic", 76f, by + 26f, 44f, Color.white);
                Txt(card, 140f, by, cw - 400f, 96f, string.IsNullOrEmpty(p.heard) ? "질문하기를 누르고 말씀해 주세요" : p.heard, S(25f), Color.white, !string.IsNullOrEmpty(p.heard), TextAnchor.MiddleLeft).resizeTextForBestFit = true;
            }
            Fill(card, cw - 240f, by + 18f, 180f, 60f, new Color(1f, 1f, 1f, 0.2f), 30f);
            Txt(card, cw - 240f, by + 18f, 180f, 60f, "글자로 입력", 21f, Color.white, true, TextAnchor.MiddleCenter);
            float yy = by + 96f + 20f;
            if (ans)
            {
                Fill(card, 40f, yy, cw - 80f, 130f, Soft, 24f);
                Txt(card, 68f, yy + 10f, 300f, 34f, "아리의 답", S(19f), Faint, true, TextAnchor.MiddleLeft);
                var a = Txt(card, 68f, yy + 44f, cw - 136f, 80f, p.answer, S(23f), Color.white, false, TextAnchor.UpperLeft);
                a.resizeTextForBestFit = true; a.resizeTextMinSize = 14; a.resizeTextMaxSize = (int)S(23f);
                yy += 146f;
            }
            Txt(card, 44f, yy, cw - 88f, 36f, "자주 묻는 질문", S(19f), Faint, false, TextAnchor.MiddleLeft);
            yy += 40f;
            for (int i = 0; i < nf; i++)
            {
                Fill(card, 40f, yy, cw - 80f, 72f, Soft, 22f);
                Txt(card, 70f, yy, cw - 180f, 72f, ExhibitContent.Faq[i], S(23f), Color.white, false, TextAnchor.MiddleLeft);
                Icon(card, "ic_chev_r", cw - 86f, yy + 23f, 26f, Faint);
                AddButton(card, new Rect(40f, yy, cw - 80f, 72f), "faq" + i);
                yy += 84f;
            }
            string back = "‹  " + p.primary;
            Btn(card, 40f, yy + 12f, BtnW(back, 24f, false), 64f, back, false, p.primaryId, null);
        }

        // 09 투어 마무리
        void BuildTourEnd(TouchPage p, Rect c)
        {
            float mid = c.center.x;
            TxtS(pageRoot, c.x, 270f, c.width, 90f, p.title, S(54f), Color.white, true, TextAnchor.MiddleCenter);
            TxtS(pageRoot, c.x, 352f, c.width, 44f, p.sub, S(24f), Faint, false, TextAnchor.MiddleCenter);
            ThumbRow(pageRoot, p.tour, mid, 430f, 150f, 176f, c.width - 40f, true, p.skipped);
            TxtS(pageRoot, c.x, 636f, c.width, 44f, p.note, S(22f), Faint, false, TextAnchor.MiddleCenter);
            float w1 = BtnW(p.primary, 26f, false), w2 = BtnW(p.secondary, 26f, false), gap = 18f;
            float bx = mid - (w1 + gap + w2) * 0.5f;
            Btn(pageRoot, bx, 700f, w1, 70f, p.primary, true, p.primaryId, null);
            Btn(pageRoot, bx + w1 + gap, 700f, w2, 70f, p.secondary, false, p.secondaryId, null, false, true);
        }

        // 10 만족도 설문 안내
        void BuildSurveyStart(TouchPage p, Rect c)
        {
            float mid = c.center.x, cw = 800f, ch = 470f, x = mid - cw * 0.5f, y = c.center.y - ch * 0.5f;
            ShadowAt(pageRoot, x, y, cw, ch, 44f, 1f);
            var card = Clip(pageRoot, x, y, cw, ch, 44f, glass);
            Fill(card, 48f, 48f, 72f, 72f, Soft, 20f);
            Icon(card, "clipboard", 62f, 62f, 44f, Color.white);
            Txt(card, 48f, 140f, cw - 96f, 70f, p.title, S(46f), Color.white, true, TextAnchor.MiddleLeft);
            Chips(card, 48f, 222f, p.chips, 46f);
            Txt(card, 48f, 286f, cw - 96f, 44f, p.sub, S(21f), Faint, false, TextAnchor.MiddleLeft);
            float w1 = BtnW(p.primary, 26f, false);
            Btn(card, 48f, 356f, w1, 70f, p.primary, true, p.primaryId, null);
            Btn(card, 64f + w1, 356f, BtnW(p.secondary, 26f, false), 70f, p.secondary, false, p.secondaryId, null);
        }

        void Progress(Transform card, float x, float y, float w, float frac, string label)
        {
            Fill(card, x, y, w - 150f, 8f, new Color(1f, 1f, 1f, 0.25f), 4f);
            Fill(card, x, y, Mathf.Max(8f, (w - 150f) * Mathf.Clamp01(frac)), 8f, Color.white, 4f);
            Txt(card, x + w - 140f, y - 16f, 140f, 40f, label, 19f, Faint, false, TextAnchor.MiddleRight);
        }

        // 11 설문 문항 (얼굴 5단계)
        void BuildSurveyQuestion(TouchPage p, Rect c)
        {
            float mid = c.center.x, cw = 1000f, ch = 540f, x = mid - cw * 0.5f, y = c.center.y - ch * 0.5f;
            ShadowAt(pageRoot, x, y, cw, ch, 44f, 1f);
            var card = Clip(pageRoot, x, y, cw, ch, 44f, glass);
            Progress(card, 48f, 52f, cw - 96f, (p.qIndex + 1f) / Mathf.Max(1, p.qTotal), (p.qIndex + 1) + " / " + p.qTotal);
            var t = Txt(card, 48f, 84f, cw - 96f, 70f, p.title, S(36f), Color.white, true, TextAnchor.MiddleLeft);
            t.resizeTextForBestFit = true; t.resizeTextMinSize = 22; t.resizeTextMaxSize = (int)S(36f);
            int n = p.labels != null ? p.labels.Length : 5;
            float gap = 16f, tw = (cw - 96f - gap * (n - 1)) / n, th = 200f, ty = 180f;
            for (int i = 0; i < n; i++)
            {
                float tx = 48f + i * (tw + gap);
                bool sel = i == p.selected;
                if (sel) { ShadowAt(card, tx, ty, tw, th, 26f, 0.6f); Fill(card, tx, ty, tw, th, Color.white, 26f); }
                else Fill(card, tx, ty, tw, th, Soft, 26f);
                Icon(card, "face" + (i + 1), tx + tw * 0.5f - 38f, ty + 36f, 76f, sel ? Ink : Color.white);
                Txt(card, tx + 6f, ty + 128f, tw - 12f, 50f, p.labels != null ? p.labels[i] : "", S(21f), sel ? Ink : Faint, sel, TextAnchor.MiddleCenter).resizeTextForBestFit = true;
                AddButton(card, new Rect(tx, ty, tw, th), "r" + i);
            }
            Btn(card, 48f, 424f, BtnW(p.secondary, 24f, false), 68f, p.secondary, false, p.secondaryId, null);
            float w1 = BtnW(p.primary, 24f, false);
            Btn(card, cw - 48f - w1, 424f, w1, 68f, p.primary, true, p.primaryId, null, p.selected < 0);
        }

        // 12 자유 의견
        void BuildSurveyFree(TouchPage p, Rect c)
        {
            float mid = c.center.x, cw = 1000f, ch = 620f, x = mid - cw * 0.5f, y = c.center.y - ch * 0.5f;
            ShadowAt(pageRoot, x, y, cw, ch, 44f, 1f);
            var card = Clip(pageRoot, x, y, cw, ch, 44f, glass);
            Progress(card, 48f, 52f, cw - 96f, 1f, p.qTotal + " / " + p.qTotal + " · 선택");
            Txt(card, 48f, 84f, cw - 96f, 64f, p.title, S(36f), Color.white, true, TextAnchor.MiddleLeft);
            Txt(card, 48f, 150f, cw - 96f, 34f, "의견 (선택)", S(19f), Faint, false, TextAnchor.MiddleLeft);
            Fill(card, 48f, 194f, cw - 96f, 270f, new Color(0f, 0f, 0f, 0.28f), 24f);
            bool empty = string.IsNullOrEmpty(p.freeText);
            Txt(card, 76f, 216f, cw - 152f, 226f, empty ? "좋았던 점, 아쉬웠던 점을 자유롭게 적어 주세요" : p.freeText + (p.typing ? "|" : ""),
                S(24f), empty ? new Color(1f, 1f, 1f, 0.45f) : Color.white, false, TextAnchor.UpperLeft).lineSpacing = 1.15f;
            Btn(card, 48f, 504f, BtnW("말로 남기기", 24f, true), 68f, "말로 남기기", false, "speak", "mic");
            float w1 = BtnW(p.primary, 24f, false), w2 = BtnW(p.secondary, 24f, false);
            Btn(card, cw - 48f - w1, 504f, w1, 68f, p.primary, true, p.primaryId, null);
            Btn(card, cw - 64f - w1 - w2, 504f, w2, 68f, p.secondary, false, p.secondaryId, null);
        }

        // 13 설문 완료
        void BuildSurveyDone(TouchPage p, Rect c)
        {
            float mid = c.center.x;
            ShadowAt(pageRoot, mid - 75f, 330f, 150f, 150f, 75f, 0.8f);
            Fill(pageRoot, mid - 75f, 330f, 150f, 150f, Color.white, 75f);
            Icon(pageRoot, "check", mid - 46f, 359f, 92f, Ink);
            TxtS(pageRoot, c.x, 506f, c.width, 80f, p.title, S(48f), Color.white, true, TextAnchor.MiddleCenter);
            TxtS(pageRoot, c.x, 580f, c.width, 40f, p.sub, S(22f), Faint, false, TextAnchor.MiddleCenter);
            if (!string.IsNullOrEmpty(p.primary))
            {
                float w = BtnW(p.primary, 26f, false);
                Btn(pageRoot, mid - w * 0.5f, 640f, w, 70f, p.primary, true, p.primaryId, null);
            }
        }

        // 14 투어 종료
        void BuildBye(TouchPage p, Rect c)
        {
            float mid = c.center.x;
            Fill(pageRoot, mid - 105f, 320f, 210f, 210f, new Color(1f, 1f, 1f, 0.32f), 105f);
            Icon(pageRoot, "ari_smile", mid - 78f, 347f, 156f, Color.white);
            TxtS(pageRoot, c.x, 560f, c.width, 90f, p.title, S(58f), Color.white, true, TextAnchor.MiddleCenter);
            TxtS(pageRoot, c.x, 642f, c.width, 44f, p.sub, S(24f), Faint, false, TextAnchor.MiddleCenter);
        }

        // A1~A5 주의 (주황 카드) · 긴급 (빨강 카드)
        void BuildWarning(TouchPage p, Rect c, string icon)
        {
            bool red = p.kind == TouchPageKind.Emergency, crowd = p.kind == TouchPageKind.CautionCrowd && p.exhibit != null;
            Color col = red ? Red : Orange, fg = red ? Color.white : WarnInk;
            int lines = 1 + (p.title ?? "").Split('\n').Length - 1;
            float th = 68f * lines;
            float cw = 860f, ch = 230f + th + (crowd || red ? 86f : 0f), mid = c.center.x, x = mid - cw * 0.5f, y = c.center.y - ch * 0.5f - 20f;
            Card(pageRoot, x, y, cw, ch, col, 44f, 1.3f);
            Fill(pageRoot, mid - 55f, y + 40f, 110f, 110f, new Color(1f, 1f, 1f, red ? 0.22f : 0.3f), 55f);
            Icon(pageRoot, icon, mid - 34f, y + 61f, 68f, fg);
            var t = Txt(pageRoot, x + 40f, y + 166f, cw - 80f, th, p.title, S(46f), fg, true, TextAnchor.MiddleCenter);
            t.lineSpacing = 1.0f; t.resizeTextForBestFit = true; t.resizeTextMinSize = 26; t.resizeTextMaxSize = (int)S(46f);
            float sy = y + 172f + th;
            Txt(pageRoot, x + 40f, sy, cw - 80f, 40f, p.sub, S(22f), new Color(fg.r, fg.g, fg.b, 0.85f), false, TextAnchor.MiddleCenter).resizeTextForBestFit = true;
            if (crowd)
            {
                string label = "다음 작품   <b>" + p.exhibit.order + ". " + p.exhibit.titleKo + "</b>";
                float pw = Mathf.Min(cw - 120f, TextW("다음 작품   " + p.exhibit.order + ". " + p.exhibit.titleKo, 22f) + 110f);
                float px = mid - pw * 0.5f, py = sy + 54f;
                Fill(pageRoot, px, py, pw, 64f, new Color(0.16f, 0.1f, 0.07f, 0.88f), 32f);
                Pic(pageRoot, px + 8f, py + 8f, 48f, 48f, ThumbOf(p.exhibit), 24f);
                Txt(pageRoot, px + 70f, py, pw - 86f, 64f, label, 22f, Color.white, false, TextAnchor.MiddleLeft).resizeTextForBestFit = true;
            }
            else if (red)
            {
                string label = "직원 호출 완료 · 이동하고 있어요";
                float pw = TextW(label, 21f) + 80f, px = mid - pw * 0.5f, py = sy + 54f;
                Fill(pageRoot, px, py, pw, 58f, Color.white, 29f);
                Fill(pageRoot, px + 24f, py + 23f, 12f, 12f, Red, 6f);
                Txt(pageRoot, px + 46f, py, pw - 60f, 58f, label, 21f, Red, true, TextAnchor.MiddleLeft);
            }
        }

        // ---- 05 보기·듣기 설정 (창)
        void BuildModal()
        {
            if (modalRoot != null) { modalRoot.gameObject.SetActive(false); Destroy(modalRoot.gameObject); modalRoot = null; }
            modalButtons.Clear();
            if (!SettingsOpen) return;
            modalRoot = NewRect("Settings", root, 0, 0, RW, RH);
            Fill(modalRoot, 0, 0, RW, RH, new Color(0f, 0f, 0f, 0.32f), 0);
            float w = 820f, h = 840f, x = RW * 0.5f - w * 0.5f, y = 190f;
            Card(modalRoot, x, y, w, h, new Color(0.19f, 0.19f, 0.2f, 0.97f), 44f, 1.4f);
            Txt(modalRoot, x + 52f, y + 40f, w - 104f, 64f, "보기 · 듣기 설정", 36f, Color.white, true, TextAnchor.MiddleLeft);
            float ry = y + 128f;
            SettingRow(ref ry, x, w, "자막", null, new[] { "켜기", "끄기" }, new[] { "set_cap_on", "set_cap_off" }, captionsOn ? 0 : 1);
            SettingRow(ref ry, x, w, "수어 영상", null, new[] { "켜기", "끄기" }, new[] { "set_sign_on", "set_sign_off" }, signOn ? 0 : 1);
            SettingRow(ref ry, x, w, "음성 안내", "화면 내용과 버튼을 소리로 읽어 줘요", new[] { "켜기", "끄기" }, new[] { "set_voice_on", "set_voice_off" }, voiceOn ? 0 : 1);
            SettingRow(ref ry, x, w, "글자 크기", null, new[] { "작게", "보통", "크게" }, new[] { "set_txt_0", "set_txt_1", "set_txt_2" }, textSize);
            // 소리 크기: − ▮▮▮▯▯ +
            Txt(modalRoot, x + 52f, ry, 300f, 104f, "소리 크기", 27f, Color.white, false, TextAnchor.MiddleLeft);
            float bx = x + w - 52f - 60f;
            ModalCircle(bx, ry + 22f, 60f, "+", "set_vol_up");
            for (int i = 4; i >= 0; i--)
            {
                float sx = bx - 26f - (5 - i) * 24f;
                Fill(modalRoot, sx, ry + 34f, 16f, 36f, i < volume ? Color.white : new Color(1f, 1f, 1f, 0.22f), 4f);
            }
            ModalCircle(bx - 26f - 5 * 24f - 76f, ry + 22f, 60f, "−", "set_vol_dn");
            float dy = y + h - 120f;
            Fill(modalRoot, x + 52f, dy, w - 104f, 76f, Color.white, 38f);
            Txt(modalRoot, x + 52f, dy, w - 104f, 76f, "완료", 28f, Ink, true, TextAnchor.MiddleCenter);
            modalButtons.Add(new KeyValuePair<Rect, string>(new Rect(x + 52f, dy, w - 104f, 76f), "set_done"));
        }

        void SettingRow(ref float ry, float x, float w, string label, string sub, string[] opts, string[] ids, int sel)
        {
            if (string.IsNullOrEmpty(sub)) Txt(modalRoot, x + 52f, ry, 340f, 104f, label, 27f, Color.white, false, TextAnchor.MiddleLeft);
            else
            {
                Txt(modalRoot, x + 52f, ry + 14f, 340f, 44f, label, 27f, Color.white, false, TextAnchor.MiddleLeft);
                Txt(modalRoot, x + 52f, ry + 56f, 380f, 32f, sub, 18f, Faint, false, TextAnchor.MiddleLeft);
            }
            float ow = 104f, pad = 6f, tw = opts.Length * ow + pad * 2f, tx = x + w - 52f - tw, ty = ry + 20f;
            Fill(modalRoot, tx, ty, tw, 64f, new Color(0f, 0f, 0f, 0.38f), 32f);
            for (int i = 0; i < opts.Length; i++)
            {
                float ox = tx + pad + i * ow;
                if (i == sel) Fill(modalRoot, ox, ty + 6f, ow, 52f, Color.white, 26f);
                Txt(modalRoot, ox, ty + 6f, ow, 52f, opts[i], 23f, i == sel ? Ink : Faint, i == sel, TextAnchor.MiddleCenter);
                modalButtons.Add(new KeyValuePair<Rect, string>(new Rect(ox, ty, ow, 64f), ids[i]));
            }
            Fill(modalRoot, x + 52f, ry + 104f, w - 104f, 2f, new Color(1f, 1f, 1f, 0.08f), 0);
            ry += 108f;
        }

        void ModalCircle(float x, float y, float d, string label, string id)
        {
            Fill(modalRoot, x, y, d, d, new Color(1f, 1f, 1f, 0.14f), d * 0.5f);
            Txt(modalRoot, x, y, d, d, label, 30f, Color.white, true, TextAnchor.MiddleCenter);
            modalButtons.Add(new KeyValuePair<Rect, string>(new Rect(x, y, d, d), id));
        }

        // ---- 미니맵 (06): 도면 · 가벽 · 작품 번호 · 이동 경로 · 로봇 위치 (유리 카드 안 어두운 칸)
        void BuildMiniMap(Rect r, TouchPage p)
        {
            Fill(pageRoot, r.x, r.y, r.width, r.height, glassDeep, 24f);
            Stroke(pageRoot, r.x, r.y, r.width, r.height, new Color(1f, 1f, 1f, 0.14f), 24f, 2);
            float W = ExhibitionLayout.Width, D = ExhibitionLayout.Depth;
            float s = Mathf.Min((r.width - 36f) / W, (r.height - 28f) / D);
            mapScale = s;
            float mw = W * s, mh = D * s;
            mapOrigin = new Vector2(r.x + (r.width - mw) * 0.5f, r.y + (r.height - mh) * 0.5f);
            Color wall = new Color(1f, 1f, 1f, 0.3f);
            Stroke(pageRoot, mapOrigin.x - 2f, mapOrigin.y - 2f, mw + 4f, mh + 4f, wall, 4f, 2);
            Line(new Vector3(ExhibitionLayout.Split, 0, ExhibitionLayout.StationSouth), new Vector3(ExhibitionLayout.Split, 0, D), 2f, wall);   // 라운지 옆(z 0~13.1)은 개방
            Line(new Vector3(0, 0, ExhibitionLayout.StationSouth), new Vector3(ExhibitionLayout.Split, 0, ExhibitionLayout.StationSouth), 2f, wall);
            Line(new Vector3(0, 0, ExhibitionLayout.StationNorth), new Vector3(ExhibitionLayout.Split, 0, ExhibitionLayout.StationNorth), 2f, wall);
            foreach (var seg in PartitionSegments()) Line(seg.Key, seg.Value, 3f, new Color(1f, 1f, 1f, 0.45f));
            if (p.route != null) for (int i = 1; i < p.route.Count; i++) Line(p.route[i - 1], p.route[i], 4f, new Color(1f, 1f, 1f, 0.9f));
            if (p.tour != null)
                foreach (var ex in p.tour)
                {
                    if (ex == null) continue;
                    bool next = ex == p.exhibit;
                    Vector2 q = MapPoint(ex.FloorCenter);
                    float d = next ? 28f : 18f;
                    Fill(pageRoot, q.x - d * 0.5f, -q.y - d * 0.5f, d, d, next ? Color.white : new Color(1f, 1f, 1f, 0.45f), d * 0.5f);
                    if (next) Txt(pageRoot, q.x - d * 0.5f, -q.y - d * 0.5f, d, d, ex.order.ToString(), 17, Ink, true, TextAnchor.MiddleCenter);
                }
            var dot = Fill(pageRoot, 0, 0, 26, 26, Color.white, 13);
            Fill(dot.rectTransform, 7, 7, 12, 12, Ink, 6);
            robotDot = dot.rectTransform;
            if (Robot != null) robotDot.anchoredPosition = MapPoint(Robot.transform.position) - new Vector2(13f, -13f);
        }

        /// <summary>월드 → 캔버스 anchoredPosition (y 는 음수)</summary>
        Vector2 MapPoint(Vector3 w)
        {
            float x = mapOrigin.x + w.x * mapScale;
            float y = mapOrigin.y + (ExhibitionLayout.Depth - w.z) * mapScale;
            return new Vector2(x, -y);
        }

        void Line(Vector3 a, Vector3 b, float thick, Color col)
        {
            Vector2 pa = MapPoint(a), pb = MapPoint(b);
            Vector2 d = pb - pa;
            float len = d.magnitude;
            if (len < 0.5f) return;
            var img = NewImage(pageRoot, "Line", 0, 0, len, thick, col);
            var rt = img.rectTransform;
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = pa;
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        }

        static List<KeyValuePair<Vector3, Vector3>> partitionCache;
        static List<KeyValuePair<Vector3, Vector3>> PartitionSegments()
        {
            if (partitionCache != null) return partitionCache;
            partitionCache = new List<KeyValuePair<Vector3, Vector3>>();
            foreach (var f in SceneQuery.FindAll<DisplayFixture>())
            {
                if (f == null || f.type != DisplayFixture.FixtureType.Partition) continue;
                Vector3 c = NavMath.Flat(f.transform.position), r = NavMath.Flat(f.transform.right).normalized * (DisplayFixture.PartitionSize.x * 0.5f);
                partitionCache.Add(new KeyValuePair<Vector3, Vector3>(c - r, c + r));
            }
            return partitionCache;
        }

        // ============================================================ 작품 이미지 (썸네일)
        static readonly Dictionary<Exhibit, Texture> thumbs = new Dictionary<Exhibit, Texture>();
        readonly List<KeyValuePair<Camera, int>> captures = new List<KeyValuePair<Camera, int>>();

        /// <summary>작품 텍스처 (그림·영상 작품·부조는 재질의 이미지, 조각상은 한 번 촬영)</summary>
        public Texture ThumbOf(Exhibit ex)
        {
            if (ex == null) return null;
            Texture t;
            if (thumbs.TryGetValue(ex, out t) && t != null) return t;
            foreach (var r in ex.GetComponentsInChildren<Renderer>(true))
            {
                string n = r.gameObject.name;
                if (n != "Canvas" && n != "MediaArtScreen" && !n.StartsWith("TactileRelief")) continue;
                var m = r.sharedMaterial;
                if (m == null) continue;
                t = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
                if (t == null) t = m.mainTexture;
                if (t != null) break;
            }
            if (t == null) t = Capture(ex);
            thumbs[ex] = t;
            return t;
        }

        Texture Capture(Exhibit ex)
        {
            var rt = new RenderTexture(512, 640, 24) { name = "ARI_Thumb_" + ex.order };
            var go = new GameObject("ThumbCamera_" + ex.order);
            var c = go.AddComponent<Camera>();
            Vector3 at = ex.ArtCenter;
            go.transform.position = at + ex.FrontNormal * 1.7f + Vector3.up * 0.12f;
            go.transform.LookAt(at);
            c.fieldOfView = 32f; c.nearClipPlane = 0.05f; c.farClipPlane = 30f;
            c.clearFlags = CameraClearFlags.SolidColor; c.backgroundColor = new Color(0.93f, 0.93f, 0.92f);
            int mask = ~0;
            foreach (var ln in new[] { "Visitor", "UI", "KeepOut" }) { int l = LayerMask.NameToLayer(ln); if (l >= 0) mask &= ~(1 << l); }
            c.cullingMask = mask;
            c.targetTexture = rt;
            c.depth = -40f;
            captures.Add(new KeyValuePair<Camera, int>(c, Time.frameCount));
            return rt;
        }

        void UpdateCaptures()
        {
            for (int i = captures.Count - 1; i >= 0; i--)
            {
                var c = captures[i];
                if (c.Key == null) { captures.RemoveAt(i); continue; }
                if (Time.frameCount > c.Value + 2) { c.Key.enabled = false; Destroy(c.Key.gameObject); captures.RemoveAt(i); }
            }
        }

        // ============================================================ 그리기 도구
        RectTransform NewRect(string name, Transform parent, float x, float y, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = uiLayer;
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        Image NewImage(Transform parent, string name, float x, float y, float w, float h, Color col)
        {
            var rt = NewRect(name, parent, x, y, w, h);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = col;
            img.raycastTarget = false;
            return img;
        }

        Image Fill(Transform parent, float x, float y, float w, float h, Color col, float radius)
        {
            var img = NewImage(parent, "Fill", x, y, w, h, col);
            if (radius > 0.5f) { img.sprite = UISprites.Rounded(Mathf.RoundToInt(radius), 0); img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 1f; }
            return img;
        }

        Image Stroke(Transform parent, float x, float y, float w, float h, Color col, float radius, int thick)
        {
            var img = NewImage(parent, "Stroke", x, y, w, h, col);
            img.sprite = UISprites.Rounded(Mathf.Max(1, Mathf.RoundToInt(radius)), thick);
            img.type = Image.Type.Sliced; img.fillCenter = false; img.pixelsPerUnitMultiplier = 1f;
            return img;
        }

        Image Dashed(Transform parent, float x, float y, float w, float h, Color fill)
        {
            var img = NewImage(parent, "Dashed", x, y, w, h, Color.white);
            img.sprite = UISprites.Dashed(fill);
            img.type = Image.Type.Tiled; img.pixelsPerUnitMultiplier = 1f;
            return img;
        }

        Text Txt(Transform parent, float x, float y, float w, float h, string s, float size, Color col, bool bold, TextAnchor anchor)
        {
            var rt = NewRect("Text", parent, x, y, w, h);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font;
            t.text = s ?? "";
            t.fontSize = Mathf.Max(8, Mathf.RoundToInt(size));
            t.color = col;
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            t.alignment = anchor;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.supportRichText = true;
            t.raycastTarget = false;
            t.resizeTextMinSize = Mathf.Max(10, Mathf.RoundToInt(size * 0.5f));
            t.resizeTextMaxSize = Mathf.RoundToInt(size);
            return t;
        }

        RawImage Raw(Transform parent, float x, float y, float w, float h, Texture tex, Color col)
        {
            var rt = NewRect("Image", parent, x, y, w, h);
            var ri = rt.gameObject.AddComponent<RawImage>();
            ri.texture = tex; ri.color = col; ri.raycastTarget = false;
            return ri;
        }

        /// <summary>칸을 가득 채우도록 가운데를 잘라 보여줌</summary>
        static void Cover(RawImage ri, float tw, float th, float w, float h)
        {
            if (ri == null || tw <= 0f || th <= 0f) return;
            float a = tw / th, c = w / h;
            ri.uvRect = a > c ? new Rect((1f - c / a) * 0.5f, 0f, c / a, 1f) : new Rect(0f, (1f - a / c) * 0.5f, 1f, a / c);
        }

        RawImage Icon(Transform parent, string name, float x, float y, float size, Color col)
        {
            var tex = Resources.Load<Texture2D>("ARI/UI/" + name);
            if (tex == null) return null;
            return Raw(parent, x, y, size, size, tex, col);
        }

        // ---- 새 디자인 도구 (2026-11-19)
        /// <summary>그림자 + 유리 카드 + 가장자리 밝은 선</summary>
        Image Card(Transform parent, float x, float y, float w, float h, Color col, float r, float shadow)
        {
            if (shadow > 0f) ShadowAt(parent, x, y, w, h, r, shadow);
            var img = Fill(parent, x, y, w, h, col, r);
            Stroke(parent, x, y, w, h, new Color(1f, 1f, 1f, 0.1f), r, 2);
            return img;
        }

        /// <summary>부드러운 그림자 (아래로 조금 내려감). strength 1 = 기본</summary>
        void ShadowAt(Transform parent, float x, float y, float w, float h, float r, float strength)
        {
            const int blur = 36;
            var img = NewImage(parent, "Shadow", x - blur, y - blur + 14f, w + blur * 2, h + blur * 2, new Color(0f, 0f, 0f, Mathf.Clamp01(0.2f * strength)));
            img.sprite = UISprites.Shadow(Mathf.RoundToInt(Mathf.Min(r, Mathf.Min(w, h) * 0.5f)), blur);
            img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 1f;
        }

        /// <summary>둥근 사각형 칸 — 안에 넣은 것(이미지·글자)은 둥근 모양 밖으로 나가지 않음 (Mask)</summary>
        RectTransform Clip(Transform parent, float x, float y, float w, float h, float r, Color col)
        {
            var rt = NewRect("Clip", parent, x, y, w, h);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = col; img.raycastTarget = false;
            img.sprite = UISprites.Rounded(Mathf.RoundToInt(Mathf.Min(r, Mathf.Min(w, h) * 0.5f)), 0); img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 1f;
            var m = rt.gameObject.AddComponent<Mask>();
            m.showMaskGraphic = true;
            return rt;
        }

        /// <summary>모서리가 둥근 작품 이미지 (없으면 어두운 칸)</summary>
        RectTransform Pic(Transform parent, float x, float y, float w, float h, Texture tex, float r)
        {
            var cl = Clip(parent, x, y, w, h, r, glassDeep);
            if (tex != null) { var ri = Raw(cl, 0, 0, w, h, tex, Color.white); Cover(ri, tex.width, tex.height, w, h); }
            return cl;
        }

        /// <summary>회색 바탕 위 흰 글자 (옅은 그림자로 읽기 쉽게)</summary>
        Text TxtS(Transform parent, float x, float y, float w, float h, string s, float size, Color col, bool bold, TextAnchor anchor)
        {
            var t = Txt(parent, x, y, w, h, s, size, col, bold, anchor);
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.22f); sh.effectDistance = new Vector2(0f, -2f);
            return t;
        }

        /// <summary>동그란 아이콘 버튼 (on = 흰 바탕 + 어두운 아이콘). cx, cy = 가운데</summary>
        void IconBtn(Transform parent, float cx, float cy, float d, string icon, bool on, string id, bool small = false)
        {
            Fill(parent, cx - d * 0.5f, cy - d * 0.5f, d, d, on ? Color.white : Soft, d * 0.5f);
            float s = d * (small ? 0.46f : 0.52f);
            Icon(parent, icon, cx - s * 0.5f, cy - s * 0.5f, s, on ? Ink : Color.white);
            if (!string.IsNullOrEmpty(id)) AddButton(parent, new Rect(cx - d * 0.5f, cy - d * 0.5f, d, d), id);
        }

        /// <summary>parent 안 좌표의 누를 수 있는 칸을 화면 좌표로 등록</summary>
        void AddButton(Transform parent, Rect local, string id)
        {
            bool modal;
            Vector2 o = Origin(parent, out modal);
            var r = new Rect(local.x + o.x, local.y + o.y, local.width, local.height);
            (modal ? modalButtons : buttons).Add(new KeyValuePair<Rect, string>(r, id));
        }

        Vector2 Origin(Transform t, out bool modal)
        {
            Vector2 o = Vector2.zero;
            modal = false;
            while (t != null && t != root)
            {
                if (t == modalRoot) { modal = true; break; }
                if (t == pageRoot) break;
                var rt = t as RectTransform;
                if (rt != null) o += new Vector2(rt.anchoredPosition.x, -rt.anchoredPosition.y);
                t = t.parent;
            }
            return o;
        }

        /// <summary>글자 폭 대략값 (한글 ≈ 글자 크기, 영문·숫자 ≈ 0.58배)</summary>
        static float TextW(string s, float size)
        {
            if (string.IsNullOrEmpty(s)) return 0f;
            float w = 0f;
            foreach (char ch in s)
            {
                if (ch >= 0x1100) w += ch == '·' || ch == '‹' || ch == '→' ? 0.6f : 1.0f;
                else if (ch == ' ') w += 0.3f;
                else if (ch == '·') w += 0.45f;
                else if (char.IsUpper(ch) || char.IsDigit(ch)) w += 0.64f;
                else w += 0.55f;
            }
            return w * size;
        }

        float BtnW(string label, float size, bool icon) { return TextW(label, S(size)) + (icon ? 60f : 0f) + 76f; }

        /// <summary>알약 버튼: primary = 흰 바탕 어두운 글자, 아니면 밝은 반투명 (light = 조금 더 밝게)</summary>
        void Btn(Transform parent, float x, float y, float w, float h, string label, bool primary, string id, string icon, bool disabled = false, bool light = false)
        {
            if (string.IsNullOrEmpty(label)) return;
            Color fillC = disabled ? new Color(1f, 1f, 1f, 0.28f) : primary ? Color.white : new Color(1f, 1f, 1f, light ? 0.32f : 0.16f);
            if (primary && !disabled) ShadowAt(parent, x, y, w, h, h * 0.5f, 0.5f);
            Fill(parent, x, y, w, h, fillC, h * 0.5f);
            Color tc = disabled ? new Color(1f, 1f, 1f, 0.6f) : primary ? Ink : Color.white;
            float fs = S(Mathf.Min(28f, h * 0.38f));
            if (!string.IsNullOrEmpty(icon))
            {
                Icon(parent, icon, x + 28f, y + h * 0.5f - 18f, 36f, tc);
                Txt(parent, x + 70f, y, w - 90f, h, label, fs, tc, true, TextAnchor.MiddleLeft).resizeTextForBestFit = true;
            }
            else Txt(parent, x + 10f, y, w - 20f, h, label, fs, tc, true, TextAnchor.MiddleCenter).resizeTextForBestFit = true;
            if (!disabled) AddButton(parent, new Rect(x, y, w, h), id);
        }

        void Chips(Transform parent, float x, float y, string[] chips, float h)
        {
            if (chips == null) return;
            foreach (var s in chips)
            {
                float w = TextW(s, S(20f)) + 40f;
                Fill(parent, x, y, w, h, Soft, h * 0.5f);
                Txt(parent, x, y, w, h, s, S(20f), new Color(1f, 1f, 1f, 0.85f), false, TextAnchor.MiddleCenter);
                x += w + 12f;
            }
        }

        /// <summary>작품 썸네일 한 줄 (가운데 정렬). numbered = 왼쪽 아래 번호, skipped = 흐리게</summary>
        void ThumbRow(Transform parent, List<Exhibit> list, float mid, float y, float tw, float th, float maxW, bool numbered, HashSet<Exhibit> skipped)
        {
            if (list == null || list.Count == 0) return;
            int n = list.Count;
            float gap = 18f;
            float w = Mathf.Min(tw, (maxW - gap * (n - 1)) / n), h = th * (w / tw);
            float x = mid - (n * w + (n - 1) * gap) * 0.5f;
            for (int i = 0; i < n; i++)
            {
                var ex = list[i];
                float px = x + i * (w + gap);
                ShadowAt(parent, px, y, w, h, 22f, 0.45f);
                bool skip = skipped != null && ex != null && skipped.Contains(ex);
                var cl = Pic(parent, px, y, w, h, skip ? null : ThumbOf(ex), 22f);
                if (skip) Fill(cl, 0, 0, w, h, new Color(1f, 1f, 1f, 0.45f), 0);
                if (numbered && ex != null)
                {
                    Fill(cl, 8f, h - 42f, 34f, 34f, new Color(0.1f, 0.1f, 0.1f, 0.72f), 17f);
                    Txt(cl, 8f, h - 42f, 34f, 34f, ex.order.ToString(), 18f, Color.white, true, TextAnchor.MiddleCenter);
                }
            }
        }

        static readonly List<Exhibit> allExhibits = new List<Exhibit>();
        /// <summary>씬의 작품 전체 (방문 순서대로)</summary>
        static List<Exhibit> AllExhibits()
        {
            bool stale = allExhibits.Count == 0;
            foreach (var e in allExhibits) if (e == null) { stale = true; break; }
            if (stale)
            {
                allExhibits.Clear();
                allExhibits.AddRange(SceneQuery.FindAll<Exhibit>());
                allExhibits.Sort((a, b) => a.order.CompareTo(b.order));
            }
            return allExhibits;
        }
    }

    /// <summary>둥근 모서리 · 점선 테두리 스프라이트 (실행 중 만들어 캐시)</summary>
    public static class UISprites
    {
        static readonly Dictionary<long, Sprite> cache = new Dictionary<long, Sprite>();

        /// <summary>radius px 둥근 사각형. thick = 0 이면 채움, 아니면 테두리 두께</summary>
        public static Sprite Rounded(int radius, int thick)
        {
            radius = Mathf.Clamp(radius, 1, 128);
            long key = radius * 1000L + thick;
            Sprite s;
            if (cache.TryGetValue(key, out s) && s != null) return s;
            int size = radius * 2 + 4;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = RoundedSdf(x + 0.5f - half, y + 0.5f - half, half - 0.5f, half - 0.5f, radius);
                    float a = thick <= 0 ? Mathf.Clamp01(0.5f - d) : Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(d + thick + 0.5f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            tex.SetPixels32(px); tex.Apply();
            int b = radius + 1;
            s = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
            cache[key] = s;
            return s;
        }

        /// <summary>부드러운 그림자: radius 둥근 사각형을 blur px 만큼 흐리게 (스프라이트 가장자리에서 blur 안쪽이 원래 모양)</summary>
        public static Sprite Shadow(int radius, int blur)
        {
            radius = Mathf.Clamp(radius, 1, 128);
            long key = 900000000L + radius * 1000L + blur;
            Sprite s;
            if (cache.TryGetValue(key, out s) && s != null) return s;
            int size = (radius + blur) * 2 + 4;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = RoundedSdf(x + 0.5f - half, y + 0.5f - half, half - blur, half - blur, radius);
                    float a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-blur * 0.5f, blur * 0.9f, d));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            tex.SetPixels32(px); tex.Apply();
            int b = radius + blur + 1;
            s = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(b, b, b, b));
            cache[key] = s;
            return s;
        }
        /// <summary>점선 테두리 + 안쪽 채움 (Tiled 로 쓰면 가장자리 점선이 반복됨)</summary>
        public static Sprite Dashed(Color fill)
        {
            long key = -1 - (long)(Mathf.RoundToInt(fill.r * 255) * 65536 + Mathf.RoundToInt(fill.g * 255) * 256 + Mathf.RoundToInt(fill.b * 255));
            Sprite s;
            if (cache.TryGetValue(key, out s) && s != null) return s;
            const int r = 24, seg = 24, size = r * 2 + seg;
            const float thick = 3f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var px = new Color32[size * size];
            Color32 line = new Color32(128, 128, 128, 255), f = fill;
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = RoundedSdf(x + 0.5f - half, y + 0.5f - half, half - 0.5f, half - 0.5f, r);
                    float inside = Mathf.Clamp01(0.5f - d);
                    float onLine = Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(d + thick + 0.5f);
                    // 가운데 구간(모서리 사이)은 12 px 선 / 12 px 빈칸
                    bool midX = x >= r && x < r + seg, midY = y >= r && y < r + seg;
                    if ((midX && !midY && (x - r) >= 12) || (midY && !midX && (y - r) >= 12)) onLine = 0f;
                    Color c = Color.Lerp(new Color(f.r / 255f, f.g / 255f, f.b / 255f, inside), new Color(line.r / 255f, line.g / 255f, line.b / 255f, 1f), onLine);
                    c.a = Mathf.Max(inside, onLine);
                    px[y * size + x] = c;
                }
            tex.SetPixels32(px); tex.Apply();
            s = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(r, r, r, r));
            cache[key] = s;
            return s;
        }

        static float RoundedSdf(float px, float py, float hx, float hy, float r)
        {
            float qx = Mathf.Abs(px) - (hx - r), qy = Mathf.Abs(py) - (hy - r);
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }
    }

    /// <summary>StreamingAssets/ARI_Videos 에서 영상 파일 찾기</summary>
    public static class VideoLibrary
    {
        public static readonly string[] Extensions = { ".webm", ".mp4", ".mov", ".m4v", ".ogv" };
        public static string Folder { get { return Path.Combine(Application.streamingAssetsPath, "ARI_Videos"); } }
        static readonly Dictionary<string, string> found = new Dictionary<string, string>();
        static float lastScan = -100f;

        /// <summary>name = "exhibit_2", "sign/explain_2" … 없으면 null. (Play 중에 파일을 넣어도 5 초 안에 다시 찾음)</summary>
        public static string Find(string name)
        {
            if (string.IsNullOrEmpty(name) || name.EndsWith("/")) return null;
            if (Time.unscaledTime - lastScan > 5f) { found.Clear(); lastScan = Time.unscaledTime; }
            string p;
            if (found.TryGetValue(name, out p)) return p;
            p = null;
            foreach (var e in Extensions)
            {
                string f = Path.Combine(Folder, name.Replace('/', Path.DirectorySeparatorChar) + e);
                if (File.Exists(f)) { p = f; break; }
            }
            found[name] = p;
            return p;
        }
    }
}

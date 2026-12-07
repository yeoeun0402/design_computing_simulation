// ARI Unity Lab - 공용 도우미 (2026-11 개편)
//   SimLayers   : 레이어 이름/마스크 (Obstacle = 실제 물체, Visitor = 사람, KeepOut = 보이지 않는 접근 금지 영역)
//   SceneQuery  : 씬 안의 컴포넌트 찾기 (Unity 6.5+ 에서 FindObjectsByType 계열이 obsolete 라 직접 구현)
//   ARIMaterials: URP Lit / Unlit 머티리얼 생성 (URP 가 없으면 Standard / Unlit/Color 로 대체)
//   ARIFonts    : 한글이 보이는 OS 폰트 (TextMesh·IMGUI 용)
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ARILab
{
    public static class SimLayers
    {
        public const string Obstacle = "Obstacle";
        public const string Visitor = "Visitor";
        public const string KeepOut = "KeepOut";

        public static int ObstacleLayer { get { return LayerMask.NameToLayer(Obstacle); } }
        public static int VisitorLayer { get { return LayerMask.NameToLayer(Visitor); } }
        public static int KeepOutLayer { get { return LayerMask.NameToLayer(KeepOut); } }

        static int Bit(int layer) { return layer >= 0 ? 1 << layer : 0; }
        /// <summary>센서(LiDAR·카메라)가 볼 수 있는 것: 벽·가벽·다이·작품 + 사람</summary>
        public static int SensorMask { get { return Bit(ObstacleLayer) | Bit(VisitorLayer); } }
        /// <summary>전역 경로 계획용 정적 지도: 실제 물체 + 접근 금지 영역 (사람 제외)</summary>
        public static int StaticMapMask { get { return Bit(ObstacleLayer) | Bit(KeepOutLayer); } }
        public static int VisitorMask { get { return Bit(VisitorLayer); } }
        public static int ObstacleMask { get { return Bit(ObstacleLayer); } }
        public static int KeepOutMask { get { return Bit(KeepOutLayer); } }
    }

    public static class SceneQuery
    {
        /// <summary>현재 로드된 씬 안의 T 전부 (비활성 포함, 프리팹·에셋 제외)</summary>
        public static List<T> FindAll<T>() where T : Component
        {
            var list = new List<T>();
            foreach (var o in Resources.FindObjectsOfTypeAll<T>())
            {
                if (o == null) continue;
                var go = o.gameObject;
                if (!go.scene.IsValid() || !go.scene.isLoaded) continue;
                if ((go.hideFlags & (HideFlags.HideAndDontSave | HideFlags.NotEditable)) != 0) continue;
                list.Add(o);
            }
            return list;
        }

        public static T FindFirst<T>() where T : Component
        {
            var l = FindAll<T>();
            return l.Count > 0 ? l[0] : null;
        }
    }

    public static class ARIMaterials
    {
        static Shader Find(params string[] names)
        {
            foreach (var n in names)
            {
                var s = Shader.Find(n);
                if (s != null) return s;
            }
            return null;
        }

        static bool URP { get { return GraphicsSettings.currentRenderPipeline != null; } }

        public static Material Lit(Color c, float smoothness = 0.25f, float metallic = 0f)
        {
            var sh = URP ? Find("Universal Render Pipeline/Lit", "Standard") : Find("Standard", "Universal Render Pipeline/Lit");
            var m = new Material(sh);
            SetColor(m, c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            return m;
        }

        public static Material Textured(Texture tex, Color tint, float smoothness = 0.15f, Texture normal = null)
        {
            var m = Lit(tint, smoothness);
            if (tex != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            }
            if (normal != null && m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", normal);
                m.EnableKeyword("_NORMALMAP");
            }
            return m;
        }

        /// <summary>조명 영향을 받지 않는 단색/텍스처 (LED, 화면)</summary>
        public static Material Unlit(Color c, Texture tex = null)
        {
            var sh = URP ? Find("Universal Render Pipeline/Unlit", "Unlit/Texture", "Unlit/Color") : Find("Unlit/Texture", "Unlit/Color");
            var m = new Material(sh);
            SetColor(m, c);
            if (tex != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            }
            return m;
        }

        /// <summary>반투명 유리 (URP Lit Transparent)</summary>
        public static Material Glass(Color c)
        {
            var m = Lit(c, 0.9f, 0f);
            if (m.HasProperty("_Surface"))
            {
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f);
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            return m;
        }

        public static void SetColor(Material m, Color c)
        {
            if (m == null) return;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }
    }

    public static class ARIFonts
    {
        static Font cached;
        static readonly string[] Candidates = { "Noto Sans CJK KR", "Noto Sans KR", "NanumGothic", "Nanum Gothic", "UnDotum", "Malgun Gothic", "AppleSDGothicNeo-Regular", "Noto Sans CJK JP", "DejaVu Sans" };

        /// <summary>프로젝트에 포함된 한글 글꼴. 없으면 OS 글꼴을 사용</summary>
        public static Font Korean
        {
            get
            {
                if (cached != null) return cached;
                cached = Resources.Load<Font>("Fonts/NotoSansCJKkr-Regular");
                if (cached != null) return cached;
                try { cached = Font.CreateDynamicFontFromOSFont(Candidates, 32); }
                catch { cached = null; }
                return cached;
            }
        }

        /// <summary>TextMesh 에 한글 폰트 적용 (Play 중 Awake 에서 호출)</summary>
        public static void Apply(TextMesh tm)
        {
            var f = Korean;
            if (tm == null || f == null) return;
            tm.font = f;
            var r = tm.GetComponent<MeshRenderer>();
            if (r != null) r.sharedMaterial = f.material;
        }

        static Material depthTested;
        /// <summary>
        /// DCS 2026-12-01: 물체에 붙은 글씨용 (배지 등). 기본 글꼴 재질(GUI/Text Shader)은 URP 에서 깊이 검사를 안 해서
        /// 벽 · 몸 뒤에 있어도 글씨가 보임 → 깊이 검사(LessEqual)를 하는 글씨 셰이더로 그림.
        /// </summary>
        public static void ApplyDepthTested(TextMesh tm)
        {
            Apply(tm);
            var f = Korean;
            var r = tm != null ? tm.GetComponent<MeshRenderer>() : null;
            if (f == null || r == null) return;
            if (depthTested == null)
            {
                // 재질 속성(unity_GUIZTestMode)으로는 URP 에서 깊이 검사가 켜지지 않아 전용 셰이더 사용 (Resources/Shaders/DCS_TextDepthTested.shader)
                var sh = Shader.Find("DCS/Text Depth Tested");
                if (sh == null) return;   // 셰이더가 없으면 예전 글꼴 재질 그대로
                depthTested = new Material(sh) { name = "Font (depth tested)" };
                // 동적 글꼴은 새 글자가 들어오면 글꼴 텍스처를 다시 만듦 → 복사한 재질도 새 텍스처로
                Font.textureRebuilt += fr => { if (depthTested != null && fr == cached) depthTested.mainTexture = fr.material.mainTexture; };
            }
            depthTested.mainTexture = f.material.mainTexture;
            r.sharedMaterial = depthTested;
        }
    }
}

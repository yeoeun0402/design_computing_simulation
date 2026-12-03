// DCS: 센서 표시 공용 도구 (2026-11-30) — SensorShowcase(키 4) · SensorActivityPanel(키 J) 가 같이 씀
//   3D : 수평 부채꼴(카메라 시야 · LiDAR 범위), 시야 사각뿔, 원(안전 거리 링), 선(스캔 점) — 매 프레임 Begin() → 그리기 → End()
//        선·부채꼴은 풀에서 재사용하고, 쓰지 않은 것은 End() 에서 숨김. 재질은 색마다 한 번만 만듦.
//   GUI: 색 사각형, 선, 테두리, 둥근 점 텍스처, 사람 화면 상자
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ARILab
{
    public sealed class SensorVizKit
    {
        readonly GameObject root;
        readonly List<LineRenderer> lines = new List<LineRenderer>();
        readonly List<Mesh> fanMeshes = new List<Mesh>();
        readonly List<MeshRenderer> fanRenderers = new List<MeshRenderer>();
        int linesUsed, fansUsed;
        static readonly Dictionary<int, Material> opaque = new Dictionary<int, Material>();
        static readonly Dictionary<int, Material> transparent = new Dictionary<int, Material>();
        readonly List<Vector3> buf = new List<Vector3>(256);

        public SensorVizKit(string name) { root = new GameObject(name); }
        public bool Alive { get { return root != null; } }
        public void Destroy()
        {
            foreach (var m in fanMeshes) if (m != null) Object.Destroy(m);
            if (root != null) Object.Destroy(root);
        }

        public void Begin() { linesUsed = 0; fansUsed = 0; }
        public void End()
        {
            for (int i = linesUsed; i < lines.Count; i++) if (lines[i].enabled) lines[i].enabled = false;
            for (int i = fansUsed; i < fanRenderers.Count; i++) if (fanRenderers[i].enabled) fanRenderers[i].enabled = false;
        }

        static int Key(Color c) { Color32 k = c; return (k.r << 24) | (k.g << 16) | (k.b << 8) | k.a; }

        public static Material Opaque(Color c)
        {
            c.a = 1f;
            int k = Key(c);
            Material m;
            if (!opaque.TryGetValue(k, out m) || m == null) { m = ARIMaterials.Unlit(c); opaque[k] = m; }
            return m;
        }

        public static Material Transparent(Color c)
        {
            int k = Key(c);
            Material m;
            if (transparent.TryGetValue(k, out m) && m != null) return m;
            m = ARIMaterials.Unlit(c);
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
            transparent[k] = m;
            return m;
        }

        LineRenderer NextLine(Color c, float width, bool loop)
        {
            LineRenderer l;
            if (linesUsed < lines.Count) l = lines[linesUsed];
            else
            {
                var go = new GameObject("Line");
                go.transform.SetParent(root.transform, false);
                l = go.AddComponent<LineRenderer>();
                l.useWorldSpace = true;
                l.shadowCastingMode = ShadowCastingMode.Off; l.receiveShadows = false;
                l.numCapVertices = 2;
                lines.Add(l);
            }
            linesUsed++;
            l.enabled = true;
            l.loop = loop;
            l.widthMultiplier = width;
            var mat = c.a < 0.99f ? Transparent(c) : Opaque(c);
            if (l.sharedMaterial != mat) l.sharedMaterial = mat;
            l.startColor = l.endColor = c;
            return l;
        }

        public void Polyline(IList<Vector3> pts, int count, Color c, float width, bool loop)
        {
            if (count < 2) return;
            var l = NextLine(c, width, loop);
            if (l.positionCount != count) l.positionCount = count;
            for (int i = 0; i < count; i++) l.SetPosition(i, pts[i]);
        }

        public void Segment(Vector3 a, Vector3 b, Color c, float width)
        {
            buf.Clear(); buf.Add(a); buf.Add(b);
            Polyline(buf, 2, c, width, false);
        }

        public void Circle(Vector3 center, float r, Color c, float width, int seg = 72)
        {
            buf.Clear();
            for (int i = 0; i < seg; i++) { float a = i * Mathf.PI * 2f / seg; buf.Add(center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r); }
            Polyline(buf, seg, c, width, true);
        }

        /// <summary>수평 부채꼴 (원점 o, 정면 f, 전체 각 deg, 반지름 r): 반투명 면 + 테두리</summary>
        public void Fan(Vector3 o, Vector3 f, float deg, float r, Color fill, Color edge, float edgeWidth)
        {
            f.y = 0f; if (f.sqrMagnitude < 1e-6f) return; f.Normalize();
            int seg = Mathf.Clamp(Mathf.CeilToInt(deg / 4f), 8, 90);
            Mesh mesh; MeshRenderer mr;
            if (fansUsed < fanMeshes.Count) { mesh = fanMeshes[fansUsed]; mr = fanRenderers[fansUsed]; }
            else
            {
                var go = new GameObject("Fan");
                go.transform.SetParent(root.transform, false);
                var mf = go.AddComponent<MeshFilter>();
                mr = go.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                mesh = new Mesh(); mesh.MarkDynamic();
                mf.sharedMesh = mesh;
                fanMeshes.Add(mesh); fanRenderers.Add(mr);
            }
            fansUsed++;
            mr.enabled = true;
            var mat = Transparent(fill);
            if (mr.sharedMaterial != mat) mr.sharedMaterial = mat;
            var v = new Vector3[seg + 2];
            var t = new int[seg * 3];
            v[0] = o;
            for (int i = 0; i <= seg; i++)
            {
                float a = -deg * 0.5f + deg * i / seg;
                v[i + 1] = o + Quaternion.AngleAxis(a, Vector3.up) * f * r;
            }
            for (int i = 0; i < seg; i++) { t[i * 3] = 0; t[i * 3 + 1] = i + 1; t[i * 3 + 2] = i + 2; }
            mesh.Clear();
            mesh.vertices = v; mesh.triangles = t;
            mesh.RecalculateBounds();
            if (edgeWidth <= 0f) return;
            buf.Clear();
            bool full = deg >= 359f;
            if (!full) buf.Add(v[0]);
            for (int i = 1; i <= seg + (full ? 0 : 1); i++) buf.Add(v[i]);
            if (!full) buf.Add(v[0]);
            Polyline(buf, buf.Count, edge, edgeWidth, full);
        }

        /// <summary>카메라 시야 사각뿔 (원점 o, 방향 q, 수평·수직 시야 deg, 길이 L)</summary>
        public void Frustum(Vector3 o, Quaternion q, float hfov, float vfov, float L, Color c, float width)
        {
            float tx = Mathf.Tan(hfov * 0.5f * Mathf.Deg2Rad), ty = Mathf.Tan(vfov * 0.5f * Mathf.Deg2Rad);
            Vector3 c0 = o + q * new Vector3(-tx, -ty, 1f) * L, c1 = o + q * new Vector3(tx, -ty, 1f) * L;
            Vector3 c2 = o + q * new Vector3(tx, ty, 1f) * L, c3 = o + q * new Vector3(-tx, ty, 1f) * L;
            buf.Clear();
            buf.Add(o); buf.Add(c0); buf.Add(c1); buf.Add(o); buf.Add(c1); buf.Add(c2); buf.Add(o); buf.Add(c2); buf.Add(c3); buf.Add(o); buf.Add(c3); buf.Add(c0);
            Polyline(buf, buf.Count, c, width, false);
        }

        // ============================================================ GUI
        static Texture2D dot;
        public static Texture2D Dot
        {
            get
            {
                if (dot != null) return dot;
                dot = new Texture2D(64, 64, TextureFormat.RGBA32, false);
                for (int y = 0; y < 64; y++)
                    for (int x = 0; x < 64; x++)
                    {
                        float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(32f, 32f)) / 32f;
                        dot.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - d) * 6f)));
                    }
                dot.Apply();
                return dot;
            }
        }

        static Texture2D halo;
        /// <summary>가운데가 밝고 바깥으로 흐려지는 원 (LED 빛 번짐)</summary>
        public static Texture2D Halo
        {
            get
            {
                if (halo != null) return halo;
                halo = new Texture2D(64, 64, TextureFormat.RGBA32, false);
                for (int y = 0; y < 64; y++)
                    for (int x = 0; x < 64; x++)
                    {
                        float d = Mathf.Clamp01(Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(32f, 32f)) / 32f);
                        halo.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Pow(1f - d, 2.2f)));
                    }
                halo.Apply();
                return halo;
            }
        }

        public static void Fill(Rect r, Color c) { Color o = GUI.color; GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = o; }

        public static void Frame(Rect r, Color c, float t = 2f)
        {
            Fill(new Rect(r.x, r.y, r.width, t), c); Fill(new Rect(r.x, r.yMax - t, r.width, t), c);
            Fill(new Rect(r.x, r.y, t, r.height), c); Fill(new Rect(r.xMax - t, r.y, t, r.height), c);
        }

        public static void GuiLine(Vector2 a, Vector2 b, Color c, float w)
        {
            Vector2 d = b - a; float len = d.magnitude;
            if (len < 1f) return;
            Matrix4x4 m = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
            Fill(new Rect(a.x, a.y - w * 0.5f, len, w), c);
            GUI.matrix = m;
        }

        public static bool ToGui(Camera cam, Vector3 world, out Vector2 p)
        {
            Vector3 s = cam.WorldToScreenPoint(world);
            p = new Vector2(s.x, Screen.height - s.y);
            return s.z > 0.05f;
        }

        /// <summary>사람(발 위치 · 키 · 반지름)의 화면 상자. 화면 뒤면 false</summary>
        public static bool PersonRect(Camera cam, Transform person, out Rect r)
        {
            r = new Rect();
            var cap = person.GetComponent<CapsuleCollider>();
            float h = cap != null ? cap.height * person.lossyScale.y : 1.7f;
            float rad = cap != null ? cap.radius * Mathf.Max(person.lossyScale.x, person.lossyScale.z) : 0.25f;
            Vector3 b = person.position;
            float xmin = float.MaxValue, ymin = float.MaxValue, xmax = float.MinValue, ymax = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 w = b + new Vector3((i & 1) == 0 ? -rad : rad, (i & 2) == 0 ? 0f : h, (i & 4) == 0 ? -rad : rad);
                Vector3 s = cam.WorldToScreenPoint(w);
                if (s.z < 0.1f) return false;
                xmin = Mathf.Min(xmin, s.x); xmax = Mathf.Max(xmax, s.x);
                ymin = Mathf.Min(ymin, Screen.height - s.y); ymax = Mathf.Max(ymax, Screen.height - s.y);
            }
            r = Rect.MinMaxRect(xmin, ymin, xmax, ymax);
            return r.width > 2f && r.height > 2f && r.xMax > 0f && r.x < Screen.width && r.yMax > 0f && r.y < Screen.height;
        }
    }
}

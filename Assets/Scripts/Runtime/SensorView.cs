// ARI Unity Lab - SensorView: 센서 인식 결과 보기 (O 키)
//   왼쪽 아래 패널 2개 + 3D 화면 표시
//   ① 정면 카메라 · 객체 인식 : 머리 카메라 영상 위에 인식 결과 상자
//        사람 = VisitorDetector 결과 (초록 / 1 m 안 주황 / 0.5 m 안 빨강, 투어 참가자 표시)
//        작품 = 카메라 시야 안 + 가려지지 않은 작품 (하늘색, 작품 이름)
//   ② 2D LiDAR · 거리 : 로봇 중심 위에서 본 스캔 점 (흰색 = 벽·물체, 빨강 = 사람)
//        링: 0.5 m 긴급 정지 · 1.0 m 주의 · 1.5 m APF 회피 시작 · 벽 거리 목표(파랑)
//   ③ 3D 화면 : 로봇 주변 바닥에 LiDAR 스캔 윤곽선, 카메라가 인식한 사람 머리 위에 "사람 2.4 m"
//   실제 로봇의 객체 인식(딥러닝)은 대신 "카메라 시야 + 가림 검사" 로 흉내낸 결과다 (신뢰도 값 없음).
using System.Collections.Generic;
using UnityEngine;

namespace ARILab
{
    public class SensorView : MonoBehaviour
    {
        public static bool Show;

        public RobotController Robot { get; set; }
        LineRenderer scanLine;
        List<Exhibit> exhibits;

        static void Fill(Rect r, Color c) { Color o = GUI.color; GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); GUI.color = o; }

        static void Frame(Rect r, Color c, float t = 2f)
        {
            Fill(new Rect(r.x, r.y, r.width, t), c); Fill(new Rect(r.x, r.yMax - t, r.width, t), c);
            Fill(new Rect(r.x, r.y, t, r.height), c); Fill(new Rect(r.xMax - t, r.y, t, r.height), c);
        }

        static Color DistColor(float d) { return d < 0.5f ? new Color(1f, 0.2f, 0.2f) : d < 1.0f ? new Color(1f, 0.6f, 0.1f) : new Color(0.3f, 1f, 0.4f); }

        // ============================================================ 3D: LiDAR 윤곽선
        void LateUpdate()
        {
            var l = Robot != null ? Robot.lidar : null;
            bool on = Show && l != null && l.Ready;
            if (!on) { if (scanLine != null) scanLine.enabled = false; return; }
            if (scanLine == null)
            {
                var go = new GameObject("SensorView_LiDAR");
                scanLine = go.AddComponent<LineRenderer>();
                scanLine.useWorldSpace = true; scanLine.loop = true; scanLine.widthMultiplier = 0.035f;
                scanLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; scanLine.receiveShadows = false;
                var c = new Color(0.2f, 0.85f, 1f);
                scanLine.sharedMaterial = ARIMaterials.Unlit(c);
                scanLine.startColor = scanLine.endColor = c;
            }
            scanLine.enabled = true;
            int n = l.Points.Length;
            if (scanLine.positionCount != n) scanLine.positionCount = n;
            for (int i = 0; i < n; i++) { Vector3 p = l.Points[i]; p.y = 0.06f; scanLine.SetPosition(i, p); }
        }

        void OnDisable() { if (scanLine != null) scanLine.enabled = false; }

        // ============================================================ 3D: 사람 머리 위 라벨
        public void DrawWorldLabels(GUIStyle style)
        {
            if (!Show || Robot == null || Robot.frontDetector == null) return;
            var cam = Camera.main;
            if (cam == null) return;
            foreach (var s in Robot.frontDetector.Visible)
            {
                if (s.target == null) continue;
                float h = PersonHeight(s.target);
                Vector3 sp = cam.WorldToScreenPoint(s.target.position + Vector3.up * (h + 0.25f));
                if (sp.z <= 0f) continue;
                string txt = "사람 " + s.distance.ToString("F1") + " m";
                Vector2 size = style.CalcSize(new GUIContent(txt));
                var r = new Rect(sp.x - size.x * 0.5f - 3f, Screen.height - sp.y - size.y, size.x + 6f, size.y);
                Fill(r, new Color(0f, 0f, 0f, 0.55f));
                Color o = GUI.color; GUI.color = DistColor(s.distance);
                GUI.Label(new Rect(r.x + 3f, r.y, size.x, size.y), txt, style);
                GUI.color = o;
            }
        }

        static float PersonHeight(Transform t)
        {
            var cap = t.GetComponent<CapsuleCollider>();
            return cap != null ? cap.height : 1.7f;
        }

        // ============================================================ 패널
        /// <summary>area 안에 두 패널을 나란히 그린다. 그린 높이를 돌려줌</summary>
        public float DrawPanels(Rect area, GUIStyle small, TourGroup group)
        {
            if (!Show || Robot == null) return 0f;
            float labelH = 18f, gap = 6f;
            float camW = Mathf.Min(area.width * 0.58f, (area.height - labelH) * 4f / 3f);
            float camH = camW * 0.75f;
            float lidW = Mathf.Min(area.width - camW - gap, camH);
            float h = camH + labelH + 32f;
            float top = area.yMax - h;
            Fill(new Rect(area.x - 4f, top - 4f, camW + gap + lidW + 8f, h + 8f), new Color(0f, 0f, 0f, 0.55f));
            DrawCamera(new Rect(area.x, top + labelH, camW, camH), small, group, top);
            DrawLidar(new Rect(area.x + camW + gap, top + labelH, lidW, lidW), small, top);
            return h + 8f;
        }

        void DrawCamera(Rect r, GUIStyle small, TourGroup group, float top)
        {
            var view = Robot.cameraView; var det = Robot.frontDetector;
            int people = det != null ? det.VisibleCount : 0;
            if (view == null || view.Texture == null || view.Cam == null)
            {
                GUI.Label(new Rect(r.x, top, r.width, 18f), "정면 카메라 없음", small);
                return;
            }
            GUI.DrawTexture(r, view.Texture, ScaleMode.StretchToFill, false);
            Camera rc = view.Cam;
            // 사람
            if (det != null)
                foreach (var s in det.Visible)
                {
                    if (s.target == null) continue;
                    var cap = s.target.GetComponent<CapsuleCollider>();
                    float hgt = cap != null ? cap.height : 1.7f, rad = cap != null ? cap.radius + 0.05f : 0.3f;
                    Vector3 feet = s.target.position, right = rc.transform.right * rad;
                    Rect box;
                    if (!ProjectBox(rc, r, new[] { feet - right, feet + right, feet + Vector3.up * hgt - right, feet + Vector3.up * hgt + right }, out box)) continue;
                    Color c = DistColor(s.distance);
                    Frame(box, c);
                    bool member = group != null && group.IsMember(s.target);
                    Label(new Vector2(box.x, box.y), (member ? "참가자 " : "사람 ") + s.distance.ToString("F1") + " m", c, small, r);
                }
            // 작품
            int arts = 0;
            if (exhibits == null || exhibits.Count == 0 || exhibits[0] == null) exhibits = SceneQuery.FindAll<Exhibit>();
            foreach (var ex in exhibits)
            {
                if (ex == null) continue;
                Vector3 v = ex.ArtCenter - rc.transform.position;
                float d = NavMath.Flat(v).magnitude;
                if (d > 8f) continue;
                Vector3 vp = rc.WorldToViewportPoint(ex.ArtCenter);
                if (vp.z <= 0f || vp.x < 0f || vp.x > 1f || vp.y < 0f || vp.y > 1f) continue;
                RaycastHit hit;
                if (Physics.Raycast(rc.transform.position, v.normalized, out hit, v.magnitude - 0.3f, SimLayers.ObstacleMask, QueryTriggerInteraction.Ignore) && !hit.transform.IsChildOf(ex.transform)) continue;
                Vector3[] corners;
                if (ex.IsFreeStanding)
                {
                    Vector3 rr = ex.VisitorsRightDir * 0.6f, f = ex.FloorCenter, topP = ex.ArtCenter + Vector3.up * ex.artSize.y * 0.5f;
                    corners = new[] { f - rr, f + rr, new Vector3(f.x, topP.y, f.z) - rr, new Vector3(f.x, topP.y, f.z) + rr };
                }
                else
                {
                    Vector3 rr = ex.VisitorsRightDir * ex.artSize.x * 0.5f, up = Vector3.up * ex.artSize.y * 0.5f, c = ex.ArtCenter;
                    corners = new[] { c - rr - up, c + rr - up, c - rr + up, c + rr + up };
                }
                Rect box;
                if (!ProjectBox(rc, r, corners, out box)) continue;
                arts++;
                Color col = new Color(0.3f, 0.85f, 1f);
                Frame(box, col);
                Label(new Vector2(box.x, box.yMax + 2f), "작품 " + ex.order + ". " + ex.titleKo + "  " + d.ToString("F1") + " m", col, small, r, true);
            }
            GUI.Label(new Rect(r.x, top, r.width, 18f), "<b>[O] 정면 카메라 · 객체 인식</b>  사람 " + people + " · 작품 " + arts, small);
            GUI.Label(new Rect(r.x, r.yMax + 2f, r.width, 18f), "<size=10>초록 사람 · 주황 1 m 안 · 빨강 0.5 m 안 · 하늘색 작품</size>", small);
        }

        static bool ProjectBox(Camera cam, Rect panel, Vector3[] world, out Rect box)
        {
            float x0 = 1f, x1 = 0f, y0 = 1f, y1 = 0f; bool any = false;
            foreach (var w in world)
            {
                Vector3 vp = cam.WorldToViewportPoint(w);
                if (vp.z <= 0.05f) continue;
                any = true;
                x0 = Mathf.Min(x0, vp.x); x1 = Mathf.Max(x1, vp.x); y0 = Mathf.Min(y0, vp.y); y1 = Mathf.Max(y1, vp.y);
            }
            box = default(Rect);
            if (!any) return false;
            x0 = Mathf.Clamp01(x0); x1 = Mathf.Clamp01(x1); y0 = Mathf.Clamp01(y0); y1 = Mathf.Clamp01(y1);
            if (x1 - x0 < 0.005f || y1 - y0 < 0.005f) return false;
            box = new Rect(panel.x + x0 * panel.width, panel.y + (1f - y1) * panel.height, (x1 - x0) * panel.width, (y1 - y0) * panel.height);
            return true;
        }

        static void Label(Vector2 at, string text, Color c, GUIStyle style, Rect clip, bool below = false)
        {
            Vector2 size = style.CalcSize(new GUIContent(text));
            float y = below ? at.y : at.y - size.y;
            var r = new Rect(Mathf.Clamp(at.x, clip.x, clip.xMax - size.x), Mathf.Clamp(y, clip.y, clip.yMax - size.y), size.x + 4f, size.y);
            Fill(r, new Color(0f, 0f, 0f, 0.6f));
            Color o = GUI.color; GUI.color = c;
            GUI.Label(new Rect(r.x + 2f, r.y, size.x, size.y), text, style);
            GUI.color = o;
        }

        void DrawLidar(Rect r, GUIStyle small, float top)
        {
            var l = Robot.lidar;
            Fill(r, new Color(0.05f, 0.07f, 0.1f, 0.95f));
            if (l == null || !l.Ready) { GUI.Label(new Rect(r.x, top, r.width, 18f), "LiDAR 없음", small); return; }
            Vector2 c = r.center;
            float range = Mathf.Max(1f, l.maxRange);
            float scale = (r.width * 0.5f - 6f) / range;
            var nav = Robot.GetComponent<ARINavigator>();
            float wallGap = nav != null ? nav.wallClearance : 3f;
            Ring(c, 0.5f * scale, new Color(1f, 0.25f, 0.25f, 0.9f));
            Ring(c, 1.0f * scale, new Color(1f, 0.6f, 0.1f, 0.8f));
            Ring(c, 1.5f * scale, new Color(1f, 0.95f, 0.3f, 0.6f));
            if (wallGap <= range) Ring(c, wallGap * scale, new Color(0.35f, 0.55f, 1f, 0.6f));
            float nearP = float.PositiveInfinity, nearPA = 0f, nearS = float.PositiveInfinity;
            for (int i = 0; i < l.Ranges.Length; i++)
            {
                if (!l.Hit[i]) continue;
                float a = l.Angles[i], d = l.Ranges[i];
                bool dyn = l.Dynamic != null && l.Dynamic[i];
                if (dyn && d < nearP) { nearP = d; nearPA = a; }
                if (!dyn && d < nearS) nearS = d;
                Vector2 p = new Vector2(c.x - Mathf.Sin(a) * d * scale, c.y - Mathf.Cos(a) * d * scale);   // 위 = 로봇 정면, 왼쪽 = 로봇 왼쪽
                Fill(new Rect(p.x - 1.5f, p.y - 1.5f, 3f, 3f), dyn ? new Color(1f, 0.3f, 0.3f) : new Color(0.85f, 0.9f, 0.95f));
            }
            // 로봇 (정면 = 위)
            Fill(new Rect(c.x - 4f, c.y - 4f, 8f, 8f), new Color(0.3f, 0.7f, 1f));
            Fill(new Rect(c.x - 1f, c.y - 14f, 2f, 10f), new Color(0.3f, 0.7f, 1f));
            GUI.Label(new Rect(r.x, top, r.width + 120f, 18f), "<b>2D LiDAR · 거리</b>  360° · " + range.ToString("F0") + " m", small);
            string p1 = float.IsInfinity(nearP) ? "사람 -" : "<color=#FF6666>사람 " + nearP.ToString("F2") + " m</color> (" + (nearPA * Mathf.Rad2Deg >= 0 ? "왼쪽 " : "오른쪽 ") + Mathf.Abs(nearPA * Mathf.Rad2Deg).ToString("F0") + "°)";
            string p2 = float.IsInfinity(nearS) ? "벽·물체 -" : "벽·물체 " + nearS.ToString("F2") + " m";
            GUI.Label(new Rect(r.x, r.yMax + 2f, r.width + 160f, 32f), "<size=10>" + p1 + " · " + p2 + "\n빨강 0.5 긴급 · 주황 1.0 주의 · 노랑 1.5 APF · 파랑 " + wallGap.ToString("F1") + " 벽 거리</size>", small);
        }

        static void Ring(Vector2 c, float radius, Color col)
        {
            int n = Mathf.Clamp(Mathf.RoundToInt(radius * 0.8f), 24, 90);
            for (int k = 0; k < n; k++)
            {
                float t = k * 2f * Mathf.PI / n;
                Fill(new Rect(c.x + Mathf.Cos(t) * radius - 1f, c.y + Mathf.Sin(t) * radius - 1f, 2f, 2f), col);
            }
        }
    }
}

// ARI Unity Lab - VisitorBody: 관람객 몸 꾸미기·동작 (2026-11-11)
//   ① 배지: 도슨트 투어 참가자 왼쪽 가슴(Spine2 본)에 "도슨트 관람중" 배지를 단다 → 그냥 구경하는 다른 관람객과 구분.
//      TourGroup 이 참가자를 정하면 SetBadge(true), 투어가 끝나 놓아주면 SetBadge(false).
//      (2026-11-16) 목줄 달린 사각 명찰 → 핀으로 꽂는 둥근 굿즈 캔뱃지로 바꿈
//      (은색 테두리 + 광택 있는 원형 인쇄면, 흰 링, 가운데 ARI, 아래 흰 리본에 "도슨트 관람중").
//   ② 손 뻗기: 터치스크린(출발 버튼·설문)을 누를 때 오른손을 화면까지 뻗어 톡톡 누른다.
//      Legacy Animation(walk/idle)이 끝난 뒤 LateUpdate 에서 어깨·팔꿈치 2관절 IK 로 덮어쓴다 (weight 로 부드럽게 들고 내림).
//   ③ 조끼 (2026-11-11 추가): 명찰만으로는 멀리서 잘 안 보여서 형광 조끼를 입힌다 (등에 "도슨트 투어" 글씨, 반사띠 2줄).
//      몸 메쉬(SkinnedMeshRenderer)를 지금 자세로 구워(BakeMesh) 척추·골반 본에 붙은 정점만 모아 높이별 단면을 재고,
//      그 단면보다 1.5 cm 바깥에 조끼 메쉬를 만든다 → 성인·어린이 체형에 맞게 입혀짐. 앞은 V 넥으로 열림. Spine1 본에 붙어 함께 움직임.
//      TourGroup 은 SetTourOutfit(true/false) 로 조끼 + 배지를 한꺼번에 입히고 벗긴다. 배지는 조끼 앞면 위에 달린다.
//      (2026-11-12) 조끼는 기본으로 입히지 않음 (wearVest = false). 배지만 단다. 코드는 남겨 두어 wearVest 로 다시 켤 수 있음.
//   본 이름은 Mixamo 규칙 (mixamorig:RightArm / RightForeArm / RightHand / Spine2). 본이 없으면(원기둥 대체 모델) 배지만 몸 앞에 붙는다.
using System.Collections.Generic;
using UnityEngine;

namespace ARILab
{
    public class VisitorBody : MonoBehaviour
    {
        [Header("배지 (둥근 캔뱃지)")]
        public string badgeText = "도슨트 관람중";
        public Color badgeColor = new Color(0.04f, 0.43f, 0.46f);
        [Tooltip("배지 지름 m — 어른 기준, 어린이는 키에 맞춰 줄어듦 (실제 굿즈 75 mm 보다 조금 크게: 화면에서 읽히도록)")]
        public float badgeDiameter = 0.09f;
        [Tooltip("true = 왼쪽 가슴에 꽂음, false = 가슴 가운데")]
        public bool badgeOnLeftChest = true;

        [Header("조끼")]
        [Tooltip("투어 참가자에게 조끼를 입힐지 (2026-11-12 요청으로 끔 — 켜면 다시 입음)")]
        public bool wearVest = false;
        [Tooltip("조끼 색 (형광 연두 = 멀리서도 잘 보임)")]
        public Color vestColor = new Color(0.72f, 0.98f, 0.10f);
        public Color stripeColor = new Color(0.85f, 0.87f, 0.9f);
        [Tooltip("조끼가 잘 보이도록 스스로 빛나는 정도 (0 = 끔)")]
        [Range(0f, 1f)] public float vestGlow = 0.35f;
        public string vestBackTitle = "DOCENT TOUR";
        public string vestBackText = "도슨트 투어";
        [Tooltip("몸에서 조끼까지 띄우는 거리 m")]
        public float vestOffset = 0.015f;

        [Header("손 뻗기 (터치스크린)")]
        [Tooltip("팔을 들고 내리는 시간 s")]
        public float reachBlendTime = 0.45f;
        [Tooltip("누르는 주기 s / 손이 화면에서 떨어지는 거리 m")]
        public float tapPeriod = 1.6f, tapLift = 0.06f;
        [Tooltip("손목 본에서 손가락 끝까지 대략 거리 m (손목을 화면 앞 이만큼에 둠)")]
        public float fingerLength = 0.09f;

        [Tooltip("손이 화면에 안 닿으면 상체를 앞으로 숙이는 최대 각도 deg (DCS 2026-11-30)")]
        public float maxLean = 30f;

        /// <summary>손가락 끝 목표와 실제 손목 위치 사이 남은 거리 m (0 에 가까우면 화면에 닿음). 손을 뻗지 않으면 -1</summary>
        public float ReachGap { get; private set; } = -1f;

        public bool HasBadge { get { return badge != null; } }
        public bool HasVest { get { return vest != null; } }
        public bool Reaching { get { return reachOn; } }

        Transform spine, spineMid, hips, neck, armR, foreR, handR;
        GameObject vest;
        // 조끼 단면 (몸 루트 기준 좌표: x 오른쪽, y 위, z 앞)
        const int VestBins = 32;
        float[] vestY; Vector2[] vestCenter; float[,] vestR;
        bool bonesFound;
        GameObject badge;
        TextMesh badgeTm;
        int badgeFitTries;
        float height = 1.7f;

        bool reachOn;
        Vector3 reachPoint, reachNormal;
        float reachW, tapClock;

        void FindBones()
        {
            if (bonesFound) return;
            bonesFound = true;
            spine = Bone("Spine2") ?? Bone("Spine1") ?? Bone("Spine");
            spineMid = Bone("Spine1") ?? spine;
            hips = Bone("Hips");
            neck = Bone("Neck");
            armR = Bone("RightArm");
            foreR = Bone("RightForeArm");
            handR = Bone("RightHand");
            var col = GetComponent<CapsuleCollider>();
            if (col != null) height = col.height;
        }

        Transform Bone(string n)
        {
            foreach (var t in GetComponentsInChildren<Transform>(true))
            {
                string s = t.name;
                int c = s.LastIndexOf(':');
                if (c >= 0) s = s.Substring(c + 1);
                if (s == n) return t;
            }
            return null;
        }

        // ============================================================ 배지 (둥근 캔뱃지)
        public void SetBadge(bool on)
        {
            FindBones();
            if (!on)
            {
                if (badge != null) Destroy(badge);
                badge = null; badgeTm = null;
                return;
            }
            if (badge != null) return;
            float s = Mathf.Clamp(height / 1.75f, 0.6f, 1.1f);
            float D = badgeDiameter * s;
            Vector3 f = NavMath.Flat(transform.forward).normalized;
            if (f.sqrMagnitude < 1e-6f) f = Vector3.forward;
            Vector3 rgt = Vector3.Cross(Vector3.up, f);
            // 가슴 앞: Spine2 본 높이 근처, 몸 앞으로 (몸통 두께 ≈ 키의 7 %). 왼쪽 가슴이면 몸 왼쪽으로 옮기고 그만큼 몸 쪽으로 조금 들임
            Vector3 chest = spine != null ? spine.position : transform.position + Vector3.up * height * 0.72f;
            float side = badgeOnLeftChest ? -height * 0.045f : 0f;
            float depth = height * 0.075f + 0.008f - (badgeOnLeftChest ? height * 0.006f : 0f);
            Vector3 pos = NavMath.Flat(transform.position) + Vector3.up * (chest.y + (vest == null ? height * 0.02f : -height * 0.02f)) + f * depth + rgt * side;
            Quaternion rot = Quaternion.LookRotation(-f, Vector3.up);   // +Z 가 몸 쪽 = 인쇄면은 바깥에서 보임
            if (vest != null)
            {
                // 조끼 앞면 바로 위에 (몸 루트 기준 높이로 단면을 찾아 그 방향 반지름 사용)
                float yLocal = transform.InverseTransformPoint(pos).y;
                float ang = badgeOnLeftChest ? -22f : 0f;
                Vector3 front = VestSurface(yLocal, ang, 0.006f);
                pos = transform.TransformPoint(front);
                Vector3 nrm = transform.TransformDirection(new Vector3(Mathf.Sin(ang * Mathf.Deg2Rad), 0f, Mathf.Cos(ang * Mathf.Deg2Rad)));
                rot = Quaternion.LookRotation(-nrm, Vector3.up);
            }
            else if (SnapBadgeToTorso(transform.InverseTransformPoint(pos).y, side, D, 0.0035f, ref pos, ref rot)) { }   // DCS: 실제 가슴 표면에 붙임
            else if (badgeOnLeftChest) rot = Quaternion.AngleAxis(-8f, Vector3.up) * rot;   // 가슴 곡면을 따라 살짝 바깥으로

            badge = new GameObject("TourBadge");
            badge.transform.SetPositionAndRotation(pos, rot);

            // 캔뱃지: 은색 금속 테두리(옆면) → 광택 인쇄면(배지 색) → 흰 링 → 안쪽 원 → 아래 흰 리본
            const float T = 0.007f;   // 배지 두께 (SnapBadgeToTorso 의 halfT 0.0035 와 맞춤)
            var metal = ARIMaterials.Lit(new Color(0.8f, 0.81f, 0.83f), 0.85f, 0.9f);
            var face = GlossyPrint(badgeColor);
            var white = GlossyPrint(new Color(0.97f, 0.97f, 0.95f));
            Disc("Shell", 0f, D, T, metal);
            Disc("Face", -T * 0.5f - 0.0004f, D * 0.965f, 0.0008f, face);
            Disc("Ring", -T * 0.5f - 0.0010f, D * 0.80f, 0.0008f, white);
            Disc("Inner", -T * 0.5f - 0.0016f, D * 0.74f, 0.0008f, face);
            Box("Ribbon", new Vector3(0f, -D * 0.2f, -T * 0.5f - 0.0024f), new Vector3(D * 0.66f, D * 0.17f, 0.0008f), white);

            // 글씨: 위 DOCENT TOUR (흰, 작게) / 가운데 ARI (흰, 크게) / 리본 안 도슨트 관람중 (배지 색)
            float zt = -T * 0.5f - 0.0032f;
            Label(badge.transform, "Head", "DOCENT TOUR", new Vector3(0f, D * 0.25f, zt), Quaternion.identity, Color.white, D * 0.46f, FontStyle.Bold);
            Label(badge.transform, "Logo", "ARI", new Vector3(0f, D * 0.05f, zt), Quaternion.identity, Color.white, D * 0.36f, FontStyle.Bold);
            badgeTm = Label(badge.transform, "Text", badgeText, new Vector3(0f, -D * 0.2f, zt), Quaternion.identity, badgeColor * 0.75f + new Color(0f, 0f, 0f, 0.25f), D * 0.58f, FontStyle.Bold);
            // 반짝임: 왼쪽 위 작은 하이라이트 (코팅된 캔뱃지 느낌)
            var gloss = ARIMaterials.Unlit(new Color(1f, 1f, 1f));
            Disc("Gloss", -T * 0.5f - 0.0036f, D * 0.07f, 0.0004f, gloss, new Vector2(-D * 0.3f, D * 0.3f));
            badgeFitTries = 0;

            // 몸과 함께 움직이게 가슴 본(없으면 몸)에 붙임
            badge.transform.SetParent(spine != null ? spine : transform, true);
        }

        /// <summary>
        /// DCS 2026-11-30: 배지를 지금 자세의 실제 가슴 표면에 붙임 (예전엔 키 비율로 앞 거리를 어림해서 가슴에서 떠 보였음).
        /// 몸통 정점(TorsoPoints, 몸 루트 기준) 중 높이 yLocal · 옆 x 근처에서 가장 앞쪽 = 표면, 주변 앞쪽 거리의 기울기 = 표면 방향.
        /// 배지 뒷면(두께의 반 halfT)이 표면에 닿게 둠. 정점이 모자라면 false (예전 방식 사용)
        /// </summary>
        bool SnapBadgeToTorso(float yLocal, float x, float diameter, float halfT, ref Vector3 pos, ref Quaternion rot)
        {
            var pts = TorsoPoints(true, true);   // 관절 구(검은 공) · 어깨에 붙은 가슴판 윗부분도 보이는 표면이므로 포함
            if (pts.Count < 80) { WarnSnap("몸통 정점 " + pts.Count + "개"); return false; }
            const float r = 0.022f, d = 0.03f;
            // DCS 2026-12-01: 옆 위치는 지금 자세의 몸통 가운데 기준 (걷다가 멈춘 자세처럼 가슴이 몸 루트에서 비켜 있어도 가슴판 위에 오게)
            //   앞뒤도 마찬가지: 걷는 자세에서 가슴이 몸 루트보다 10 cm 넘게 뒤에 있을 수 있음 → "앞쪽" 기준을 루트(z 0) 대신 그때 몸통 가운데로
            {
                float xmin = float.MaxValue, xmax = float.MinValue, zmin = float.MaxValue, zmax = float.MinValue;
                for (int i = 0; i < pts.Count; i++)
                {
                    var p = pts[i]; if (Mathf.Abs(p.y - yLocal) > 0.06f) continue;
                    if (p.x < xmin) xmin = p.x; if (p.x > xmax) xmax = p.x; if (p.z < zmin) zmin = p.z; if (p.z > zmax) zmax = p.z;
                }
                if (xmax > xmin) x += (xmin + xmax) * 0.5f;
                frontFloor = zmax > zmin ? (zmin + zmax) * 0.5f : 0f;
            }
            // 높이 고르기: 배지 위 · 가운데 · 아래가 모두 가슴판 위에 오는 곳 (가슴판 아래 틈에 걸쳐 뜨지 않게).
            //   세 점 중 가장 뒤로 들어간 앞쪽 거리가 클수록 좋음, 처음 높이에서 멀면 조금 감점
            float bestY = yLocal, bestScore = float.NegativeInfinity, h2 = diameter * 0.42f;
            for (float y = yLocal - 0.01f; y <= yLocal + 0.14f; y += 0.005f)
            {
                float a = FrontZ(pts, x, y - h2, 0.015f), m = FrontZ(pts, x, y, 0.015f), b = FrontZ(pts, x, y + h2, 0.015f);
                if (float.IsNegativeInfinity(a) || float.IsNegativeInfinity(m) || float.IsNegativeInfinity(b)) continue;
                // 위아래 앞쪽 거리 차이(곡면·틈)가 작을수록 평평한 판 위 → 가산
                float flat = Mathf.Abs(a - m) + Mathf.Abs(b - m);
                float score = Mathf.Min(a, Mathf.Min(m, b)) - 1.5f * flat - 0.04f * Mathf.Abs(y - yLocal);
                if (score > bestScore) { bestScore = score; bestY = y; }
            }
            yLocal = bestY;
            float z0 = FrontZ(pts, x, yLocal, r);
            if (float.IsNegativeInfinity(z0)) { WarnSnap("가슴 표면을 못 찾음"); return false; }
            // 표면 기울기: 좌우 · 위아래로 조금 옮겨 앞쪽 거리를 비교 (값이 없으면 그 방향은 평평하다고 봄)
            float zl = FrontZ(pts, x - d, yLocal, r), zr = FrontZ(pts, x + d, yLocal, r);
            float zd = FrontZ(pts, x, yLocal - d, r), zu = FrontZ(pts, x, yLocal + d, r);
            float dzdx = !float.IsNegativeInfinity(zl) && !float.IsNegativeInfinity(zr) ? (zr - zl) / (2f * d) : 0f;
            float dzdy = !float.IsNegativeInfinity(zd) && !float.IsNegativeInfinity(zu) ? (zu - zd) / (2f * d) : 0f;
            // 기울기는 ±35° 안으로 (팔·주름 때문에 튀지 않게)
            dzdx = Mathf.Clamp(dzdx, -0.7f, 0.7f); dzdy = Mathf.Clamp(dzdy, -0.7f, 0.7f);
            Vector3 nLocal = new Vector3(-dzdx, -dzdy, 1f).normalized;
            Vector3 surf = new Vector3(x, yLocal, z0);
            // 둥근 가슴판에 평평한 배지를 대면 한쪽이 몸에 묻힘 → 배지 크기 안의 앞쪽 표면 점 중 가장 튀어나온 만큼만 밖으로
            float rad = diameter * 0.5f * 1.08f, lift = 0f;   // 정점 사이 곡면까지 덮도록 반지름에 8 % 여유
            for (int i = 0; i < pts.Count; i++)
            {
                Vector3 q = pts[i] - surf;
                float hgt = Vector3.Dot(q, nLocal);
                if (hgt < -0.03f) continue;                                // 몸 뒤쪽 · 안쪽 점은 무시
                if ((q - nLocal * hgt).sqrMagnitude > rad * rad) continue; // 배지 원 밖
                if (hgt > lift) lift = hgt;
            }
            surf += nLocal * (Mathf.Min(lift, 0.03f) + 0.003f);
            Vector3 nWorld = transform.TransformDirection(nLocal).normalized;
            pos = transform.TransformPoint(surf) + nWorld * (halfT + 0.0012f);
            rot = Quaternion.LookRotation(-nWorld, transform.up);   // +Z 가 몸 쪽
            return true;
        }

        /// <summary>몸 루트 기준 (x, y) 근처 정점 중 가장 앞(z 최대, 몸통 가운데보다 앞만). 없으면 -∞</summary>
        float frontFloor;   // 이 앞쪽(z)만 가슴 앞면으로 봄 = 지금 자세의 몸통 가운데
        float FrontZ(List<Vector3> pts, float x, float y, float r)
        {
            float best = float.NegativeInfinity;
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                if (Mathf.Abs(p.y - y) > r || Mathf.Abs(p.x - x) > r || p.z <= frontFloor) continue;
                if (p.z > best) best = p.z;
            }
            return best;
        }

        /// <summary>투어 참가자 옷차림: 배지 (+ wearVest 가 켜져 있으면 조끼)</summary>
        public void SetTourOutfit(bool on)
        {
            if (on) { if (wearVest) SetVest(true); SetBadge(true); }
            else { SetBadge(false); SetVest(false); }
        }

        // ============================================================ 조끼
        public void SetVest(bool on)
        {
            FindBones();
            if (!on)
            {
                if (vest != null) Destroy(vest);
                vest = null;
                return;
            }
            if (vest != null) return;
            if (badge != null) { Destroy(badge); badge = null; }   // 조끼 위로 다시 달기 위해

            float s = Mathf.Clamp(height / 1.75f, 0.55f, 1.15f);
            float yBot = hips != null ? transform.InverseTransformPoint(hips.position).y + height * 0.02f : height * 0.54f;
            float yTop = neck != null ? transform.InverseTransformPoint(neck.position).y - height * 0.04f : height * 0.80f;
            if (yTop - yBot < height * 0.12f) { yBot = height * 0.54f; yTop = height * 0.80f; }

            const int N = 17;
            vestY = new float[N]; vestCenter = new Vector2[N]; vestR = new float[N, VestBins];
            var pts = TorsoPoints();
            bool fitted = MeasureSlices(pts, yBot, yTop, N);
            if (fitted)
            {
                // 잰 값이 이상하면(모델 크기 변환 문제 등) 타원으로
                float sum = 0f;
                for (int j = 0; j < N; j++) for (int k = 0; k < VestBins; k++) sum += vestR[j, k];
                float avg = sum / (N * VestBins);
                if (avg < 0.05f * s || avg > 0.35f * s) { fitted = false; Debug.LogWarning("[VisitorBody] 몸 단면 측정값이 이상해 기본 조끼 모양을 씁니다 (평균 반지름 " + avg.ToString("F2") + " m)"); }
            }
            if (!fitted)
            {
                // 몸 메쉬가 없으면(원기둥 대체 모델) 타원 단면
                for (int j = 0; j < N; j++)
                {
                    vestY[j] = Mathf.Lerp(yBot, yTop, j / (float)(N - 1));
                    vestCenter[j] = Vector2.zero;
                    for (int k = 0; k < VestBins; k++)
                    {
                        float a = k * Mathf.PI * 2f / VestBins;
                        float rx = 0.17f * s, rz = 0.115f * s;
                        float sx = Mathf.Sin(a), cz = Mathf.Cos(a);
                        vestR[j, k] = rx * rz / Mathf.Sqrt(rz * rz * sx * sx + rx * rx * cz * cz);
                    }
                }
            }
            for (int j = 0; j < N; j++) for (int k = 0; k < VestBins; k++) vestR[j, k] += vestOffset;

            vest = new GameObject("TourVest");
            vest.transform.SetPositionAndRotation(transform.position, transform.rotation);
            var mf = vest.AddComponent<MeshFilter>();
            var mr = vest.AddComponent<MeshRenderer>();
            mf.sharedMesh = BuildVestMesh(N);
            mr.sharedMaterials = new[] { VestMaterial(vestColor, 0.3f, vestGlow), VestMaterial(stripeColor, 0.85f, vestGlow * 0.6f) };
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

            // 등 글씨 (뒤에서 읽힘: 글씨 앞(+Z)이 몸 앞쪽과 같은 방향)
            float wBack = VestWidthAt(0.45f) * 0.8f;
            Vector3 pTitle = VestSurface(Mathf.Lerp(yBot, yTop, 0.73f), 180f, 0.005f);
            Vector3 pText = VestSurface(Mathf.Lerp(yBot, yTop, 0.43f), 180f, 0.005f);
            Label(vest.transform, "BackTitle", vestBackTitle, pTitle, Quaternion.identity, new Color(0.05f, 0.1f, 0.12f), wBack * 0.85f, FontStyle.Bold);
            Label(vest.transform, "BackText", vestBackText, pText, Quaternion.identity, new Color(0.05f, 0.1f, 0.12f), wBack, FontStyle.Bold);
            badgeFitTries = 0;

            vest.transform.SetParent(spineMid != null ? spineMid : transform, true);
        }

        static Material VestMaterial(Color c, float smooth, float glow)
        {
            var m = ARIMaterials.Lit(c, smooth);
            if (glow > 0f && m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", c * glow);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            return m;
        }

        static string BoneShortName(string n)
        {
            int c = n.LastIndexOf(':');
            return c >= 0 ? n.Substring(c + 1) : n;
        }

        /// <summary>지금 자세의 몸통 정점 (척추·골반 본이 가장 크게 움직이는 정점만, 팔·다리·머리 제외). 몸 루트 기준 좌표</summary>
        List<Vector3> TorsoPoints(bool includeJoints = false, bool includeShoulders = false)
        {
            var list = new List<Vector3>();
            foreach (var smr in GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (smr == null || smr.sharedMesh == null) continue;
                if (!includeJoints && smr.name.ToLowerInvariant().Contains("joint")) continue;
                BoneWeight[] bw = null;
                try { bw = smr.sharedMesh.boneWeights; } catch { bw = null; }
                var bones = smr.bones;
                var baked = new Mesh();
                smr.BakeMesh(baked, true);
                var v = baked.vertices;
                Destroy(baked);
                Matrix4x4 m = BakedToWorld(smr, ref v);
                bool useWeights = bw != null && bw.Length == v.Length && bones != null && bones.Length > 0;
                for (int i = 0; i < v.Length; i++)
                {
                    if (useWeights)
                    {
                        int bi = bw[i].boneIndex0;
                        if (bi < 0 || bi >= bones.Length || bones[bi] == null) continue;
                        string b = BoneShortName(bones[bi].name);
                        bool torso = b == "Spine" || b == "Spine1" || b == "Spine2" || b == "Hips";
                        // 배지용: 가슴판 윗부분은 어깨 · 목 뼈에 붙어 있으므로 함께 (팔 · 머리는 제외)
                        if (!torso && !(includeShoulders && (b == "LeftShoulder" || b == "RightShoulder" || b == "Neck"))) continue;
                    }
                    Vector3 p = transform.InverseTransformPoint(m.MultiplyPoint3x4(v[i]));
                    if (!useWeights && Mathf.Abs(p.x) > height * 0.12f) continue;   // 가중치가 없으면 팔을 대충 뺌
                    list.Add(p);
                }
            }
            return list;
        }

        /// <summary>
        /// DCS 2026-12-01: BakeMesh 결과를 월드 좌표로 바꾸는 행렬.
        /// 사람 모델(FBX, cm 단위 · 부모 크기 0.009)에서 BakeMesh(useScale: true) 정점이 cm 그대로 나와(키 179 m)
        /// 예전 방식(위치 · 회전만 곱함)으로는 가슴 표면을 못 찾고 어림값 자리에 달려, 달 때 자세에 따라 몸 앞 · 옆으로 떠 보였음.
        /// → useScale true / false 두 결과와 (위치 · 회전) / localToWorld 두 행렬 중 렌더러 월드 경계 상자와 크기 · 중심이 가장 맞는 조합을 고름.
        /// </summary>
        static Matrix4x4 BakedToWorld(SkinnedMeshRenderer smr, ref Vector3[] verts)
        {
            Bounds want = smr.bounds;
            Matrix4x4 trs = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one), l2w = smr.transform.localToWorldMatrix;
            Vector3[] best = verts; Matrix4x4 bestM = trs; float bestErr = float.MaxValue;
            for (int bake = 0; bake < 2; bake++)
            {
                Vector3[] v = verts;
                if (bake == 1)
                {
                    var tmp = new Mesh();
                    smr.BakeMesh(tmp, false);
                    v = tmp.vertices;
                    Destroy(tmp);
                }
                if (v.Length == 0) continue;
                for (int k = 0; k < 2; k++)
                {
                    var M = k == 0 ? trs : l2w;
                    var b = new Bounds(M.MultiplyPoint3x4(v[0]), Vector3.zero);
                    for (int i = 1; i < v.Length; i += 5) b.Encapsulate(M.MultiplyPoint3x4(v[i]));
                    float err = Mathf.Abs(Mathf.Log(Mathf.Max(1e-4f, b.size.y) / Mathf.Max(1e-4f, want.size.y))) + (b.center - want.center).magnitude;
                    if (err < bestErr) { bestErr = err; best = v; bestM = M; }
                }
            }
            verts = best;
            return bestM;
        }

        static bool snapWarned;
        void WarnSnap(string why)
        {
            if (snapWarned) return;
            snapWarned = true;
            Debug.LogWarning("[VisitorBody] 배지를 가슴 표면에 못 붙여 어림 위치를 씁니다 (" + name + ": " + why + ")");
        }

        /// <summary>높이별 단면을 각도 칸마다 가장 바깥 거리로 잼. 정점이 너무 적으면 false</summary>
        bool MeasureSlices(List<Vector3> pts, float yBot, float yTop, int n)
        {
            if (pts.Count < 80) return false;
            float half = (yTop - yBot) / (n - 1) * 0.75f + 0.01f;
            var have = new bool[n];
            for (int j = 0; j < n; j++)
            {
                float y = Mathf.Lerp(yBot, yTop, j / (float)(n - 1));
                vestY[j] = y;
                float xmin = float.MaxValue, xmax = float.MinValue, zmin = float.MaxValue, zmax = float.MinValue;
                int cnt = 0;
                foreach (var p in pts)
                {
                    if (Mathf.Abs(p.y - y) > half) continue;
                    cnt++;
                    xmin = Mathf.Min(xmin, p.x); xmax = Mathf.Max(xmax, p.x); zmin = Mathf.Min(zmin, p.z); zmax = Mathf.Max(zmax, p.z);
                }
                if (cnt < 12) continue;
                var c = new Vector2((xmin + xmax) * 0.5f, (zmin + zmax) * 0.5f);
                vestCenter[j] = c;
                var r = new float[VestBins];
                foreach (var p in pts)
                {
                    if (Mathf.Abs(p.y - y) > half) continue;
                    float dx = p.x - c.x, dz = p.z - c.y;
                    float a = Mathf.Atan2(dx, dz);                      // 0 = 앞(+z), +90° = 오른쪽(+x)
                    int k = Mathf.FloorToInt(Mathf.Repeat(a / (Mathf.PI * 2f) * VestBins + 0.5f, VestBins)) % VestBins;
                    r[k] = Mathf.Max(r[k], Mathf.Sqrt(dx * dx + dz * dz));
                }
                FillCircular(r);
                for (int pass = 0; pass < 2; pass++)
                {
                    var t = (float[])r.Clone();
                    for (int k = 0; k < VestBins; k++)
                        r[k] = Mathf.Max(t[k], (t[(k + VestBins - 1) % VestBins] + 2f * t[k] + t[(k + 1) % VestBins]) * 0.25f);
                }
                for (int k = 0; k < VestBins; k++) vestR[j, k] = r[k];
                have[j] = true;
            }
            // 비어 있는 단면은 가까운 단면으로 채움
            int any = System.Array.IndexOf(have, true);
            if (any < 0) return false;
            for (int j = 0; j < n; j++)
            {
                if (have[j]) continue;
                int src = -1;
                for (int d = 1; d < n && src < 0; d++)
                {
                    if (j - d >= 0 && have[j - d]) src = j - d;
                    else if (j + d < n && have[j + d]) src = j + d;
                }
                vestCenter[j] = vestCenter[src];
                for (int k = 0; k < VestBins; k++) vestR[j, k] = vestR[src, k];
            }
            // 위아래로 한 번 부드럽게 (옷은 몸의 오목한 곳을 따라 들어가지 않음)
            var copy = (float[,])vestR.Clone();
            for (int j = 1; j < n - 1; j++)
                for (int k = 0; k < VestBins; k++)
                    vestR[j, k] = Mathf.Max(copy[j, k], (copy[j - 1, k] + copy[j + 1, k]) * 0.5f);
            return true;
        }

        static void FillCircular(float[] r)
        {
            int n = r.Length;
            int first = -1;
            for (int k = 0; k < n; k++) if (r[k] > 0f) { first = k; break; }
            if (first < 0) return;
            for (int k = 0; k < n; k++)
            {
                if (r[k] > 0f) continue;
                int a = k, b = k, da = 0, db = 0;
                while (r[a] <= 0f) { a = (a + n - 1) % n; da++; }
                while (r[b] <= 0f) { b = (b + 1) % n; db++; }
                r[k] = Mathf.Lerp(r[a], r[b], da / (float)(da + db));
            }
        }

        /// <summary>조끼 표면 위의 점 (몸 루트 기준). angleDeg 0 = 앞, 180 = 뒤. out = 표면에서 더 띄우는 거리</summary>
        Vector3 VestSurface(float y, float angleDeg, float outward)
        {
            int n = vestY.Length;
            int j = 0;
            for (int i = 1; i < n; i++) if (Mathf.Abs(vestY[i] - y) < Mathf.Abs(vestY[j] - y)) j = i;
            float a = angleDeg * Mathf.Deg2Rad;
            int k = Mathf.FloorToInt(Mathf.Repeat(a / (Mathf.PI * 2f) * VestBins + 0.5f, VestBins)) % VestBins;
            float r = vestR[j, k] + outward;
            Vector2 c = vestCenter[j];
            return new Vector3(c.x + Mathf.Sin(a) * r, y, c.y + Mathf.Cos(a) * r);
        }

        float VestWidthAt(float frac)
        {
            int n = vestY.Length;
            int j = Mathf.Clamp(Mathf.RoundToInt(frac * (n - 1)), 0, n - 1);
            return vestR[j, VestBins / 4] + vestR[j, 3 * VestBins / 4];
        }

        /// <summary>단면 링을 이어 조끼 메쉬를 만든다. 바깥·안쪽 면 모두, 반사띠는 두 번째 서브메쉬, 위쪽 앞은 V 넥</summary>
        Mesh BuildVestMesh(int n)
        {
            var verts = new List<Vector3>();
            for (int side = 0; side < 2; side++)
                for (int j = 0; j < n; j++)
                    for (int k = 0; k < VestBins; k++)
                    {
                        float a = k * Mathf.PI * 2f / VestBins;
                        float r = vestR[j, k];
                        verts.Add(new Vector3(vestCenter[j].x + Mathf.Sin(a) * r, vestY[j], vestCenter[j].y + Mathf.Cos(a) * r));
                    }
            int off = n * VestBins;
            var body = new List<int>();
            var stripe = new List<int>();
            for (int j = 0; j < n - 1; j++)
            {
                float frac = (j + 0.5f) / (n - 1);
                bool isStripe = (frac > 0.24f && frac < 0.31f) || (frac > 0.55f && frac < 0.62f);
                // V 넥: 위로 갈수록 앞쪽이 넓게 열림
                float vHalf = frac > 0.62f ? Mathf.Lerp(0f, 50f, (frac - 0.62f) / 0.38f) : 0f;
                var tri = isStripe ? stripe : body;
                for (int k = 0; k < VestBins; k++)
                {
                    float angMid = Mathf.Abs(Mathf.DeltaAngle(0f, (k + 0.5f) * 360f / VestBins));
                    if (angMid < vHalf) continue;
                    int k2 = (k + 1) % VestBins;
                    int a = j * VestBins + k, b = j * VestBins + k2, c = (j + 1) * VestBins + k, d = (j + 1) * VestBins + k2;
                    // 바깥 면 (밖에서 볼 때 시계 방향 = Unity 앞면). k 는 앞(+z)에서 오른쪽(+x)으로 증가
                    tri.Add(a); tri.Add(b); tri.Add(c);
                    tri.Add(b); tri.Add(d); tri.Add(c);
                    // 안쪽 면 (반대 방향 — 열린 V 넥·아래 끝으로 안이 보여도 비지 않게)
                    tri.Add(off + a); tri.Add(off + c); tri.Add(off + b);
                    tri.Add(off + b); tri.Add(off + c); tri.Add(off + d);
                }
            }
            var mesh = new Mesh { name = "TourVest" };
            mesh.SetVertices(verts);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(body, 0);
            mesh.SetTriangles(stripe, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        void Box(string name, Vector3 local, Vector3 scale, Material m, float roll = 0f)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            var c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
            go.transform.SetParent(badge.transform, false);
            go.transform.localPosition = local;
            go.transform.localRotation = Quaternion.Euler(0f, 0f, roll);
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>배지 위 원판 (지름 d, 두께 t, 배지 앞뒤 축 z 에 중심). 원기둥을 눕혀 Z 축 방향으로</summary>
        void Disc(string name, float z, float d, float t, Material m, Vector2 offset = default(Vector2))
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            var c = go.GetComponent<Collider>();
            if (c != null) Destroy(c);
            go.transform.SetParent(badge.transform, false);
            go.transform.localPosition = new Vector3(offset.x, offset.y, z);
            go.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            go.transform.localScale = new Vector3(d, t * 0.5f, d);   // 기본 원기둥 = 지름 1, 높이 2
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        /// <summary>코팅된 인쇄면: 광택은 있되 조명이 어두워도 색이 읽히도록 조금 스스로 빛남</summary>
        static Material GlossyPrint(Color c)
        {
            var m = ARIMaterials.Lit(c, 0.88f);
            if (m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", c * 0.45f);
            }
            return m;
        }

        // 글자 폭을 원하는 폭에 맞추려고 TextMesh 마다 목표 폭을 기억
        readonly System.Collections.Generic.List<LabelFit> fits = new System.Collections.Generic.List<LabelFit>();
        struct LabelFit { public TextMesh tm; public float width; }

        TextMesh Label(Transform parent, string name, string text, Vector3 local, Quaternion localRot, Color color, float width, FontStyle style)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = local;
            go.transform.localRotation = localRot;
            var tm = go.AddComponent<TextMesh>();
            tm.text = text; tm.anchor = TextAnchor.MiddleCenter; tm.alignment = TextAlignment.Center;
            tm.fontSize = 64; tm.fontStyle = style; tm.color = color;
            tm.characterSize = width / Mathf.Max(1, text.Length) * 10f / 64f * 1.6f;   // 대략값 → LateUpdate 에서 실제 폭에 맞춤
            ARIFonts.ApplyDepthTested(tm);   // DCS 2026-12-01: 배지 · 조끼 글씨는 몸 · 벽에 가려지게 (예전엔 벽 너머에서도 글씨만 떠 보였음)
            fits.Add(new LabelFit { tm = tm, width = width });
            return tm;
        }

        void FitLabels()
        {
            if (fits.Count == 0 || badgeFitTries > 30) return;
            badgeFitTries++;
            bool allOk = true;
            for (int i = fits.Count - 1; i >= 0; i--)
            {
                var kv = fits[i];
                if (kv.tm == null) { fits.RemoveAt(i); continue; }
                var r = kv.tm.GetComponent<MeshRenderer>();
                if (r == null) continue;
                float w = r.localBounds.size.x * Mathf.Abs(kv.tm.transform.lossyScale.x);
                if (w < 1e-5f) { allOk = false; continue; }
                kv.tm.characterSize *= kv.width / w;
                fits.RemoveAt(i);
            }
            if (allOk && fits.Count == 0) badgeFitTries = 999;
        }

        // ============================================================ 손 뻗기
        /// <summary>오른손을 화면 점 point 로 뻗기 시작. normal = 화면에서 사람 쪽으로 향하는 방향</summary>
        public void ReachTo(Vector3 point, Vector3 normal)
        {
            FindBones();
            if (!reachOn) tapClock = 0f;
            reachOn = true;
            reachPoint = point;
            reachNormal = normal.sqrMagnitude > 1e-6f ? normal.normalized : -transform.forward;
        }

        public void StopReach() { reachOn = false; }

        void LateUpdate()
        {
            FitLabels();
            float dt = Time.deltaTime;
            reachW = Mathf.MoveTowards(reachW, reachOn ? 1f : 0f, dt / Mathf.Max(0.05f, reachBlendTime));
            if (reachW <= 0f || armR == null || foreR == null || handR == null) return;
            tapClock += dt;
            // 화면을 톡톡: 대부분 닿아 있고 주기마다 살짝 뗐다가 다시 누름
            float ph = (tapClock % tapPeriod) / tapPeriod;
            float lift = ph < 0.25f ? Mathf.Sin(ph / 0.25f * Mathf.PI) * tapLift : 0f;
            Vector3 tgt = reachPoint + reachNormal * (fingerLength + lift);
            float w = Mathf.SmoothStep(0f, 1f, reachW);
            // DCS: 팔 길이로 모자라면 상체를 화면 쪽으로 살짝 숙임 (사람이 화면에 다가가 손가락으로 직접 누르는 자세)
            if (spine != null && maxLean > 0f)
            {
                float arm = (foreR.position - armR.position).magnitude + (handR.position - foreR.position).magnitude;
                float need = (tgt - armR.position).magnitude - arm * 0.92f;
                if (need > 0f)
                {
                    Vector3 pivot = hips != null ? hips.position : transform.position + Vector3.up * height * 0.5f;
                    float lever = Mathf.Max(0.2f, armR.position.y - pivot.y);
                    float lean = Mathf.Min(maxLean, Mathf.Asin(Mathf.Clamp01(need / lever)) * Mathf.Rad2Deg) * w;
                    Vector3 toT = tgt - pivot; toT.y = 0f;
                    Vector3 side = Vector3.Cross(Vector3.up, toT.sqrMagnitude > 1e-6f ? toT.normalized : transform.forward);
                    spine.rotation = Quaternion.AngleAxis(lean, side) * spine.rotation;
                }
            }
            SolveTwoBone(armR, foreR, handR, tgt, w);
            ReachGap = reachOn ? (handR.position - tgt).magnitude : -1f;
        }

        /// <summary>
        /// 2관절 IK (어깨 a, 팔꿈치 b, 손목 c 를 목표 t 로). 팔꿈치는 애니메이션의 굽은 쪽(아래·바깥)을 유지.
        /// 참고: D. Holden, "Simple Two Joint IK" — 각도는 코사인 법칙으로, 회전축은 팔 평면의 법선.
        /// </summary>
        static void SolveTwoBone(Transform A, Transform B, Transform C, Vector3 t, float weight)
        {
            Vector3 a = A.position, b = B.position, c = C.position;
            float lab = (b - a).magnitude, lcb = (c - b).magnitude;
            if (lab < 1e-4f || lcb < 1e-4f) return;
            float lat = Mathf.Clamp((t - a).magnitude, 0.02f, lab + lcb - 0.005f);

            float ac_ab_0 = Mathf.Acos(Mathf.Clamp(Vector3.Dot((c - a).normalized, (b - a).normalized), -1f, 1f));
            float ba_bc_0 = Mathf.Acos(Mathf.Clamp(Vector3.Dot((a - b).normalized, (c - b).normalized), -1f, 1f));
            float ac_at_0 = Mathf.Acos(Mathf.Clamp(Vector3.Dot((c - a).normalized, (t - a).normalized), -1f, 1f));
            float ac_ab_1 = Mathf.Acos(Mathf.Clamp((lcb * lcb - lab * lab - lat * lat) / (-2f * lab * lat), -1f, 1f));
            float ba_bc_1 = Mathf.Acos(Mathf.Clamp((lat * lat - lab * lab - lcb * lcb) / (-2f * lab * lcb), -1f, 1f));

            // 팔꿈치 굽힘 축: 지금 팔 평면. 팔이 거의 펴져 있으면 몸 아래쪽을 기준으로
            Vector3 axis0 = Vector3.Cross(c - a, b - a);
            if (axis0.sqrMagnitude < 1e-8f) axis0 = Vector3.Cross(c - a, Vector3.down);
            axis0.Normalize();
            Vector3 axis1 = Vector3.Cross(c - a, t - a);
            bool hasAxis1 = axis1.sqrMagnitude > 1e-8f;
            if (hasAxis1) axis1.Normalize();

            Quaternion aRot0 = A.rotation, bRot0 = B.rotation;
            Quaternion r0 = Quaternion.AngleAxis((ac_ab_1 - ac_ab_0) * Mathf.Rad2Deg, Quaternion.Inverse(aRot0) * axis0);
            Quaternion r1 = Quaternion.AngleAxis((ba_bc_1 - ba_bc_0) * Mathf.Rad2Deg, Quaternion.Inverse(bRot0) * axis0);
            Quaternion r2 = hasAxis1 ? Quaternion.AngleAxis(ac_at_0 * Mathf.Rad2Deg, Quaternion.Inverse(aRot0) * axis1) : Quaternion.identity;

            Quaternion aLocal0 = A.localRotation, bLocal0 = B.localRotation;
            Quaternion aLocal1 = aLocal0 * (r0 * r2);
            Quaternion bLocal1 = bLocal0 * r1;
            A.localRotation = Quaternion.Slerp(aLocal0, aLocal1, weight);
            B.localRotation = Quaternion.Slerp(bLocal0, bLocal1, weight);
        }

        void OnDestroy() { if (badge != null) Destroy(badge); if (vest != null) Destroy(vest); }
    }
}

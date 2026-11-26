// ARI Unity Lab - Exhibit: 전시 작품 1점 (2026-11 개편)
//   이 오브젝트의 위치 = 작품 중심(높이 포함), forward(파란 축) = 작품 정면 → 관람객 쪽.
//   작품 종류(Kind)마다 기본 파라미터가 있고, Inspector 에서 작품별로 바꿀 수 있다 (우클릭 메뉴 "작품 종류 기본값 적용").
//
//   로봇(도슨트) 해설 위치 = 작품 "측면" (관람객 시야를 가리지 않게)
//     벽 작품 : 작품 중심 + 정면 * robotDistance + 옆 * (작품 폭/2 + robotSideGap)
//     조각상  : 작품 중심 + (정면을 sculptureAngle 만큼 돌린 방향) * robotDistance
//     로봇은 관람객 영역 중심(작품 중심 + 정면 * visitorDistance)을 바라보고, 작품 쪽 팔로 작품 중심을 가리킨다.
//   접근 금지 영역(KeepOut 레이어, 보이지 않음): 전역 경로 계획과 관람객 보행에서 피하는 영역. 센서에는 안 보인다.
using UnityEngine;

namespace ARILab
{
    public class Exhibit : MonoBehaviour
    {
        public enum Kind { Painting, Portrait, Mural, Abstract, Sculpture, TactileRelief, MediaArt }
        public enum Viewing { Touch, Close, Distant }
        public enum PresenterSide { VisitorsRight, VisitorsLeft }

        [Header("작품 정보")]
        [Tooltip("작품 번호 (1부터). 투어 방문 순서도 이 번호 순 — 단 아래 tourRank 를 쓰면 그 값 순")]
        public int order = 1;
        [Tooltip("투어 방문 순서를 번호와 다르게 할 때 (0 = 번호 순). 예: 1.5 = 1번과 2번 사이에 방문")]
        public float tourRank = 0f;
        /// <summary>도슨트 방문 순서 정렬 기준</summary>
        public float TourRank { get { return tourRank > 0f ? tourRank : order; } }
        public string titleKo = "작품";
        public string titleEn = "Artwork";
        public string artist = "";
        public string year = "";
        [TextArea(2, 5)] public string description = "";
        public Kind kind = Kind.Painting;
        [Tooltip("관람 유형: Touch 만져도 됨 / Close 가까이 / Distant 떨어져서")]
        public Viewing viewing = Viewing.Close;

        [Header("작품 크기 (m)")]
        [Tooltip("벽 작품: 가로 x 세로. 조각상·부조: 바닥 점유 폭 x 높이")]
        public Vector2 artSize = new Vector2(1.2f, 0.9f);

        [Header("로봇 해설 위치 (작품 종류별 기본값 → 작품마다 조절)")]
        [Tooltip("작품 중심에서 정면 방향으로 로봇 중심까지 거리 m")]
        public float robotDistance = 0.9f;
        [Tooltip("벽 작품: 작품 가장자리에서 옆으로 더 떨어지는 거리 m (작품을 가리지 않도록)")]
        public float robotSideGap = 0.5f;
        [Tooltip("로봇이 서는 쪽 (관람객이 작품을 바라볼 때 기준)")]
        public PresenterSide presenterSide = PresenterSide.VisitorsRight;
        [Tooltip("조각상: 정면에서 몇 도 돌아간 방향에 설지 deg")]
        public float sculptureAngle = 50f;

        [Header("관람객")]
        [Tooltip("작품 중심에서 관람객 무리 중심까지 거리 m (로봇이 바라보는 곳)")]
        public float visitorDistance = 1.8f;
        [Tooltip("관람객이 모이는 영역 반경 m")]
        public float visitorZoneRadius = 1.2f;

        [Header("접근 금지 영역 (KeepOut, 보이지 않음)")]
        [Tooltip("벽 작품: 작품 앞 금지 깊이 m (0 = 없음)")]
        public float keepOutDepth = 0.6f;
        [Tooltip("벽 작품: 작품 폭 양옆 여유 m")]
        public float keepOutMargin = 0.1f;
        [Tooltip("조각상: 중심에서 금지 반경 m")]
        public float keepOutRadius = 1.3f;
        [Tooltip("이 작품을 올린 전시 다이/가벽에서 로봇이 유지할 최소 거리 m (DisplayFixture 가 사용)")]
        public float fixtureClearance = 0.3f;

        [Header("해설")]
        [Tooltip("해설 시간 s")]
        public float dwellTime = 8f;

        [Header("작품별 거리 설정")]
        [Tooltip("0 = 아직 작품별 권장 거리를 저장하지 않음 (Play 때 권장값을 임시 적용). 2 = 저장됨 → Inspector 값을 그대로 씀. 메뉴 7 로 저장")]
        public int distanceProfile = 0;
        [Tooltip("이 작품의 거리 설정 이유 (HUD 표시)")]
        public string distanceNote = "";

        public const int DistanceProfileVersion = 3;   // 3: 경로가 엇갈리지 않도록 2·6·7번은 로봇이 관람객 왼쪽에 섬

        /// <summary>작품마다 다른 권장 거리 (작품 크기·감상 방법 기준). order 1~7 = 현재 전시 작품</summary>
        public struct DistanceSetting
        {
            public float robotDistance, robotSideGap, visitorDistance, visitorZoneRadius, sculptureAngle, dwellTime;
            public PresenterSide side;
            public string note;
        }

        public static bool RecommendedDistance(int order, out DistanceSetting d)
        {
            d = new DistanceSetting { sculptureAngle = 50f, side = PresenterSide.VisitorsRight };
            switch (order)
            {
                case 1: d.robotDistance = 0.75f; d.robotSideGap = 0.45f; d.visitorDistance = 0.9f; d.visitorZoneRadius = 0.9f; d.dwellTime = 9f;
                        d.note = "촉각 부조: 손이 닿는 거리(0.9 m)에서 만지며 감상, 로봇도 바로 옆"; return true;
                case 2: d.side = PresenterSide.VisitorsLeft; d.robotDistance = 1.2f; d.robotSideGap = 0.6f; d.visitorDistance = 2.0f; d.visitorZoneRadius = 1.3f; d.dwellTime = 9f;
                        d.note = "풍경화 1.44×0.9 m: 대각선의 약 1.2배(2 m)"; return true;
                case 3: d.robotDistance = 2.0f; d.robotSideGap = 0.8f; d.visitorDistance = 4.0f; d.visitorZoneRadius = 2.4f; d.dwellTime = 11f;
                        d.note = "대형 벽화 5.4×2.1 m: 3 m 이상 물러서 전체 구도(4 m)"; return true;
                case 4: d.robotDistance = 0.9f; d.robotSideGap = 0.5f; d.visitorDistance = 1.4f; d.visitorZoneRadius = 1.0f; d.dwellTime = 8f;
                        d.note = "초상화 0.66×0.9 m: 붓 자국이 보이게 가까이(1.4 m)"; return true;
                case 5: d.side = PresenterSide.VisitorsLeft;   // 6번 아래 (52, 21) 로 옮긴 뒤: 왼쪽(서쪽)에 서야 이웃 구간과 엇갈리지 않음
                        d.robotDistance = 2.0f; d.robotSideGap = 0f; d.visitorDistance = 2.6f; d.visitorZoneRadius = 1.4f; d.sculptureAngle = 55f; d.dwellTime = 10f;
                        d.note = "조각상: 6번 아래 사방이 빈 자리, 다이 둘레 2.5 m 밖에서 돌아보며(2.6 m)"; return true;
                case 6: d.side = PresenterSide.VisitorsLeft; d.robotDistance = 1.4f; d.robotSideGap = 0.6f; d.visitorDistance = 2.5f; d.visitorZoneRadius = 1.6f; d.dwellTime = 9f;
                        d.note = "추상화 2.4×1.6 m: 색면 대비를 2 m 이상에서(2.5 m)"; return true;
                case 7: d.side = PresenterSide.VisitorsRight;   // 서쪽 대각선 가벽(1·2번 사이)으로 옮긴 뒤: 오른쪽에 서야 경로가 엇갈리지 않음
                        d.robotDistance = 1.1f; d.robotSideGap = 0.5f; d.visitorDistance = 2.0f; d.visitorZoneRadius = 1.2f; d.dwellTime = 8f;
                        d.note = "미디어 아트(1·2번 사이, 서쪽 대각선 가벽 입구 쪽 면): 화면 앞 2 m"; return true;
            }
            return false;
        }

        /// <summary>권장 거리를 적용. save = true 면 저장 표시(이후 Inspector 값 유지)</summary>
        public bool ApplyRecommendedDistance(bool save)
        {
            DistanceSetting d;
            if (!RecommendedDistance(order, out d)) return false;
            robotDistance = d.robotDistance; robotSideGap = d.robotSideGap;
            visitorDistance = d.visitorDistance; visitorZoneRadius = d.visitorZoneRadius;
            if (IsFreeStanding) sculptureAngle = d.sculptureAngle;
            dwellTime = d.dwellTime; distanceNote = d.note; presenterSide = d.side;
            if (save) distanceProfile = DistanceProfileVersion;
            return true;
        }

        // ------------------------------------------------------------ 종류별 기본값
        public struct Preset
        {
            public Viewing viewing;
            public float robotDistance, robotSideGap, sculptureAngle, visitorDistance, visitorZoneRadius;
            public float keepOutDepth, keepOutMargin, keepOutRadius, fixtureClearance, dwellTime;
        }

        public static Preset GetPreset(Kind k)
        {
            switch (k)
            {
                case Kind.Portrait:
                    return new Preset { viewing = Viewing.Close, robotDistance = 0.8f, robotSideGap = 0.45f, visitorDistance = 1.5f, visitorZoneRadius = 1.0f,
                                        keepOutDepth = 0.5f, keepOutMargin = 0.1f, keepOutRadius = 0f, fixtureClearance = 0.3f, dwellTime = 8f };
                case Kind.Mural:
                    return new Preset { viewing = Viewing.Distant, robotDistance = 1.6f, robotSideGap = 0.6f, visitorDistance = 3.5f, visitorZoneRadius = 2.2f,
                                        keepOutDepth = 1.2f, keepOutMargin = 0.1f, keepOutRadius = 0f, fixtureClearance = 0.4f, dwellTime = 10f };
                case Kind.Abstract:
                    return new Preset { viewing = Viewing.Close, robotDistance = 1.0f, robotSideGap = 0.5f, visitorDistance = 2.2f, visitorZoneRadius = 1.4f,
                                        keepOutDepth = 0.7f, keepOutMargin = 0.1f, keepOutRadius = 0f, fixtureClearance = 0.3f, dwellTime = 8f };
                case Kind.Sculpture:
                    return new Preset { viewing = Viewing.Distant, robotDistance = 1.8f, robotSideGap = 0f, sculptureAngle = 50f, visitorDistance = 2.6f, visitorZoneRadius = 1.4f,
                                        keepOutDepth = 0f, keepOutMargin = 0f, keepOutRadius = 1.3f, fixtureClearance = 0.6f, dwellTime = 10f };
                case Kind.TactileRelief:
                    return new Preset { viewing = Viewing.Touch, robotDistance = 1.0f, robotSideGap = 0.35f, visitorDistance = 1.0f, visitorZoneRadius = 0.9f,
                                        keepOutDepth = 0f, keepOutMargin = 0f, keepOutRadius = 0f, fixtureClearance = 0f, dwellTime = 9f };
                case Kind.MediaArt:
                    return new Preset { viewing = Viewing.Close, robotDistance = 1.0f, robotSideGap = 0.5f, visitorDistance = 2.2f, visitorZoneRadius = 1.4f,
                                        keepOutDepth = 0.6f, keepOutMargin = 0.1f, keepOutRadius = 0f, fixtureClearance = 0.3f, dwellTime = 8f };
                default: // Painting
                    return new Preset { viewing = Viewing.Close, robotDistance = 0.9f, robotSideGap = 0.5f, visitorDistance = 1.8f, visitorZoneRadius = 1.2f,
                                        keepOutDepth = 0.6f, keepOutMargin = 0.1f, keepOutRadius = 0f, fixtureClearance = 0.3f, dwellTime = 8f };
            }
        }

        [ContextMenu("작품 종류 기본값 적용")]
        public void ApplyKindDefaults()
        {
            var p = GetPreset(kind);
            viewing = p.viewing; robotDistance = p.robotDistance; robotSideGap = p.robotSideGap;
            if (kind == Kind.Sculpture) sculptureAngle = p.sculptureAngle;
            visitorDistance = p.visitorDistance; visitorZoneRadius = p.visitorZoneRadius;
            keepOutDepth = p.keepOutDepth; keepOutMargin = p.keepOutMargin; keepOutRadius = p.keepOutRadius;
            fixtureClearance = p.fixtureClearance; dwellTime = p.dwellTime;
            EnsureKeepOut();
            foreach (var f in GetComponentsInChildren<DisplayFixture>(true)) f.Refresh();
        }

        // ------------------------------------------------------------ 계산값
        public bool IsFreeStanding { get { return kind == Kind.Sculpture; } }
        /// <summary>작품 중심 (로봇이 가리킬 점)</summary>
        public Vector3 ArtCenter { get { return transform.position; } }
        public Vector3 FloorCenter { get { return NavMath.Flat(transform.position); } }
        /// <summary>작품 정면 (관람객 쪽) 수평 단위벡터</summary>
        public Vector3 FrontNormal
        {
            get
            {
                Vector3 f = NavMath.Flat(transform.forward);
                return f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.back;
            }
        }
        /// <summary>관람객이 작품을 볼 때 오른쪽 방향</summary>
        public Vector3 VisitorsRightDir { get { return Vector3.Cross(FrontNormal, Vector3.up).normalized; } }
        float SideSign { get { return presenterSide == PresenterSide.VisitorsRight ? 1f : -1f; } }

        public Vector3 VisitorCenter { get { return FloorCenter + FrontNormal * visitorDistance; } }

        public Vector3 PresenterPosition
        {
            get
            {
                if (IsFreeStanding)
                {
                    Vector3 d = Quaternion.AngleAxis(-SideSign * sculptureAngle, Vector3.up) * FrontNormal;
                    return FloorCenter + d * robotDistance;
                }
                return FloorCenter + FrontNormal * robotDistance + VisitorsRightDir * SideSign * (artSize.x * 0.5f + robotSideGap);
            }
        }

        public Quaternion PresenterRotation
        {
            get
            {
                Vector3 look = NavMath.Flat(VisitorCenter - PresenterPosition);
                if (look.sqrMagnitude < 0.04f) look = FrontNormal;
                return Quaternion.LookRotation(look.normalized, Vector3.up);
            }
        }

        /// <summary>관람객 영역 안 임의의 관람 위치 (RandomWalker 가 사용)</summary>
        public Vector3 RandomViewingSpot(System.Random rng)
        {
            float u = (float)rng.NextDouble() * 2f - 1f, v = (float)rng.NextDouble() * 2f - 1f;
            return VisitorCenter + VisitorsRightDir * (u * visitorZoneRadius) + FrontNormal * (v * visitorZoneRadius * 0.4f);
        }

        public Color TypeColor
        {
            get
            {
                switch (viewing)
                {
                    case Viewing.Touch: return new Color(0.2f, 0.8f, 0.4f);
                    case Viewing.Distant: return new Color(0.9f, 0.3f, 0.3f);
                    default: return new Color(0.95f, 0.7f, 0.2f);
                }
            }
        }

        public string DisplayTitle { get { return order + ". " + titleKo + (string.IsNullOrEmpty(artist) ? "" : " — " + artist); } }

        // ------------------------------------------------------------ 접근 금지 영역
        void Awake() { EnsureKeepOut(); }

        public void EnsureKeepOut()
        {
            bool need = IsFreeStanding ? keepOutRadius > 0.01f : keepOutDepth > 0.01f;
            Transform k = transform.Find("KeepOut");
            if (!need)
            {
                if (k != null)
                {
                    if (Application.isPlaying) Destroy(k.gameObject); else DestroyImmediate(k.gameObject);
                }
                return;
            }
            if (k == null)
            {
                k = new GameObject("KeepOut").transform;
                k.SetParent(transform, false);
            }
            int layer = SimLayers.KeepOutLayer;
            if (layer >= 0) k.gameObject.layer = layer;
            k.localPosition = Vector3.zero; k.localRotation = Quaternion.identity; k.localScale = Vector3.one;
            var box = k.GetComponent<BoxCollider>();
            var cap = k.GetComponent<CapsuleCollider>();
            float h = transform.position.y;
            if (IsFreeStanding)
            {
                if (box != null) { if (Application.isPlaying) Destroy(box); else DestroyImmediate(box); }
                if (cap == null) cap = k.gameObject.AddComponent<CapsuleCollider>();
                cap.direction = 1; cap.radius = keepOutRadius; cap.height = Mathf.Max(2.2f, keepOutRadius * 2f + 0.2f);
                cap.center = new Vector3(0f, cap.height * 0.5f - h, 0f);
            }
            else
            {
                if (cap != null) { if (Application.isPlaying) Destroy(cap); else DestroyImmediate(cap); }
                if (box == null) box = k.gameObject.AddComponent<BoxCollider>();
                box.size = new Vector3(artSize.x + 2f * keepOutMargin, 1.2f, keepOutDepth);
                box.center = new Vector3(0f, 0.6f - h, keepOutDepth * 0.5f);
            }
        }

        // ------------------------------------------------------------ 기즈모 (Scene 뷰에서 파라미터 확인용)
        void OnDrawGizmos()
        {
            Vector3 up = Vector3.up * 0.03f;
            Gizmos.color = TypeColor;
            DrawCircle(VisitorCenter + up, visitorZoneRadius);                       // 관람객 영역
            Vector3 p = PresenterPosition + up;
            Gizmos.color = new Color(0.2f, 0.6f, 1f);
            Gizmos.DrawWireSphere(p, 0.3f);                                          // 로봇 해설 위치
            Gizmos.DrawLine(p, p + PresenterRotation * Vector3.forward * 0.8f);      // 로봇이 바라보는 방향
            Gizmos.color = new Color(1f, 1f, 1f, 0.7f);
            Gizmos.DrawLine(p + Vector3.up * 1.1f, ArtCenter);                       // 팔로 가리키는 선
        }

        void OnDrawGizmosSelected()
        {
#if UNITY_EDITOR
            UnityEditor.Handles.Label(PresenterPosition + Vector3.up * 1.9f, "ARI @ " + order + ". " + titleEn);
#endif
        }

        static void DrawCircle(Vector3 c, float r)
        {
            const int n = 32;
            Vector3 prev = c + new Vector3(r, 0f, 0f);
            for (int i = 1; i <= n; i++)
            {
                float a = i * 2f * Mathf.PI / n;
                Vector3 q = c + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                Gizmos.DrawLine(prev, q);
                prev = q;
            }
        }
    }
}

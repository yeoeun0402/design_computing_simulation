// DCS: 사람끼리 몸이 겹치지 않게 하는 공용 분리 단계 (2026-11-30)
//   왜: Reachy 관람객(ExhibitionVisitorModel)은 목표점으로 좌표를 바로 옮기고, ARI 관람객(RandomWalker)도
//       투어·시나리오 이동(Script/Approach/Patrol)에서는 다른 사람을 보지 않아 서로 통과했음.
//   어떻게: 모든 사람이 이번 프레임 이동을 마친 뒤(LateUpdate) 겹친 쌍을 밀어 떼어 놓음.
//     - 걷는 사람이 서 있는 사람보다 더 많이 비켜 감 (서 있는 사람이 크게 밀리지 않게)
//     - 걷는 사람은 앞사람을 옆으로 돌아가도록 진행 방향의 옆으로도 조금 밀림 (정면에서 만나도 멈추지 않게)
//     - 고정된 사람(데스크에서 팜플렛 받는 대표, 터치스크린 누르는 사람, 시나리오가 세워 둔 사람, P 일시정지)은
//       움직이지 않고 상대만 비켜 감
//     - 밀린 방향에 벽·작품(Obstacle 층)이 있으면 그 면을 따라 미끄러지거나 그 프레임은 안 밀림
//   씬 편집 없이 Play 하면 자동으로 생김 (RuntimeInitializeOnLoadMethod). 인스펙터에서 끄거나 값 조정 가능.
using System.Collections.Generic;
using ARILab;
using UnityEngine;

namespace ReachyExhibition
{
    [DefaultExecutionOrder(-200)]   // 다른 LateUpdate(팔 IK 등)보다 먼저 몸 위치를 확정
    public sealed class CrowdSeparation : MonoBehaviour
    {
        [Tooltip("다른 무리/사람 사이에 더 두는 여유 m (몸 반지름 합 + 이 값)")]
        public float personalMargin = 0.10f;
        [Tooltip("같은 Reachy 무리 일행끼리의 여유 m")]
        public float groupMargin = 0.05f;
        [Tooltip("한 프레임에 밀어낼 수 있는 최대 속도 m/s (처음 겹쳐 있을 때 순간이동 방지)")]
        public float maxPushSpeed = 1.8f;
        [Tooltip("걷는 사람이 앞사람을 옆으로 돌아가게 하는 비율")]
        [Range(0f, 1f)] public float sidestep = 0.5f;
        [Range(1, 6)] public int iterations = 3;
        public bool drawGizmos;

        public static CrowdSeparation Instance { get; private set; }

        private struct Agent
        {
            public Transform t;
            public float radius;
            public bool pinned;
            public int group;          // Reachy 무리 번호 (ARI 관람객은 -1)
            public Vector3 start;      // 이번 프레임 이동 후 위치
            public Vector3 pos;        // 분리 중 위치
            public Vector3 vel;        // 이번 프레임 스스로 움직인 속도 (평면)
        }

        private readonly List<Agent> agents = new List<Agent>(64);
        private readonly Dictionary<Transform, Vector3> lastPos = new Dictionary<Transform, Vector3>(64);
        private readonly Dictionary<Transform, VisitorBody> bodies = new Dictionary<Transform, VisitorBody>(64);
        private readonly HashSet<Transform> seen = new HashSet<Transform>();
        private readonly List<Transform> stale = new List<Transform>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("Crowd Separation (사람 충돌)");
            DontDestroyOnLoad(go);
            go.AddComponent<CrowdSeparation>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        private void OnDestroy() { if (Instance == this) Instance = null; }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Collect(dt);
            int n = agents.Count;
            if (n < 2) { Remember(); return; }

            for (int it = 0; it < iterations; it++)
            {
                for (int i = 0; i < n; i++)
                {
                    for (int j = i + 1; j < n; j++)
                    {
                        Agent a = agents[i], b = agents[j];
                        if (a.pinned && b.pinned) continue;
                        Vector3 d = a.pos - b.pos; d.y = 0f;
                        float margin = (a.group >= 0 && a.group == b.group) ? groupMargin : personalMargin;
                        float min = a.radius + b.radius + margin;
                        float sq = d.sqrMagnitude;
                        if (sq >= min * min) continue;
                        float dist = Mathf.Sqrt(sq);
                        Vector3 dir = dist > 1e-4f ? d / dist : Tiebreak(i, j);
                        float overlap = min - dist;

                        float wa, wb;   // 각자가 떠맡는 몫
                        if (a.pinned) { wa = 0f; wb = 1f; }
                        else if (b.pinned) { wa = 1f; wb = 0f; }
                        else
                        {
                            float ma = Mobility(a), mb = Mobility(b);
                            wa = ma / (ma + mb); wb = 1f - wa;
                        }
                        a.pos += dir * overlap * wa + Side(a, -dir) * overlap * wa * sidestep;
                        b.pos -= dir * overlap * wb - Side(b, dir) * overlap * wb * sidestep;
                        agents[i] = a; agents[j] = b;
                    }
                }
            }

            float maxStep = maxPushSpeed * dt;
            int obstacleMask = SimLayers.ObstacleMask;
            for (int i = 0; i < n; i++)
            {
                Agent a = agents[i];
                if (a.pinned) continue;
                Vector3 push = a.pos - a.start; push.y = 0f;
                if (push.sqrMagnitude < 1e-10f) continue;
                push = Vector3.ClampMagnitude(push, maxStep);
                push = AvoidWalls(a, push, obstacleMask);
                if (push.sqrMagnitude < 1e-10f) continue;
                a.t.position = a.start + push;
            }
            Remember();
        }

        // ------------------------------------------------------------ 모으기
        private void Collect(float dt)
        {
            agents.Clear();
            seen.Clear();
            foreach (var w in RandomWalker.All)
            {
                if (w == null || !w.isActiveAndEnabled) continue;
                var body = BodyOf(w);
                bool pinned = w.paused || (body != null && body.Reaching) || IsStaying(w);
                Add(w.transform, RadiusOf(w.transform, w.bodyRadius), pinned, -1, dt);
            }
            foreach (var v in ExhibitionVisitorModel.All)
            {
                if (v == null || !v.isActiveAndEnabled) continue;
                // 지금 데스크 차례인 대표는 녹화 클립 손 위치에 맞춰 서 있어야 하므로 고정
                // (로비에서 기다리는 다른 무리 대표도 AtDesk 가 켜져 있으므로 CurrentReceiver 로 좁힘)
                bool receiving = v.AtDesk && v.Crowd != null && v.Crowd.CurrentReceiver == v && !v.HasPamphlet;
                Add(v.transform, RadiusOf(v.transform, 0.25f), receiving, v.GroupId, dt);
            }
        }

        // RandomWalker 의 Stay(혼잡 연출) 만 고정: Approach 는 다가오는 중이라 밀려도 됨
        private static bool IsStaying(RandomWalker w) { return w.ScenarioForced && w.CurrentSpeed <= 0.01f && !w.ApproachArrived && !w.IsScripted; }

        private void Add(Transform t, float radius, bool pinned, int group, float dt)
        {
            if (!seen.Add(t)) return;
            Vector3 p = t.position;
            Vector3 vel = Vector3.zero;
            if (lastPos.TryGetValue(t, out Vector3 last)) { vel = (p - last) / dt; vel.y = 0f; }
            agents.Add(new Agent { t = t, radius = radius, pinned = pinned, group = group, start = p, pos = p, vel = vel });
        }

        private void Remember()
        {
            foreach (var a in agents) lastPos[a.t] = a.t.position;
            if (lastPos.Count > agents.Count + 32)
            {
                stale.Clear();
                foreach (var k in lastPos.Keys) if (k == null || !seen.Contains(k)) stale.Add(k);
                foreach (var k in stale) { lastPos.Remove(k); bodies.Remove(k); }
            }
        }

        private VisitorBody BodyOf(RandomWalker w)
        {
            Transform key = w.transform;
            if (!bodies.TryGetValue(key, out VisitorBody b) || (b == null && !ReferenceEquals(b, null)))
            {
                b = w.GetComponent<VisitorBody>();
                bodies[key] = b;
            }
            return b;
        }

        private static float RadiusOf(Transform t, float fallback)
        {
            var c = t.GetComponent<CapsuleCollider>();
            if (c == null) return fallback;
            Vector3 s = t.lossyScale;
            return c.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z));
        }

        // ------------------------------------------------------------ 규칙
        /// <summary>걷는 사람(1)이 서 있는 사람(0.35)보다 더 많이 비켜 감</summary>
        private static float Mobility(Agent a) { return a.vel.sqrMagnitude > 0.04f ? 1f : 0.35f; }

        /// <summary>걷던 사람이 상대(toOther 쪽)를 진행 방향 옆으로 돌아가게 하는 방향. 정면이면 오른쪽</summary>
        private static Vector3 Side(Agent a, Vector3 toOther)
        {
            if (a.pinned || a.vel.sqrMagnitude < 0.04f) return Vector3.zero;
            Vector3 f = a.vel.normalized;
            if (Vector3.Dot(f, toOther) <= 0.1f) return Vector3.zero;   // 상대가 앞에 있을 때만
            Vector3 right = new Vector3(f.z, 0f, -f.x);
            float s = Vector3.Dot(right, toOther);
            return Mathf.Abs(s) < 0.05f ? right : (s > 0f ? -right : right);
        }

        private static Vector3 Tiebreak(int i, int j)
        {
            float ang = (i * 7 + j * 13) * 0.61803f * Mathf.PI * 2f;
            return new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
        }

        private static Vector3 AvoidWalls(Agent a, Vector3 push, int mask)
        {
            if (mask == 0) return push;
            Vector3 origin = a.start + Vector3.up * 0.6f;
            float r = a.radius * 0.8f;
            float len = push.magnitude;
            if (!Physics.SphereCast(origin, r, push / len, out RaycastHit hit, len, mask, QueryTriggerInteraction.Ignore)) return push;
            Vector3 normal = hit.normal; normal.y = 0f;
            if (normal.sqrMagnitude < 1e-4f) return Vector3.zero;
            Vector3 slide = Vector3.ProjectOnPlane(push, normal.normalized);
            slide.y = 0f;
            float sl = slide.magnitude;
            if (sl < 1e-5f) return Vector3.zero;
            if (Physics.SphereCast(origin, r, slide / sl, out RaycastHit _, sl, mask, QueryTriggerInteraction.Ignore)) return Vector3.zero;
            return slide;
        }

        private void OnDrawGizmos()
        {
            if (!drawGizmos || !Application.isPlaying) return;
            foreach (var a in agents)
            {
                Gizmos.color = a.pinned ? new Color(1f, 0.4f, 0.2f) : new Color(0.2f, 0.9f, 0.5f);
                Gizmos.DrawWireSphere(a.t.position + Vector3.up * 0.05f, a.radius);
            }
        }
    }
}

// DCS 판 ExhibitionCrowd (원본: Reachy2_Exhibition cs17, Assets/ExhibitionLayout/ExhibitionCrowd.cs)
//   Reachy 팀 규칙 그대로
//     - 1~7명 무리가 5~16 s 간격으로 도착, 여러 무리 동시 입장 가능
//     - 실내 정원 30명 (예약 포함). 무리 전체를 한 번에 예약한 뒤에만 문을 넘는다. 넘치면 밖에서 대기 (최대 3무리)
//     - 데스크는 도착 순서대로 한 무리씩. 대표 1명이 팜플렛을 받고, 일행은 대표 뒤에 모여 있다가 함께 이동
//     - 실패하면 2 s 마다 다시 시도 (실패를 성공으로 세지 않음)
//   바뀐 점 (ARI 전시장에 맞춤)
//     - 동선: 건물 밖 줄 → 왼쪽 입구 → 로비 대기 → Reachy 데스크 → 라운지 통로 → Main 전시장 (ReachyStation 에서 조정)
//     - 원본은 무리 번호가 커질수록 밖에서 점점 멀리(무리당 3 m) 생겼음 → 빈 줄 자리(최대 3)에 생기게
//     - Main 전시장에서 머무를 자리: 벽·작품·다른 무리와 겹치지 않고 입구에서 곧게 갈 수 있는 곳을 Play 중에 고름
//     - (2026-11-30) 사람끼리 통과 → CrowdSeparation 이 겹침을 풀고, 막힌 웨이포인트·자리는 잠시 뒤 지나감
using System.Collections;
using System.Collections.Generic;
using Reachy2Controller;
using UnityEngine;

namespace ReachyExhibition
{
    [DefaultExecutionOrder(-500)]
    public sealed class ExhibitionCrowd : MonoBehaviour
    {
        public readonly List<ExhibitionVisitorModel> Visitors = new List<ExhibitionVisitorModel>();
        private sealed class Group
        {
            public int id, slot = -1;
            public readonly List<ExhibitionVisitorModel> members = new List<ExhibitionVisitorModel>();
            public bool moving, finished, admitted, served;
            public readonly List<Vector3> offsets = new List<Vector3>();
            public Vector3 anchor;
        }
        private readonly List<Group> groups = new List<Group>();
        private readonly Queue<Group> serviceQueue = new Queue<Group>();
        private readonly List<Vector3> usedSpots = new List<Vector3>();
        private ReachyStation station;
        private Reachy2PamphletHandoverTest handover;
        private int nextId, serviceGroup;
        private int admittedPeople;
        public int ReservedCount => admittedPeople;
        public int Capacity => station != null ? station.roomCapacity : 30;
        public int GroupCount => groups.Count;
        public int CurrentGroupNumber => serviceGroup + 1;
        public int WaitingOutside => groups.FindAll(g => !g.admitted).Count;
        public int InsideCount => Visitors.FindAll(v => v != null && v.transform.position.z > 0.2f).Count;
        public int Received => Visitors.FindAll(v => v != null && v.HasPamphlet).Count;
        /// <summary>지금 데스크 차례인 무리의 대표 (없으면 마지막 대표)</summary>
        public ExhibitionVisitorModel CurrentReceiver { get; private set; }

        private void Awake()
        {
            station = ReachyStation.Active != null ? ReachyStation.Active : FindAnyObjectByType<ReachyStation>();
            handover = station != null && station.handover != null ? station.handover : FindAnyObjectByType<Reachy2PamphletHandoverTest>();
            if (handover != null && handover.GetComponent<ReachyHandoverReplay>() == null)
                handover.gameObject.AddComponent<ReachyHandoverReplay>();
            if (station == null || handover == null) { Debug.LogWarning("[Crowd] ReachyStation / handover 가 없습니다. 메뉴 DCS ▸ Reachy ▸ 씬에 배치 를 실행하세요."); enabled = false; return; }
            if (station.autoStartCrowd) SpawnBatch();
        }

        private IEnumerator Start()
        {
            if (station == null || !station.autoStartCrowd) yield break;
            while (true)
            {
                yield return new WaitForSeconds(Random.Range(station.arrivalInterval.x, station.arrivalInterval.y));
                // Keep a bounded number of whole groups outside when the room is full.
                if (WaitingOutside >= station.maxWaitingOutside) continue;
                SpawnBatch();
            }
        }

        private int FreeSlot()
        {
            for (int s = 0; s < 8; s++)
                if (!groups.Exists(g => !g.admitted && g.slot == s)) return s;
            return 0;
        }

        private void SpawnBatch()
        {
            int count = Random.Range(1, station.maximumBatch + 1);
            var group = new Group { id = groups.Count, slot = FreeSlot() };
            groups.Add(group);
            Vector3 slotFront = station.QueueSlot(group.slot);
            Quaternion faceDoor = Quaternion.LookRotation(NavFlat(station.doorOutside - slotFront), Vector3.up);
            for (int i = 0; i < count; i++)
            {
                var root = new GameObject("Reachy_Visitor_" + nextId.ToString("D2") + " (무리 " + (group.id + 1) + ")");
                root.transform.SetParent(transform, false);
                var capsule = root.AddComponent<CapsuleCollider>();
                capsule.radius = 0.25f; capsule.height = 1.75f; capsule.center = Vector3.up * 0.875f;
                var actor = root.AddComponent<ExhibitionVisitorModel>();
                // 줄: 3명씩 한 줄, 뒤로 0.9 m (원본: x ±0.7, z +0.9)
                actor.transform.SetPositionAndRotation(slotFront + new Vector3((i % 3 - 1) * 0.7f, 0f, -(i / 3) * 0.9f), faceDoor);
                actor.GroupId = group.id;
                actor.ConfigureCrowd(this, nextId++, handover);
                Visitors.Add(actor);
                group.members.Add(actor);
                // 일행 자리: 원본 맵에서 대표 "뒤" (데스크 반대쪽) 0.9~2.8 m → Reachy 방향에 맞춰 돌림
                Vector2 scatter = Random.insideUnitCircle * 0.9f;
                Vector3 offset = new Vector3(scatter.x, 0, 0.9f + i * 0.25f + scatter.y * 0.5f);
                for (int attempt = 0; attempt < 20 && group.offsets.Exists(p => Vector3.Distance(p, station.Dir(offset)) < 0.6f); attempt++)
                    offset = new Vector3(Random.Range(-1.4f, 1.4f), 0, Random.Range(0.9f, 2.8f));
                group.offsets.Add(i == 0 ? Vector3.zero : station.Dir(offset));
            }
            Debug.Log($"[Crowd] Group {group.id}: {count} arrived (줄 {group.slot + 1}); reservations={ReservedCount}/{Capacity}");
        }

        internal IEnumerator Visit(ExhibitionVisitorModel actor)
        {
            var group = groups[actor.GroupId];
            var leader = group.members[0];
            int slot = group.members.IndexOf(actor);
            if (slot != 0)
            {
                float closest = float.MaxValue, stuckSince = Time.time;
                while (leader != null)
                {
                    if (group.moving || group.finished)
                    {
                        Vector3 goal = leader.transform.position + group.offsets[slot];
                        if (group.finished) goal = group.anchor + group.offsets[slot];
                        actor.FollowGroup(goal);
                        // 대표가 기다리거나 데스크에 있는 동안 일행도 데스크 쪽을 본다
                        if (!group.served && Vector3.Distance(actor.transform.position, goal) < 0.25f) actor.Face(station.Dir(Vector3.back));
                    }
                    float toSpot = group.finished ? Vector3.Distance(actor.transform.position, group.anchor + group.offsets[slot]) : float.MaxValue;
                    if (toSpot < closest - 0.05f) { closest = toSpot; stuckSince = Time.time; }
                    // DCS: 자리를 다른 사람이 차지하고 있으면(CrowdSeparation 이 밀어냄) 1 m 안에서 3 s 머문 뒤 거기 섬
                    if (group.finished && (toSpot < 0.3f || (toSpot < 1.0f && Time.time - stuckSince > 3f)))
                    {
                        actor.FollowGroup(actor.transform.position);
                        actor.Face(group.anchor - station.toMainRoute[station.toMainRoute.Length - 1]);
                        yield break;
                    }
                    yield return null;
                }
                yield break;
            }

            yield return new WaitUntil(() => group.members.TrueForAll(v => v.DatasetReady));
            while (admittedPeople + group.members.Count > Capacity) yield return null;
            // Reserve the entire group atomically, before any member crosses the door.
            admittedPeople += group.members.Count;
            group.admitted = true;
            serviceQueue.Enqueue(group);
            group.moving = true;
            Debug.Log($"[Crowd] Admitted group {group.id}: {group.members.Count}, reserved={admittedPeople}/{Capacity}");

            yield return DepartGroup(leader, station.doorOutside, station.doorInside, station.WaitSpot(group.id));
            leader.FaceDesk();
            while (serviceQueue.Count == 0 || serviceQueue.Peek() != group) yield return null;
            CurrentReceiver = leader;
            yield return DepartGroup(leader, station.DeskApproach, station.DeskSpot);
            leader.FaceDesk();
            // Companions gather as a group while its representative receives a sheet.
            float gatherUntil = Time.time + 20f;
            while (Time.time < gatherUntil && !group.members.TrueForAll(v => v == leader || Vector3.Distance(v.transform.position, leader.transform.position) < 3.5f)) yield return null;
            while (handover.IsAutomaticHandoverRunning) yield return null;
            handover.PrepareCrowdReceiver(leader);
            if (!handover.BeginAutomaticHandover(leader)) Debug.LogWarning("[Crowd] Group could not start handover — 2 s 뒤 다시");
            Debug.Log($"[Crowd] Group {group.id} gathered at desk ({group.members.Count} people)");
            while (!leader.HasPamphlet)
            {
                yield return new WaitForSeconds(2f);
                if (!handover.IsAutomaticHandoverRunning && !leader.HasPamphlet)
                {
                    handover.PrepareCrowdReceiver(leader);
                    handover.BeginAutomaticHandover(leader);
                }
            }
            yield return new WaitForSeconds(0.65f);
            while (handover.IsAutomaticHandoverRunning) yield return null;
            handover.RefillCrowdStack();
            leader.LeaveDesk();
            group.served = true;
            yield return DepartGroup(leader, station.DeskLeave);
            serviceGroup++;
            serviceQueue.Dequeue();
            yield return DepartGroup(leader, station.toMainRoute);
            group.anchor = PickMainSpot(station.toMainRoute[station.toMainRoute.Length - 1]);
            yield return DepartGroup(leader, group.anchor);
            leader.Face(group.anchor - station.toMainRoute[station.toMainRoute.Length - 1]);
            group.finished = true;
            Debug.Log($"[Crowd] Group {group.id} entered the main exhibition together after its representative received a pamphlet");
        }

        private IEnumerator DepartGroup(ExhibitionVisitorModel leader, params Vector3[] route)
        {
            // Retrace the cleared lane: crowd movement follows the planned waypoints directly (원본과 같음).
            // DCS: CrowdSeparation 이 다른 사람과 겹치지 않게 밀어 주므로, 그 점을 누가 차지하고 있으면 정확히 못 닿을 수 있음
            //      → 1 m 안까지 와서 2.5 s 동안 더 가까워지지 않으면 그 점은 지난 것으로 봄
            foreach (Vector3 point in route)
            {
                float best = float.MaxValue, stuckSince = Time.time;
                while (true)
                {
                    float d = Vector3.Distance(leader.transform.position, point);
                    if (d <= 0.18f) break;
                    if (d < best - 0.05f) { best = d; stuckSince = Time.time; }
                    else if (d < 1.0f && Time.time - stuckSince > 2.5f) break;
                    leader.FollowGroup(point);
                    yield return null;
                }
            }
            leader.FollowGroup(leader.transform.position);
        }

        // ------------------------------------------------------------ Main 전시장 머무를 자리
        private static readonly Collider[] overlap = new Collider[32];
        private static readonly RaycastHit[] sweep = new RaycastHit[32];

        private Vector3 PickMainSpot(Vector3 entry)
        {
            Rect r = station.mainArea;
            for (int attempt = 0; attempt < 120; attempt++)
            {
                var p = new Vector3(Random.Range(r.xMin, r.xMax), 0f, Random.Range(r.yMin, r.yMax));
                if (usedSpots.Exists(u => Vector3.Distance(u, p) < 3.0f)) continue;
                if (!Clear(p, 1.2f)) continue;              // 일행이 둘러설 여유
                if (!PathClear(entry, p)) continue;
                usedSpots.Add(p);
                return p;
            }
            Vector3 fallback = entry + new Vector3(2.5f + usedSpots.Count * 0.8f, 0f, 0f);
            usedSpots.Add(fallback);
            return fallback;
        }

        private static bool Ignorable(Collider c)
        {
            return c.isTrigger || c.attachedRigidbody != null || c.attachedArticulationBody != null || c.GetComponentInParent<ExhibitionVisitorModel>() != null;
        }

        private static bool Clear(Vector3 p, float radius)
        {
            int n = Physics.OverlapCapsuleNonAlloc(p + Vector3.up * (0.35f + radius), p + Vector3.up * 1.7f, radius, overlap, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (!Ignorable(overlap[i])) return false;
            return true;
        }

        private static bool PathClear(Vector3 a, Vector3 b)
        {
            Vector3 d = b - a; d.y = 0f;
            float len = d.magnitude;
            if (len < 0.01f) return true;
            int n = Physics.CapsuleCastNonAlloc(a + Vector3.up * 0.75f, a + Vector3.up * 1.6f, 0.4f, d / len, sweep, len, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (!Ignorable(sweep[i].collider)) return false;
            return true;
        }

        private static Vector3 NavFlat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }
    }
}

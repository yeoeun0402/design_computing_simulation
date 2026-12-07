// DCS 판 ExhibitionCrowd (원본: Reachy2_Exhibition cs17, Assets/ExhibitionLayout/ExhibitionCrowd.cs)
//   Reachy 팀 규칙 그대로
//     - 1~7명 무리가 5~16 s 간격으로 도착, 여러 무리 동시 입장 가능
//     - 실내 정원 30명 (예약 포함). 무리 전체를 한 번에 예약한 뒤에만 문을 넘는다. 넘치면 밖에서 대기 (최대 3무리)
//     - 데스크는 도착 순서대로 한 무리씩. 대표 1명이 팜플렛을 받고, 일행은 대표 뒤에 모여 있다가 함께 이동
//     - 실패하면 2 s 마다 다시 시도 (실패를 성공으로 세지 않음)
//   바뀐 점 (ARI 전시장에 맞춤)
//     - 동선: 건물 밖 줄 → 왼쪽 입구 → 로비 대기 → Reachy 데스크 → 라운지 통로 → Main 전시장 (ReachyStation 에서 조정)
//     - 원본은 무리 번호가 커질수록 밖에서 점점 멀리(무리당 3 m) 생겼음 → 빈 줄 자리(최대 3)에 생기게
//     - 인포에서 Main 전시장 경계를 넘으면 관람객마다 퇴장시키고 예약 자리를 반환
//     - (2026-11-30) 사람끼리 통과 → CrowdSeparation 이 겹침을 풀고, 막힌 웨이포인트·자리는 잠시 뒤 지나감
using ARILab;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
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
            public int id, slot = -1, remaining;
            public readonly List<ExhibitionVisitorModel> members = new List<ExhibitionVisitorModel>();
            public bool admitted, served, crossing;
            public readonly List<Vector3> offsets = new List<Vector3>();
            public Vector3 entryTarget;
        }
        private readonly Dictionary<int, Group> groups = new Dictionary<int, Group>();
        private readonly Queue<Group> serviceQueue = new Queue<Group>();
        private ReachyStation station;
        private Reachy2PamphletHandoverTest handover;
        private int nextId, nextGroupId, serviceGroup;
        private int admittedPeople, pamphletsTakenByDepartedVisitors;
        private float nextArrivalTime;
        public bool ArrivalsRunning { get; private set; }
        public int ReservedCount => admittedPeople;
        public int Capacity => station != null ? station.roomCapacity : 30;
        public int GroupCount => nextGroupId;
        public int CurrentGroupNumber => serviceGroup + 1;
        public int WaitingOutside => groups.Values.Count(g => !g.admitted);
        public int InsideCount => Visitors.FindAll(v => v != null && v.transform.position.z > 0.2f).Count;
        public int Received => pamphletsTakenByDepartedVisitors + Visitors.Count(v => v != null && v.HasPamphlet);
        /// <summary>지금 데스크 차례인 무리의 대표 (없으면 마지막 대표)</summary>
        public ExhibitionVisitorModel CurrentReceiver { get; private set; }

        private void Awake()
        {
            station = ReachyStation.Active != null ? ReachyStation.Active : FindAnyObjectByType<ReachyStation>();
            handover = station != null && station.handover != null ? station.handover : FindAnyObjectByType<Reachy2PamphletHandoverTest>();
            if (handover != null && handover.GetComponent<ReachyHandoverReplay>() == null)
                handover.gameObject.AddComponent<ReachyHandoverReplay>();
            if (station == null || handover == null) { Debug.LogWarning("[Crowd] ReachyStation / handover 가 없습니다. 메뉴 DCS ▸ Reachy ▸ 씬에 배치 를 실행하세요."); enabled = false; return; }
            SetArrivalsRunning(station.autoStartCrowd);
            if (ArrivalsRunning) SpawnBatch();
        }

        private void Update()
        {
            if (InputCompat.Down(KeyCode.U)) SetArrivalsRunning(false);
            else if (InputCompat.Down(KeyCode.Y)) SetArrivalsRunning(true);

            if (!ArrivalsRunning || Time.time < nextArrivalTime) return;
            ScheduleArrival();
            if (WaitingOutside < station.maxWaitingOutside) SpawnBatch();
        }

        private void SetArrivalsRunning(bool running)
        {
            if (ArrivalsRunning == running) return;
            ArrivalsRunning = running;
            if (running) ScheduleArrival();
        }

        private void ScheduleArrival() =>
            nextArrivalTime = Time.time + Random.Range(station.arrivalInterval.x, station.arrivalInterval.y);

        private int FreeSlot()
        {
            for (int s = 0; s < 8; s++)
                if (!groups.Values.Any(g => !g.admitted && g.slot == s)) return s;
            return 0;
        }

        private void SpawnBatch()
        {
            int count = Random.Range(1, station.maximumBatch + 1);
            var group = new Group { id = nextGroupId++, slot = FreeSlot() };
            groups.Add(group.id, group);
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
                while (!group.crossing)
                {
                    if (group.served && TryExitAtBoundary(actor, group)) yield break;
                    if (group.admitted)
                    {
                        Vector3 goal = leader.transform.position + group.offsets[slot];
                        actor.FollowGroup(goal);
                        // 대표가 기다리거나 데스크에 있는 동안 일행도 데스크 쪽을 본다
                        if (!group.served && Vector3.Distance(actor.transform.position, goal) < 0.25f) actor.Face(station.Dir(Vector3.back));
                        if (group.served && TryExitAtBoundary(actor, group)) yield break;
                    }
                    yield return null;
                }
                yield return ExitThroughMain(actor, group, slot);
                yield break;
            }

            yield return new WaitUntil(() => group.members.TrueForAll(v => v.DatasetReady));
            while (!ArrivalsRunning || admittedPeople + group.members.Count > Capacity) yield return null;
            // Reserve the entire group atomically, before any member crosses the door.
            group.remaining = group.members.Count;
            admittedPeople += group.remaining;
            group.admitted = true;
            serviceQueue.Enqueue(group);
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
            yield return ApproachMain(leader, group);
            yield return ExitThroughMain(leader, group, slot);
        }

        private IEnumerator ApproachMain(ExhibitionVisitorModel leader, Group group)
        {
            // Keep the party together until the final leg, then let each person cross independently.
            Vector3 entry = leader.transform.position;
            foreach (Vector3 point in station.toMainRoute)
            {
                entry = point;
                if (entry.x >= ExhibitionLayout.Split) break;
                yield return DepartGroup(leader, point);
                if (IsAcrossMainBoundary(leader.transform.position)) break;
            }
            entry.x = Mathf.Max(entry.x, ExhibitionLayout.Split + 0.6f);
            group.entryTarget = entry;
            group.crossing = true;
        }

        private IEnumerator ExitThroughMain(ExhibitionVisitorModel actor, Group group, int slot)
        {
            Vector3 target = group.entryTarget;
            target.z = Mathf.Clamp(target.z + group.offsets[slot].x * 0.4f, 0.5f, ExhibitionLayout.StationSouth - 0.5f);
            while (!TryExitAtBoundary(actor, group))
            {
                actor.FollowGroup(target);
                if (TryExitAtBoundary(actor, group)) yield break;
                yield return null;
            }
        }

        private static bool IsAcrossMainBoundary(Vector3 position) =>
            position.x >= ExhibitionLayout.Split && position.z >= 0f && position.z < ExhibitionLayout.StationSouth;

        private bool TryExitAtBoundary(ExhibitionVisitorModel actor, Group group)
        {
            if (!IsAcrossMainBoundary(actor.transform.position)) return false;
            if (!Visitors.Remove(actor)) return true;

            if (CurrentReceiver == actor) CurrentReceiver = null;
            if (actor.HasPamphlet) pamphletsTakenByDepartedVisitors++;
            admittedPeople--;
            if (--group.remaining == 0) groups.Remove(group.id);
            actor.gameObject.SetActive(false);
            Destroy(actor.gameObject);
            return true;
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

        private static Vector3 NavFlat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.forward; }
    }
}

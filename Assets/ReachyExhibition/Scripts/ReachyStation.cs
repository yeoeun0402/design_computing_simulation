// DCS - ReachyStation: Reachy 2 인포데스크(팜플렛 전달) 스테이션의 기준 좌표와 관람객 동선 (2026-11-26)
//
//   원본: Reachy2_Exhibition_unity_2026-11-18_cs17 (Unity 2022.3) 의 ReachyExhibitionVR 씬.
//   원본 맵에서 Reachy 는 (105.25, 0, 21.4) 에 +z 방향으로 서 있었다. 데스크·팜플렛·관람객 수령 위치는
//   모두 그 자리를 기준으로 만들어졌고, 녹화된 오른팔 동작(PamphletOffer.json)도 그 배치에서 기록됐다.
//   → DCS(ARI 전시장)에서는 이 오브젝트(= Reachy 가 서는 자리와 방향)를 기준으로 원본 좌표를 그대로 옮긴다.
//      Map()  : 원본 맵 좌표 → DCS 월드 좌표       Dir() : 원본 맵 방향 → DCS 월드 방향
//   그래서 데스크 높이·팜플렛 위치·수령 거리 같은 Reachy 팀 설계값은 바뀌지 않는다.
//
//   ARI 전시장 배치 (좌표 x = 서→동, z = 남→북)  — 2026-11-26 수정: 따로 만든 Reachy 데스크 없이 ARI 안내데스크 사용
//     Information 로비의 ARI 안내데스크(InfoDesk_L) 긴 카운터 뒤 가운데에 Reachy 가 서서 남쪽(왼쪽 입구) 을 바라본다.
//     ARI 카운터 상판(0.94 m)은 원본 Reachy 데스크 로봇 쪽 상판(0.68 m)보다 26 cm 높다 → Reachy 를 카운터 뒤 받침(26 cm) 위에 세워
//     로봇 기준 상판 높이·팜플렛 위치를 원본과 같게 맞춘다 (녹화 클립이 그대로 맞음). 이 오브젝트는 바닥 높이 그대로 둔다.
//     카운터 깊이(0.86 m)는 원본 데스크(0.62 m)보다 깊어 Reachy 를 카운터에 0.30 m 까지 붙인다 → 카운터 앞면이 Reachy 에서 1.16 m
//     (원본 1.17 m) 라 관람객 수령 자리(원본 1.45 m)도 그대로 쓴다.
//     ARI 로봇은 로비에 들어오지 않는다 (ExhibitionLayout.RobotForbidden).
//     관람객: 건물 밖 줄 → 왼쪽 입구 → 로비 대기 → 안내데스크에서 팜플렛 → 라운지·서브디스플레이 사이 통로 → Main 전시장
using System.Collections.Generic;
using UnityEngine;

namespace ReachyExhibition
{
    [DefaultExecutionOrder(-600)]
    public sealed class ReachyStation : MonoBehaviour
    {
        public static ReachyStation Active { get; private set; }

        /// <summary>원본 Reachy 맵에서 Reachy 가 서 있던 자리 (방향 = +z)</summary>
        public static readonly Vector3 OriginalReachyPosition = new Vector3(105.25f, 0f, 21.4f);

        [Header("씬 참조 (메뉴 DCS ▸ Reachy ▸ 씬에 배치 가 채움)")]
        public Reachy2Controller.Reachy2PamphletHandoverTest handover;
        public Transform pamphlet;
        [Tooltip("Reachy 가 선 받침 높이 (m) = ARI 카운터 상판 − 원본 로봇 쪽 상판 0.68")] public float riserHeight = 0.26f;
        [Tooltip("관람객 쪽 카운터 상판 높이 (m). 관람객 손(수령 위치)이 이보다 낮아지지 않게 함")] public float counterTop = 0.94f;
        [Tooltip("ARI 관람객이 Reachy 를 피하게 하는 Obstacle 층 상자. Reachy 자신과는 충돌하지 않음")] public Collider blockVolume;

        [Header("관람객 (Reachy 팀 설정값)")]
        [Tooltip("실내 정원 (예약 인원 포함)")] public int roomCapacity = 30;
        [Tooltip("한 무리 최대 인원")] public int maximumBatch = 7;
        [Tooltip("다음 무리가 도착하는 간격 (s)")] public Vector2 arrivalInterval = new Vector2(5f, 16f);
        [Tooltip("밖에서 기다리는 무리 최대 수")] public int maxWaitingOutside = 3;
        [Tooltip("Play 하면 관람객 무리가 자동으로 들어온다")] public bool autoStartCrowd = true;

        [Header("동선 (DCS 월드 좌표, ARI 전시장)")]
        [Tooltip("건물 밖 줄 서는 곳 (무리마다 남쪽으로 queueSpacing 씩)")] public Vector3 queueFront = new Vector3(9.9f, 0f, -2.6f);
        public float queueSpacing = 2.6f;
        [Tooltip("왼쪽 입구 바깥 / 안쪽")] public Vector3 doorOutside = new Vector3(10.5f, 0f, -1.0f);
        public Vector3 doorInside = new Vector3(10.5f, 0f, 1.6f);
        [Tooltip("데스크 차례를 기다리는 곳 (로비, 입구→안내데스크 길과 Main 가는 길 사이)")] public Vector3 waitArea = new Vector3(12.8f, 0f, 5.2f);
        [Tooltip("팜플렛을 받은 뒤 Main 으로 가는 길 (라운지 소파 z≤4.45 와 서브디스플레이 z≥8.9 사이 통로)")]
        public Vector3[] toMainRoute = { new Vector3(16.2f, 0f, 7.9f), new Vector3(26.0f, 0f, 8.1f), new Vector3(28.6f, 0f, 8.1f) };
        [Tooltip("Main 전시장 안에서 무리가 머무를 자리를 고르는 범위 (x, z, 폭, 깊이)")]
        public Rect mainArea = new Rect(29.5f, 2.0f, 34.5f, 29.5f);

        [Header("기록")]
        [Tooltip("Play 마다 Datasets/Reachy/Demonstrations/ 에 JSONL 세션 기록 (원본 Reachy 프로젝트 기능)")]
        public bool recordSessions = true;
        [Tooltip("기록 주기 (Hz). 원본은 30 Hz + 사람 뼈대 전체 — DCS 는 가볍게 10 Hz, 뼈대 제외")]
        public float recordHz = 10f;

        void Awake()
        {
            Active = this;
            var rec = GetComponentInChildren<ReachyDemonstrationRecorder>(true);
            if (rec != null) rec.enabled = recordSessions;
            // Reachy 팔·종이와는 부딪히지 않게 (스테이션 안 모든 콜라이더)
            if (blockVolume != null)
                foreach (var c in GetComponentsInChildren<Collider>(true)) if (c != blockVolume) Physics.IgnoreCollision(blockVolume, c, true);
        }
        void OnDestroy() { if (Active == this) Active = null; }

        // ------------------------------------------------------------ 원본 맵 ↔ DCS 월드
        public Vector3 Map(Vector3 original) { return transform.TransformPoint(original - OriginalReachyPosition); }
        public Vector3 Map(float x, float z) { return Map(new Vector3(x, 0f, z)); }
        public Vector3 Dir(Vector3 originalDirection) { return transform.TransformDirection(originalDirection); }

        /// <summary>데스크 앞 관람객 수령 위치 (원본 105.12, 22.85)와 그 바로 앞 접근점 (원본 105.12, 24.25)</summary>
        public Vector3 DeskSpot { get { return Map(105.12f, 22.85f); } }
        public Vector3 DeskApproach { get { return Map(105.12f, 24.25f); } }
        /// <summary>데스크에서 물러나는 점 (원본 105.12, 26.5 → 데스크 앞 1.4 m 뒤로)</summary>
        public Vector3 DeskLeave { get { return Vector3.Lerp(DeskSpot, Map(105.12f, 26.5f), 0.4f); } }
        /// <summary>관람객이 데스크(Reachy)를 바라보는 방향 (원본 Vector3.back)</summary>
        public Quaternion FacingDesk { get { return Quaternion.LookRotation(Dir(Vector3.back), Vector3.up); } }

        /// <summary>관람객 손이 카운터 위로 오도록 하는 최저 수령 높이</summary>
        public float MinReceiveHeight { get { return counterTop + 0.12f; } }

        public Vector3 QueueSlot(int slot) { return queueFront + Vector3.back * (slot * queueSpacing); }

        /// <summary>대기 구역 안에서 무리마다 조금씩 다른 자리 (원본: 103.5 + id%2*2, 28 + id%4*1.6)</summary>
        public Vector3 WaitSpot(int groupId)
        {
            return waitArea + new Vector3((groupId % 2) * 1.4f - 0.7f, 0f, ((groupId / 2) % 2) * 1.0f - 0.5f);
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.9f);
            var pts = new List<Vector3> { QueueSlot(0), doorOutside, doorInside, waitArea, DeskApproach, DeskSpot, DeskLeave };
            pts.AddRange(toMainRoute);
            for (int i = 0; i + 1 < pts.Count; i++) Gizmos.DrawLine(pts[i] + Vector3.up * 0.05f, pts[i + 1] + Vector3.up * 0.05f);
            foreach (var p in pts) Gizmos.DrawWireSphere(p + Vector3.up * 0.05f, 0.15f);
            Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.6f);
            Vector3 a = new Vector3(mainArea.xMin, 0.05f, mainArea.yMin), b = new Vector3(mainArea.xMax, 0.05f, mainArea.yMax);
            Gizmos.DrawWireCube((a + b) * 0.5f, new Vector3(b.x - a.x, 0.01f, b.z - a.z));
        }
    }
}

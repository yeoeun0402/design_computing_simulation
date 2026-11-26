// ARI Unity Lab - VisitorDetector: 머리 카메라로 관람객 찾기 (사람 인식 모델의 단순화)
//   카메라 시야(가로 hfovDeg) 안에 있고, 카메라에서 관람객까지 직선이 가려지지 않은(가벽 뒤가 아닌)
//   관람객만 "보인다" 고 판단한다. 실제 로봇의 영상 기반 사람 인식 결과(사람 위치 목록)에 해당한다.
//   DocentTour 가 이 결과로 관람객 쪽을 바라보고, 아무도 없으면 둘러보며 기다린다.
using System.Collections.Generic;
using UnityEngine;

namespace ARILab
{
    public class VisitorDetector : MonoBehaviour
    {
        [Tooltip("카메라 가로 시야 deg")]
        public float hfovDeg = 62f;
        [Tooltip("이 거리(m) 안의 관람객만 인식")]
        public float maxDistance = 8f;
        [Tooltip("시선을 가리는지 검사할 레이어 (기본: Obstacle)")]
        public LayerMask mask = ~0;
        public bool drawDebug = true;

        public struct Seen
        {
            public Transform target;
            public float distance;     // 수평 거리 m
            public float bearingRad;   // 카메라 정면 기준, 왼쪽 +
        }

        public readonly List<Seen> Visible = new List<Seen>();
        public int VisibleCount { get { return Visible.Count; } }

        public bool Nearest(out Seen s)
        {
            s = default(Seen);
            float best = float.PositiveInfinity;
            foreach (var v in Visible) if (v.distance < best) { best = v.distance; s = v; }
            return best < float.PositiveInfinity;
        }

        void Update()
        {
            Visible.Clear();
            foreach (var w in RandomWalker.All) if (w != null) Check(w.transform);
        }

        void Check(Transform t)
        {
            Vector3 o = transform.position;
            Vector3 v = t.position - o;
            float dist = NavMath.Flat(v).magnitude;
            if (dist > maxDistance || dist < 0.05f) return;
            Vector3 f = NavMath.Flat(transform.forward);
            if (f.sqrMagnitude < 1e-8f) return;
            float bearingDeg = -Vector3.SignedAngle(f, NavMath.Flat(v), Vector3.up);
            if (Mathf.Abs(bearingDeg) > hfovDeg * 0.5f) return;
            RaycastHit h;
            if (Physics.Raycast(o, v.normalized, out h, v.magnitude + 0.5f, mask, QueryTriggerInteraction.Ignore))
            {
                if (h.transform != t && !h.transform.IsChildOf(t)) return;   // 다른 것에 가려짐
            }
            Visible.Add(new Seen { target = t, distance = dist, bearingRad = bearingDeg * Mathf.Deg2Rad });
        }

        void OnDrawGizmos()
        {
            if (!drawDebug || !Application.isPlaying) return;
            Gizmos.color = new Color(0.2f, 1f, 0.6f, 0.9f);
            foreach (var s in Visible) if (s.target != null) Gizmos.DrawLine(transform.position, s.target.position);
            Gizmos.color = new Color(1f, 1f, 0.3f, 0.4f);
            float hh = hfovDeg * 0.5f;
            Vector3 f = NavMath.Flat(transform.forward).normalized;
            Gizmos.DrawLine(transform.position, transform.position + Quaternion.AngleAxis(-hh, Vector3.up) * f * maxDistance);
            Gizmos.DrawLine(transform.position, transform.position + Quaternion.AngleAxis(hh, Vector3.up) * f * maxDistance);
        }
    }
}

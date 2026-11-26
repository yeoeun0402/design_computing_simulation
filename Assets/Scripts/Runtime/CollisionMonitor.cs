// ARI Unity Lab - CollisionMonitor: 로봇이 장애물/사람과 부딪힌 횟수 기록 (과제 4, 6 평가용). 로봇의 Trigger 콜라이더로 감지.
using UnityEngine;

namespace ARILab
{
    public class CollisionMonitor : MonoBehaviour
    {
        [Tooltip("충돌로 셀 레이어 (기본: Obstacle)")]
        public LayerMask countMask = ~0;
        public int CollisionCount { get; private set; }
        public string LastHit { get; private set; }
        public int Touching { get; private set; }

        bool Counts(Collider other)
        {
            return ((1 << other.gameObject.layer) & countMask.value) != 0;
        }

        void OnTriggerEnter(Collider other)
        {
            if (!Counts(other)) return;
            CollisionCount++;
            Touching++;
            LastHit = other.name;
            Debug.LogWarning("[Collision] ARI 가 '" + other.name + "' 과(와) 충돌! 누적 " + CollisionCount + "회");
        }

        void OnTriggerExit(Collider other)
        {
            if (!Counts(other)) return;
            Touching = Mathf.Max(0, Touching - 1);
        }

        public void ResetCount() { CollisionCount = 0; }
    }
}

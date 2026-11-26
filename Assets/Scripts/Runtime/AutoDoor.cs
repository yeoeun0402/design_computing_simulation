// ARI Unity Lab - AutoDoor: 로봇이 다가오면 열리고 멀어지면 닫히는 문 (2026-11-16 전시장 디자인)
//   Robot Station ↔ Storage 롤업 셔터, Storage → Main 슬라이딩 도어에 쓴다.
//   panel 을 closed ↔ open 로컬 위치 사이로 움직이기만 한다. 콜라이더가 없어 LiDAR · 카메라 판정 · 경로 계획(GridPlanner)에는
//   영향이 없다 (문 자리는 언제나 "열린 통로" 로 계산되고, 로봇이 sensorRadius 안에 들어오면 화면에서도 열린다).
//   Play 전(편집 중)에는 열린 모습 그대로 보인다. Play 를 누르면 그때 로봇 위치에 맞춰 바로 열림/닫힘으로 시작한다.
using UnityEngine;

namespace ARILab
{
    public class AutoDoor : MonoBehaviour
    {
        [Tooltip("움직이는 문짝 (셔터 커튼 / 슬라이딩 패널)")]
        public Transform panel;
        public Vector3 closedLocalPosition;
        public Vector3 openLocalPosition;
        [Tooltip("감지 중심 (월드, 문 가운데)")]
        public Vector3 sensorCenter;
        [Tooltip("로봇이 이 거리(m, 수평) 안에 있으면 연다")]
        public float sensorRadius = 5f;
        [Tooltip("문짝 이동 속도 m/s (시뮬레이션 시간 기준)")]
        public float speed = 1.0f;

        [Range(0f, 1f)] public float openAmount = 1f;
        public bool IsOpen { get { return openAmount > 0.99f; } }

        void Start()
        {
            openAmount = RobotNear() ? 1f : 0f;
            Apply();
        }

        void Update()
        {
            if (panel == null) return;
            float target = RobotNear() ? 1f : 0f;
            float len = Vector3.Distance(closedLocalPosition, openLocalPosition);
            float step = len > 1e-3f ? speed * Time.deltaTime / len : 1f;
            openAmount = Mathf.MoveTowards(openAmount, target, step);
            Apply();
        }

        void Apply()
        {
            if (panel == null) return;
            float s = openAmount * openAmount * (3f - 2f * openAmount);
            panel.localPosition = Vector3.Lerp(closedLocalPosition, openLocalPosition, s);
        }

        bool RobotNear()
        {
            foreach (var d in DiffDriveController.All)
            {
                if (d == null || !d.isActiveAndEnabled) continue;
                Vector3 v = d.transform.position - sensorCenter;
                v.y = 0f;
                if (v.magnitude < sensorRadius) return true;
            }
            return false;
        }

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.8f, 0.1f, 0.8f);
            Gizmos.DrawWireSphere(sensorCenter, sensorRadius);
        }
    }
}

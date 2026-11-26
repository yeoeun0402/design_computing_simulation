// ARI Unity Lab - ARIArmSwing: 이동 속도에 맞춰 ARI 팔(arm_*_1_link)을 흔드는 연출
using UnityEngine;

namespace ARILab
{
    public class ARIArmSwing : MonoBehaviour
    {
        public string leftArmLink = "arm_left_1_link";
        public string rightArmLink = "arm_right_1_link";
        [Tooltip("최대 스윙 각도 deg")]
        public float amplitude = 15f;
        [Tooltip("1 m 이동당 스윙 주기 수")]
        public float cyclesPerMeter = 0.8f;

        DiffDriveController drive;
        ARIArmGesture gesture;
        Transform left, right;
        Quaternion leftInit, rightInit;
        Vector3 leftAxis, rightAxis;
        float phase;

        void Start()
        {
            drive = GetComponent<DiffDriveController>();
            gesture = GetComponent<ARIArmGesture>();
            left = NavMath.FindDeep(transform, leftArmLink);
            right = NavMath.FindDeep(transform, rightArmLink);
            if (left != null) { leftInit = left.localRotation; leftAxis = left.parent.InverseTransformDirection(transform.right); }
            if (right != null) { rightInit = right.localRotation; rightAxis = right.parent.InverseTransformDirection(transform.right); }
        }

        void LateUpdate()
        {
            if (drive == null) return;
            if (gesture != null && gesture.Busy) { phase = 0f; return; }   // 가리키는 중에는 흔들지 않음
            float v = drive.CurrentLinear;
            phase += v * cyclesPerMeter * 2f * Mathf.PI * Time.deltaTime;
            float gain = Mathf.Clamp01(Mathf.Abs(v) / Mathf.Max(0.01f, drive.maxLinearSpeed));
            float a = amplitude * gain * Mathf.Sin(phase);
            if (left != null) left.localRotation = Quaternion.AngleAxis(a, leftAxis) * leftInit;
            if (right != null) right.localRotation = Quaternion.AngleAxis(-a, rightAxis) * rightInit;
        }
    }
}

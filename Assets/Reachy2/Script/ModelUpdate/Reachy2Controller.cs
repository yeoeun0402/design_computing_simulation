using System.Collections.Generic;
using UnityEngine;

namespace Reachy2Controller
{
    [System.Serializable]
    public class Motor
    {
        public string name;
        public int uid;
        public GameObject gameObject;
        public float targetPosition;
        public float presentPosition;
    }

    public class Reachy2Controller : MonoBehaviour
    {
        public Motor[] motors;
        private Dictionary<string, Motor> name2motor;

        UnityEngine.Quaternion baseHeadRot;
        UnityEngine.Quaternion targetHeadRot;

        [SerializeField]
        private GameObject l_arm;
        [SerializeField]
        private GameObject r_arm;
        [SerializeField]
        private GameObject head;
        [SerializeField]
        private GameObject mobile_base;

        public GameObject LeftArm { get => this.l_arm; private set => this.l_arm = value; }
        public GameObject RightArm { get => this.r_arm; private set => this.r_arm = value; }
        public GameObject Head { get => this.head; private set => this.head = value; }
        public GameObject MobileBase { get => this.mobile_base; private set => this.mobile_base = value; }

        [Header("Reachy 2 dimensions")]
        [SerializeField] private float targetRobotHeightMeters = 1.66f;
        [SerializeField] private float targetHandTipHeightMeters = 1.20f;

        void Awake()
        {
            name2motor = new Dictionary<string, Motor>();

            for (int i = 0; i < motors.Length; i++)
            {
                Motor m = motors[i];
                m.uid = i;
                name2motor[m.name] = m;
            }

            ApplyConfiguredDimensions();
        }

        private void ApplyConfiguredDimensions()
        {
            var renderers = GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;

            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            if (bounds.size.y > 0.0001f)
                transform.localScale *= targetRobotHeightMeters / bounds.size.y;

            Transform rightHand = FindChild("AmazingHand_Right");
            Transform leftHand = FindChild("AmazingHand_Left");
            float averageHandHeight = 0f;
            int handCount = 0;
            if (rightHand != null) { averageHandHeight += GetHandBottom(rightHand); handCount++; }
            if (leftHand != null) { averageHandHeight += GetHandBottom(leftHand); handCount++; }
            if (handCount == 0) return;

            float delta = targetHandTipHeightMeters - averageHandHeight / handCount;
            if (r_arm != null) r_arm.transform.position += Vector3.up * delta;
            if (l_arm != null) l_arm.transform.position += Vector3.up * delta;
        }

        private Transform FindChild(string childName)
        {
            foreach (var child in GetComponentsInChildren<Transform>(true))
                if (child.name == childName) return child;
            return null;
        }

        private float GetHandBottom(Transform hand)
        {
            var handRenderers = hand.GetComponentsInChildren<Renderer>(true);
            if (handRenderers.Length == 0) return hand.position.y;
            float bottom = handRenderers[0].bounds.min.y;
            for (int i = 1; i < handRenderers.Length; i++)
                bottom = Mathf.Min(bottom, handRenderers[i].bounds.min.y);
            return bottom;
        }

        void Update()
        {
            for (int i = 0; i < motors.Length; i++)
            {
                Motor m = motors[i];

                JointController joint = m.gameObject.GetComponent<JointController>();
                joint.RotateTo(m.targetPosition);

                m.presentPosition = joint.GetPresentPosition();
            }
        }

        void SetMotorTargetPosition(string motorName, float targetPosition)
        {
            // Unity can reload scripts during a Play session without calling Awake again.
            if (name2motor == null)
            {
                name2motor = new Dictionary<string, Motor>();
                foreach (var item in motors) if (item != null) name2motor[item.name] = item;
            }
            Motor motor = null;
            if (motorName.EndsWith("hand"))
            {
                float open_gripper = -135;
                float closed_gripper = 3;
                float low_range = -30;
                float high_range = 32;

                targetPosition = low_range + ((high_range - low_range) / (closed_gripper - open_gripper)) * (-targetPosition - open_gripper);

                string mimicName = motorName + "_mimic";
                string distalName = motorName + "_distal";
                string distalMimicName = distalName + "_mimic";
                SetMotorTargetPosition(mimicName, targetPosition);
                SetMotorTargetPosition(distalName, -targetPosition);
                SetMotorTargetPosition(distalMimicName, -targetPosition);
            }
            if (name2motor.TryGetValue(motorName, out motor))
            {
                motor.targetPosition = targetPosition;
            }
        }

        public void HandleCommand(Dictionary<string, float> commands)
        {
            foreach (KeyValuePair<string, float> kvp in commands)
            {
                string motorName;
                motorName = kvp.Key;
                SetMotorTargetPosition(motorName, kvp.Value);
            }
        }
    }
}

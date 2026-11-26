using UnityEngine;

namespace Reachy2Controller
{
    public class JointController : MonoBehaviour
    {
        private float targetPosition;
        private bool changed;
        private ArticulationBody articulation;

        void Start()
        {
            EnsureInitialized();
        }

        private void EnsureInitialized()
        {
            if (articulation == null)
                articulation = GetComponent<ArticulationBody>();
        }

        void FixedUpdate()
        {
            EnsureInitialized();
            if (articulation == null) return;

            if (changed)
            {
                var drive = articulation.xDrive;
                drive.target = targetPosition;
                articulation.xDrive = drive;

                changed = false;
            }
        }

        public void RotateTo(float newTargetPosition)
        {
            targetPosition = newTargetPosition;
            changed = true;
        }

        public float GetPresentPosition()
        {
            EnsureInitialized();
            if (articulation == null || articulation.jointPosition.dofCount == 0)
                return 0f;

            return Mathf.Rad2Deg * articulation.jointPosition[0];
        }
    }
}

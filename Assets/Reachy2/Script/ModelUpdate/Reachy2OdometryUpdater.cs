using System.Collections.Generic;
using UnityEngine;

namespace Reachy2Package
{
    public class Reachy2OdometryUpdater : MonoBehaviour
    {
        [SerializeField]
        private Reachy2DataManager dataManager;

        [Tooltip("Robot that will be updated")]
        [SerializeField]
        private Transform reachy;
        private Vector3 initialPosition;
        private Quaternion initialRotation;

        private Vector3 translation;
        private Quaternion rotation;

        private Vector3 currentPosition;
        private Quaternion currentRotation;

        private bool needUpdate = false;

        void Start()
        {
            if (reachy != null)
            {
                initialPosition = reachy.position;
                initialRotation = reachy.rotation;

                currentPosition = initialPosition;
                currentRotation = initialRotation;
            }
            if (dataManager == null || dataManager.DataMessageManager == null)
            {
                Debug.LogWarning("Odometry updater disabled: Reachy2DataManager is not assigned (offline simulation mode).");
                return;
            }
            dataManager.DataMessageManager.event_OnOdometryUpdate.AddListener(UpdateLocalisation);
        }

        void Update()
        {
            if (needUpdate)
            {
                needUpdate = false;
                currentPosition = initialPosition + translation;
                currentRotation = rotation * initialRotation;
            }
            if (reachy != null)
            {
                reachy.position = currentPosition;
                reachy.rotation = currentRotation;
            }
        }

        protected void UpdateLocalisation(Vector3 Odometry)
        {
            if (reachy != null)
            {
                Vector3 localTranslation = new Vector3(Odometry[1], 0f, Odometry[0]);
                translation = initialRotation * localTranslation;
                rotation = Quaternion.Euler(0f, Odometry[2], 0f);

                needUpdate = true;                
            }
        }
    }
}

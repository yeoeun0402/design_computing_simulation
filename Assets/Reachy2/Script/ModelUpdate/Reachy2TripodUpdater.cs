using System.Collections.Generic;
using UnityEngine;
using Reachy2Controller;

namespace Reachy2Package
{
    public class Reachy2TripodUpdater : MonoBehaviour
    {
        private float currentHeight;
        private float previousHeight;
        private float torsoHeight;
        private bool needUpdate;
        
        [SerializeField]
        private Reachy2DataManager dataManager;

        [Header("Robot tripod")]
        [Tooltip("Back bar to be visually modified")]
        [SerializeField]
        private Transform back_bar;
        [Tooltip("Right bar to be visually modified")]
        [SerializeField]
        private Transform right_bar;
        [Tooltip("Left bar to be visually modified")]
        [SerializeField]
        private Transform left_bar;

        void Start()
        {
            previousHeight = 0.172f;
            if (back_bar == null || right_bar == null || left_bar == null)
            {
                Debug.LogError("Missing bars in tripod setup!");
                return;
            }

            // The exhibition simulation does not require a live Reachy data
            // stream.  The official prefab can therefore exist without a
            // Reachy2DataManager being assigned.  Do not dereference it in
            // that offline case.
            if (dataManager == null || dataManager.DataMessageManager == null)
            {
                Debug.LogWarning("Tripod updater disabled: Reachy2DataManager is not assigned (offline simulation mode).");
                return;
            }

            dataManager.DataMessageManager.event_OnStateUpdatePresentPositions.AddListener(UpdateHeight);
        }

        void Update()
        {
            if (needUpdate)
            {
                back_bar.localPosition += new Vector3(0, currentHeight - previousHeight, 0);
                right_bar.localPosition -= new Vector3(0, currentHeight - previousHeight, 0);
                left_bar.localPosition -= new Vector3(0, currentHeight - previousHeight, 0);

                float newScale = (0.4f / 0.204f) * currentHeight + 1.6f - 0.376f * (0.4f / 0.204f);
                back_bar.localScale = new Vector3(1, newScale, 1);
                right_bar.localScale = new Vector3(1, newScale, 1);
                left_bar.localScale = new Vector3(1, newScale, 1);

                previousHeight = currentHeight;
            }
        }

        protected void UpdateHeight(Dictionary<string, float> PresentPositions)
        {
            if (PresentPositions == null || !PresentPositions.TryGetValue("tripod", out float height))
            {
                return;
            }
            if (currentHeight != height)
            {
                currentHeight = height;
                needUpdate = true;
            }
        }
    }
}

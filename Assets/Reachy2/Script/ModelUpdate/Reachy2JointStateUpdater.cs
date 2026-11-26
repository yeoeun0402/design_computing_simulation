using System.Collections.Generic;
using UnityEngine;

namespace Reachy2Package
{
    public class Reachy2JointStateUpdater : MonoBehaviour
    {
        [SerializeField]
        private Reachy2DataManager dataManager;

        [Tooltip("Robot that will be updated")]
        [SerializeField]
        private Reachy2Controller.Reachy2Controller reachy;

        void Start()
        {
            if (dataManager == null || dataManager.DataMessageManager == null)
            {
                Debug.LogWarning("Joint state updater disabled: Reachy2DataManager is not assigned (offline simulation mode).");
                return;
            }
            dataManager.DataMessageManager.event_OnStateUpdatePresentPositions.AddListener(UpdateJointsState);
        }

        protected void UpdateJointsState(Dictionary<string, float> PresentPositions)
        {
            if (reachy != null)
            {
                reachy.HandleCommand(PresentPositions);
            }
        }
    }
}

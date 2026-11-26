// DCS 오프라인 판 (2026-11-26)
//   원본 Reachy2-UnityDigitalTwin 의 DataMessageManager 는 gRPC(Reachy 2 core stack)로 실물 로봇 상태를 받는다.
//   DCS 시뮬레이션은 실물 로봇 연결 없이 동작하므로 gRPC 의존성을 빼고, 프리팹이 참조하는 이벤트 두 개만 남겼다.
//   (이 파일의 .meta GUID 는 원본과 같다 → Reachy2.prefab 참조가 그대로 이어짐)
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Reachy2Package
{
    public class DataMessageManager : MonoBehaviour
    {
        public UnityEvent<Dictionary<string, float>> event_OnStateUpdatePresentPositions = new UnityEvent<Dictionary<string, float>>();
        public UnityEvent<Vector3> event_OnOdometryUpdate = new UnityEvent<Vector3>();
    }
}

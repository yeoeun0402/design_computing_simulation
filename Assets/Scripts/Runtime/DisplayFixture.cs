// ARI Unity Lab - DisplayFixture: 전시 다이 / 이동형 가벽 (디자인팀 규격)
//   전시 다이  600 x 600 x 700 mm (1개 / 2개 / 4개 조합)
//   이동형 가벽 1200 x 100 x 2600 mm (다이 2개 + 가벽 조합 가능)
//   오브젝트마다 robotClearance(로봇이 유지할 거리)를 따로 둔다. 올려 둔 작품(exhibit)이 있으면 작품 종류의 값을 따른다.
//   → 자식 "Clearance" (KeepOut 레이어, 보이지 않음) 박스로 경로 계획에 반영. 실제 몸체 콜라이더는 Obstacle 레이어.
using UnityEngine;

namespace ARILab
{
    public class DisplayFixture : MonoBehaviour
    {
        public enum FixtureType { Die, Partition }

        public static readonly Vector3 DieSize = new Vector3(0.6f, 0.7f, 0.6f);
        public static readonly Vector3 PartitionSize = new Vector3(1.2f, 2.6f, 0.1f);

        public FixtureType type = FixtureType.Die;
        [Tooltip("이 다이/가벽에 올린(걸린) 작품. 있으면 작품의 fixtureClearance 를 사용")]
        public Exhibit exhibit;
        [Tooltip("작품 값을 따를지 (끄면 아래 robotClearance 사용)")]
        public bool useExhibitClearance = true;
        [Tooltip("로봇이 이 오브젝트에서 유지할 최소 거리 m (경로 계획용, 0 = 몸체만)")]
        public float robotClearance = 0.3f;

        public Vector3 Size { get { return type == FixtureType.Die ? DieSize : PartitionSize; } }

        public float EffectiveClearance
        {
            get { return (exhibit != null && useExhibitClearance) ? exhibit.fixtureClearance : robotClearance; }
        }

        void Awake() { Refresh(); }

        /// <summary>Clearance 박스 크기 갱신 (Inspector 값 바꾼 뒤 우클릭 → Refresh)</summary>
        [ContextMenu("Refresh Clearance")]
        public void Refresh()
        {
            float c = EffectiveClearance;
            Transform k = transform.Find("Clearance");
            if (c < 0.01f)
            {
                if (k != null) { if (Application.isPlaying) Destroy(k.gameObject); else DestroyImmediate(k.gameObject); }
                return;
            }
            if (k == null)
            {
                k = new GameObject("Clearance").transform;
                k.SetParent(transform, false);
            }
            int layer = SimLayers.KeepOutLayer;
            if (layer >= 0) k.gameObject.layer = layer;
            k.localPosition = Vector3.zero; k.localRotation = Quaternion.identity;
            // 부모(다이·가벽)는 스케일 1, 몸체는 자식 "Body" 가 스케일을 가진다
            k.localScale = Vector3.one;
            var box = k.GetComponent<BoxCollider>();
            if (box == null) box = k.gameObject.AddComponent<BoxCollider>();
            Vector3 s = Size;
            box.size = new Vector3(s.x + 2f * c, Mathf.Min(s.y, 1.2f), s.z + 2f * c);
            box.center = new Vector3(0f, box.size.y * 0.5f, 0f);
        }

        void OnDrawGizmosSelected()
        {
            float c = EffectiveClearance;
            if (c < 0.01f) return;
            Gizmos.color = new Color(1f, 0.4f, 0.2f, 0.8f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Vector3 s = Size;
            Gizmos.DrawWireCube(new Vector3(0f, 0.02f, 0f), new Vector3(s.x + 2f * c, 0.02f, s.z + 2f * c));
        }
    }
}

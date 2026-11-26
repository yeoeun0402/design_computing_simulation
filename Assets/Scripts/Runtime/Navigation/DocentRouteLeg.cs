// ARI Unity Lab - DocentRouteLeg: 도슨트 경로 한 구간. Scene 뷰에서 WP 를 옮기면 선도 따라온다
using UnityEngine;

namespace ARILab
{
    /// <summary>Scene 뷰에서 WP 를 옮기면 선도 따라오게</summary>
    [ExecuteAlways]
    public class DocentRouteLeg : MonoBehaviour
    {
        void Update()
        {
            var lr = GetComponent<LineRenderer>();
            if (lr == null) return;
            int n = 0;
            for (int k = 0; k < transform.childCount; k++) if (transform.GetChild(k).GetComponent<MeshRenderer>() != null) n++;
            if (lr.positionCount != n) lr.positionCount = n;
            int j = 0;
            for (int k = 0; k < transform.childCount; k++)
            {
                var c = transform.GetChild(k);
                if (c.GetComponent<MeshRenderer>() == null) continue;
                lr.SetPosition(j++, NavMath.Flat(c.position) + Vector3.up * 0.03f);
            }
        }
    }
}

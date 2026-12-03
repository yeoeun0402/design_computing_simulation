// ARI Unity Lab (DCS) - ChargingGlow: 충전 중 표시등을 천천히 밝아졌다 어두워지게 (2026-12-01, 창고·설치 로봇 전시)
using UnityEngine;

namespace ARILab
{
    [RequireComponent(typeof(Renderer))]
    public class ChargingGlow : MonoBehaviour
    {
        public Color color = new Color(0.25f, 0.6f, 1.6f);
        [Tooltip("숨쉬기 주기 s")] public float period = 2.4f;
        [Range(0f, 1f)] public float minLevel = 0.25f;
        [Tooltip("로봇마다 박자가 조금씩 다르게")] public float phase;

        Renderer r;
        MaterialPropertyBlock mpb;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int ColorId = Shader.PropertyToID("_Color");

        void OnEnable() { r = GetComponent<Renderer>(); mpb = new MaterialPropertyBlock(); }

        void Update()
        {
            if (r == null) return;
            float s = 0.5f + 0.5f * Mathf.Sin((Time.time / Mathf.Max(0.1f, period) + phase) * Mathf.PI * 2f);
            Color c = color * Mathf.Lerp(minLevel, 1f, s);
            c.a = 1f;
            r.GetPropertyBlock(mpb);
            mpb.SetColor(BaseColor, c);
            mpb.SetColor(ColorId, c);
            r.SetPropertyBlock(mpb);
        }
    }
}

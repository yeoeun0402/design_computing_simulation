// ARI Unity Lab - CeilingVisibility: 천장(패널 · 트랙 · 원통 스폿)을 카메라 높이에 따라 보이기 / 숨기기 (2026-11-16 전시장 디자인)
//   천장 아래 카메라(사람 시점 · 로봇 카메라 · 실내 Scene 뷰)  → 천장이 보이고, 해가 유리로만 들어온다 (천장이 그림자를 만듦)
//   천장 위 카메라(탑뷰 · 높은 자유 시점 · 위에서 본 Scene 뷰) → 천장을 숨겨 실내 배치가 그대로 보인다
//   카메라마다 렌더 직전에 판단하므로 메인 카메라가 탑뷰여도 로봇 머리 카메라 화면에는 천장이 보인다.
//   Renderer.forceRenderingOff 만 바꾸므로 씬 파일에 저장되는 값은 없다. 콜라이더 없음 → 센서·경로 계획과 무관.
using UnityEngine;
using UnityEngine.Rendering;

namespace ARILab
{
    [ExecuteAlways]
    public class CeilingVisibility : MonoBehaviour
    {
        [Tooltip("카메라가 이 높이(m)보다 위에 있으면 천장을 숨김 (천장 높이 5.5 m 바로 아래)")]
        public float hideAboveY = 5.4f;

        Renderer[] renderers;
        bool hidden;

        void OnEnable()
        {
            renderers = GetComponentsInChildren<Renderer>(true);
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            Camera.onPreCull += OnPreCullCamera;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            Camera.onPreCull -= OnPreCullCamera;
            SetHidden(false);
        }

        void OnTransformChildrenChanged() { renderers = GetComponentsInChildren<Renderer>(true); }

        void OnBeginCamera(ScriptableRenderContext ctx, Camera cam) { Apply(cam); }
        void OnPreCullCamera(Camera cam) { Apply(cam); }

        void Apply(Camera cam)
        {
            if (cam == null) return;
            SetHidden(cam.transform.position.y > hideAboveY);
        }

        void SetHidden(bool h)
        {
            if (renderers == null || h == hidden) return;
            hidden = h;
            foreach (var r in renderers) if (r != null) r.forceRenderingOff = h;
        }
    }
}

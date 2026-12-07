// ARI Unity Lab - KoreanLabel: 같은 오브젝트의 TextMesh 가 한글을 표시하도록 OS 폰트를 적용한다.
//   한글 폰트와 벽에 가려지는 텍스트 재질을 씬 보기와 Play 모드에 함께 적용한다.
using UnityEngine;

namespace ARILab
{
    [ExecuteAlways, RequireComponent(typeof(TextMesh))]
    public class KoreanLabel : MonoBehaviour
    {
        [Tooltip("카메라를 향해 항상 돌아보게 할지 (바닥 글씨·벽 글씨는 끔)")]
        public bool billboard = false;

        void OnEnable() { ARIFonts.ApplyDepthTested(GetComponent<TextMesh>()); }

        void LateUpdate()
        {
            if (!billboard || !Application.IsPlaying(gameObject)) return;
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 d = transform.position - cam.transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(d, Vector3.up);
        }
    }
}

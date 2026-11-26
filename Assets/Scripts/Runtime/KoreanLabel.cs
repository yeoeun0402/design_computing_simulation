// ARI Unity Lab - KoreanLabel: 같은 오브젝트의 TextMesh 가 한글을 표시하도록 OS 폰트를 적용한다.
//   Unity 기본 폰트는 리눅스에서 한글이 □ 로 보일 수 있어서, Play 시작 때 Noto Sans CJK KR / 나눔고딕 등으로 바꾼다.
using UnityEngine;

namespace ARILab
{
    [RequireComponent(typeof(TextMesh))]
    public class KoreanLabel : MonoBehaviour
    {
        [Tooltip("카메라를 향해 항상 돌아보게 할지 (바닥 글씨·벽 글씨는 끔)")]
        public bool billboard = false;

        void Awake() { ARIFonts.Apply(GetComponent<TextMesh>()); }

        void LateUpdate()
        {
            if (!billboard) return;
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 d = transform.position - cam.transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(d, Vector3.up);
        }
    }
}

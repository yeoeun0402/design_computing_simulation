// ARI Unity Lab - RobotCameraView: 로봇 머리 카메라(8 MP RGB) 시점 영상
//   Unity Camera 를 만들어 RenderTexture 에 그리고, SimHUD 가 화면 오른쪽 아래에 작은 창으로 보여준다.
//   head_front_camera_link 의 자식으로 붙인다 (Transform 의 z 가 광축).
//   성능: 조종 중인 로봇의 카메라만(active) 초당 fps 장만 그린다. 로봇 2대가 매 프레임 그리던 부하를 줄임.
using UnityEngine;

namespace ARILab
{
    public class RobotCameraView : MonoBehaviour
    {
        public int width = 320;
        public int height = 240;
        [Tooltip("세로 시야각 deg (Raspberry Pi 카메라 v2 기준 약 49°, 가로 약 62°)")]
        public float verticalFov = 49f;
        public float nearClip = 0.05f;
        public float farClip = 80f;

        [Tooltip("false 면 그리지 않음 (ScenarioSelector 가 조종 로봇만 true 로 둠)")]
        public bool active = true;
        [Tooltip("초당 렌더 횟수 (0 이면 매 프레임)")]
        public float fps = 15f;

        public Camera Cam { get; private set; }
        float nextRender;
        public RenderTexture Texture { get; private set; }

        void Awake()
        {
            Cam = GetComponent<Camera>();
            if (Cam == null) Cam = gameObject.AddComponent<Camera>();
            Texture = new RenderTexture(width, height, 16);
            Texture.antiAliasing = 4;   // 4× MSAA (렌더 설정 문서)
            Texture.name = "ARI_HeadCamera";
            Cam.targetTexture = Texture;
            Cam.fieldOfView = verticalFov;
            Cam.nearClipPlane = nearClip;
            Cam.farClipPlane = farClip;
            Cam.depth = -10f;
            var listener = GetComponent<AudioListener>();
            if (listener != null) Destroy(listener);
        }

        void Update()
        {
            if (Cam == null) return;
            bool due = active && (fps <= 0f || Time.unscaledTime >= nextRender);
            Cam.enabled = due;   // 이번 프레임에만 켜서 한 장 그림
            if (due && fps > 0f) nextRender = Time.unscaledTime + 1f / fps;
        }

        void OnDestroy()
        {
            if (Texture != null) Texture.Release();
        }
    }
}

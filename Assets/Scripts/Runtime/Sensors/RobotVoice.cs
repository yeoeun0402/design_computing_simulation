// ARI Unity Lab - RobotVoice: 아리 안내 문장 (2026-11-11: TTS 음성 삭제)
//   예전에는 Assets/Resources/ARI/ARI_Voice_*_ko.wav (espeak-ng 합성음)를 재생했지만, 합성 음성(TTS)은 뺐다.
//   지금은 소리를 내지 않고 문장을 Subtitle 로만 내보낸다 → 터치스크린 자막 바·HUD 에 표시.
//   Speaking 은 "자막을 읽는 시간" 동안 true (글자 수 × readSecondsPerChar, 최소·최대 제한) — 투어 흐름의 대기 시간이 예전과 비슷하게 유지된다.
//   chimeOnSay 를 켜면 문장 대신 짧은 "띵동" 알림음만 낸다 (기본 꺼짐).
//   Say() 는 같은 문장을 cooldown 초 안에 다시 내보내지 않는다.
//   (…Clip 상수는 호출하는 코드와의 호환을 위해 남겨 둔 이름일 뿐, 더 이상 불러오지 않는다)
using UnityEngine;

namespace ARILab
{
    public class RobotVoice : MonoBehaviour
    {
        public const string MakeWayText = "아리가 지나갈 수 있게 비켜주세요";
        public const string MakeWayClip = "ARI/ARI_Voice_MakeWay_ko";
        // 도슨트 시작·끝 안내 (손 흔들기 대신 소리 + 화면)
        public const string WelcomeText = "안녕하세요. 도슨트 로봇 아리입니다. 지금부터 도슨트 투어를 시작하겠습니다. 준비되시면 화면의 출발 버튼을 눌러 주세요.";
        public const string WelcomeClip = "ARI/ARI_Voice_TourWelcome_ko";
        public const string DepartText = "그럼 출발하겠습니다. 저를 따라와 주세요.";
        public const string DepartClip = "ARI/ARI_Voice_TourDepart_ko";
        public const string EndText = "오늘 도슨트 투어는 여기까지입니다. 관람해 주셔서 감사합니다. 원하시는 분은 화면에서 만족도 설문에 참여해 주세요.";
        public const string EndClip = "ARI/ARI_Voice_TourEnd_ko";
        public const string ByeText = "참여해 주셔서 감사합니다. 안녕히 가세요.";
        public const string ByeClip = "ARI/ARI_Voice_TourBye_ko";
        // 상황 시나리오 (2026-11-05)
        public const string CrowdSkipText = "작품 앞이 붐벼서, 다음 작품을 먼저 안내해 드릴게요. 저를 따라와 주세요.";
        public const string CrowdSkipClip = "ARI/ARI_Voice_CrowdSkip_ko";
        public const string MoveOnText = "설명을 마쳤습니다. 다음 작품으로 이동합니다. 아리가 지나갈 수 있게 길을 비켜 주세요.";
        public const string MoveOnClip = "ARI/ARI_Voice_MoveOn_ko";
        public const string RushStopText = "위험합니다. 잠시 멈추겠습니다. 천천히 다녀 주세요.";
        public const string RushStopClip = "ARI/ARI_Voice_RushStop_ko";
        public const string ManualBlockText = "앞에 사람이 있어서 멈춥니다. 잠시만 기다려 주세요.";
        public const string ManualBlockClip = "ARI/ARI_Voice_ManualBlock_ko";

        [Tooltip("문장 대신 짧은 띵동 알림음을 낼지 (TTS 음성은 삭제됨)")]
        public bool chimeOnSay = false;
        [Range(0f, 1f)] public float volume = 0.9f;
        [Tooltip("0 = 화면 어디서나 같은 크기(시뮬레이션 확인용), 1 = 로봇 위치에서 나는 3D 소리")]
        [Range(0f, 1f)] public float spatialBlend = 0f;
        [Tooltip("자막 읽는 시간: 글자당 초 (Speaking 이 true 인 시간)")]
        public float readSecondsPerChar = 0.09f;
        public float minReadSeconds = 1.5f, maxReadSeconds = 8f;

        public string Subtitle { get; private set; } = "";
        public float LastSayTime { get; private set; } = -100f;
        /// <summary>자막을 읽는 중 (소리는 나지 않음)</summary>
        public bool Speaking { get { return Time.time < readUntil; } }
        float readUntil = -1f;

        AudioSource src;
        AudioClip chime;
        string lastText = "";

        void Awake()
        {
            src = GetComponent<AudioSource>();
            if (src == null) src = gameObject.AddComponent<AudioSource>();
            src.playOnAwake = false; src.loop = false;
        }

        /// <summary>문장을 자막으로 내보낸다 (TTS 없음). cooldown 안에 같은 문장이면 무시하고 false. clipResource 는 쓰지 않음</summary>
        public bool Say(string text, string clipResource, float cooldown)
        {
            // 쿨다운은 실제 시간 기준 (시뮬레이션 배속과 무관)
            if (text == lastText && Time.unscaledTime - LastSayTime < cooldown) return false;
            if (chimeOnSay)
            {
                if (src == null) Awake();
                src.volume = volume; src.spatialBlend = spatialBlend;
                src.Stop();
                src.clip = Chime();
                src.Play();
            }
            int len = string.IsNullOrEmpty(text) ? 0 : text.Length;
            readUntil = Time.time + Mathf.Clamp(len * readSecondsPerChar, minReadSeconds, maxReadSeconds);
            lastText = text; Subtitle = text; LastSayTime = Time.unscaledTime;
            Debug.Log("[ARI 안내 자막] \"" + text + "\"");
            return true;
        }

        public void ClearSubtitle() { Subtitle = ""; }

        AudioClip Chime()
        {
            if (chime != null) return chime;
            const int sr = 22050;
            int n = (int)(sr * 1.0f);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float f = t < 0.35f ? 988f : 784f;
                float t0 = t < 0.35f ? t : t - 0.35f;
                float env = Mathf.Exp(-t0 * 4f) * (1f - Mathf.Exp(-t0 * 200f));
                data[i] = 0.35f * env * (Mathf.Sin(2f * Mathf.PI * f * t) + 0.3f * Mathf.Sin(4f * Mathf.PI * f * t)) / 1.3f;
            }
            chime = AudioClip.Create("ARI_Chime", n, 1, sr, false);
            chime.SetData(data, 0);
            return chime;
        }
    }
}

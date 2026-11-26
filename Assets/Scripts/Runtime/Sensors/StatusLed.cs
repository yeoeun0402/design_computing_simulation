// ARI Unity Lab - StatusLed: 아리의 LED (귀 LED 링 x2 + 등 LED 링) 상태 표시 (2026-11 개편)
//   URDF 의 ear_led_left_frame / ear_led_right_frame / back_led_frame 위치에 링 모양 발광체를 만든다.
//   팀 규칙:  이동 = 초록 / 도슨트(해설) = 흰색 / 긴급 = 빨강 깜빡임 / 주의(돌발 상황) = 주황
//   (추가) 대기 = 어둡게, 충전 = 파랑 천천히 숨쉬기
//   상태는 RobotController 가 우선순위(긴급 > 주의 > 도슨트 > 이동 > 충전/대기)로 정해서 Set() 한다.
using System.Collections.Generic;
using UnityEngine;

namespace ARILab
{
    public class StatusLed : MonoBehaviour
    {
        public enum State { Off, Idle, Charging, Moving, Docent, Caution, Emergency }

        public string leftEarFrame = "ear_led_left_frame";
        public string rightEarFrame = "ear_led_right_frame";
        public string backFrame = "back_led_frame";
        public string headLink = "head_1_link";
        [Tooltip("링 지름 m")]
        public float ringDiameter = 0.07f;
        [Tooltip("긴급 깜빡임 주파수 Hz")]
        public float blinkHz = 2f;

        public State Current { get; private set; }
        /// <summary>지금 실제로 켜진 색 (깜빡임 반영, HUD 용)</summary>
        public Color CurrentColor { get; private set; }

        readonly List<Material> mats = new List<Material>();
        bool initialized;

        public static Color ColorOf(State s)
        {
            switch (s)
            {
                case State.Moving: return new Color(0.15f, 0.95f, 0.3f);    // 초록
                case State.Docent: return new Color(1f, 1f, 1f);           // 흰색
                case State.Caution: return new Color(1f, 0.55f, 0.05f);    // 주황
                case State.Emergency: return new Color(1f, 0.08f, 0.08f);  // 빨강 (깜빡임)
                case State.Charging: return new Color(0.2f, 0.5f, 1f);     // 파랑
                case State.Idle: return new Color(0.25f, 0.25f, 0.28f);    // 거의 꺼짐
                default: return Color.black;
            }
        }

        public static string LabelOf(State s)
        {
            switch (s)
            {
                case State.Moving: return "이동 (초록)";
                case State.Docent: return "도슨트 (흰색)";
                case State.Caution: return "주의 (주황)";
                case State.Emergency: return "긴급 (빨강 깜빡임)";
                case State.Charging: return "충전 (파랑)";
                case State.Idle: return "대기";
                default: return "꺼짐";
            }
        }

        void Awake()
        {
            Transform head = NavMath.FindDeep(transform, headLink);
            MakeRing(NavMath.FindDeep(transform, leftEarFrame), head, false);
            MakeRing(NavMath.FindDeep(transform, rightEarFrame), head, false);
            MakeRing(NavMath.FindDeep(transform, backFrame), head, true);
            if (mats.Count == 0)
            {
                // URDF 프레임이 없으면 머리 위에 작은 구 하나
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "StatusLed";
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(head != null ? head : transform, false);
                go.transform.position = (head != null ? head.position : transform.position + Vector3.up * 1.5f) + Vector3.up * 0.25f;
                go.transform.localScale = Vector3.one * 0.08f;
                var m = ARIMaterials.Unlit(Color.white);
                go.GetComponent<Renderer>().sharedMaterial = m;
                mats.Add(m);
            }
            Set(State.Idle);
        }

        void MakeRing(Transform frame, Transform head, bool back)
        {
            if (frame == null) return;
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = "LedRing_" + frame.name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(frame, false);
            go.transform.localPosition = Vector3.zero;
            // 링이 바라보는 방향: 귀 = 머리 중심에서 바깥쪽, 등 = 로봇 뒤쪽
            Vector3 normal;
            if (back || head == null) normal = -NavMath.Flat(transform.forward).normalized;
            else
            {
                normal = NavMath.Flat(frame.position - head.position);
                if (normal.sqrMagnitude < 1e-6f) normal = transform.right;
                normal.Normalize();
            }
            go.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal);
            go.transform.localScale = new Vector3(ringDiameter, 0.004f, ringDiameter);   // 원기둥 높이 2 → 8 mm 두께
            go.transform.position += normal * 0.006f;
            var m = ARIMaterials.Unlit(Color.white);
            go.GetComponent<Renderer>().sharedMaterial = m;
            mats.Add(m);
        }

        public void Set(State s)
        {
            if (s == Current && initialized) return;
            initialized = true;
            Current = s;
            Apply(ColorOf(s));
        }

        void Apply(Color c)
        {
            CurrentColor = c;
            foreach (var m in mats) ARIMaterials.SetColor(m, c);
        }

        void Update()
        {
            Color baseC = ColorOf(Current);
            switch (Current)
            {
                case State.Emergency:
                    // 빨강 깜빡임 (켜짐/꺼짐)
                    bool on = Mathf.Repeat(Time.time * blinkHz, 1f) < 0.5f;
                    Apply(on ? baseC : new Color(0.12f, 0.02f, 0.02f));
                    break;
                case State.Charging:
                    float k = 0.45f + 0.55f * (0.5f + 0.5f * Mathf.Sin(Time.time * 2f));
                    Apply(baseC * k);
                    break;
                default:
                    if (CurrentColor != baseC) Apply(baseC);
                    break;
            }
        }
    }
}

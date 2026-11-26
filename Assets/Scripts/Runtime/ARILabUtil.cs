// ARI Unity Lab - 공용 유틸리티 (입력 호환, 각도 계산)
// 구 Input Manager / 신 Input System 어느 쪽 설정이어도 컴파일되도록 작성됨.
using UnityEngine;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

namespace ARILab
{
    public static class InputCompat
    {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
        static Key Map(KeyCode k)
        {
            switch (k)
            {
                case KeyCode.Alpha0: return Key.Digit0;
                case KeyCode.Alpha1: return Key.Digit1;
                case KeyCode.Alpha2: return Key.Digit2;
                case KeyCode.Alpha3: return Key.Digit3;
                case KeyCode.Alpha4: return Key.Digit4;
                case KeyCode.Alpha5: return Key.Digit5;
                case KeyCode.Alpha6: return Key.Digit6;
                case KeyCode.Alpha7: return Key.Digit7;
                case KeyCode.Alpha8: return Key.Digit8;
                case KeyCode.Alpha9: return Key.Digit9;
                case KeyCode.LeftShift: return Key.LeftShift;
                case KeyCode.Return: return Key.Enter;
                case KeyCode.KeypadEnter: return Key.NumpadEnter;
                case KeyCode.Keypad0: return Key.Numpad0;
                case KeyCode.Keypad1: return Key.Numpad1;
                case KeyCode.Keypad2: return Key.Numpad2;
                case KeyCode.Keypad3: return Key.Numpad3;
                case KeyCode.Keypad4: return Key.Numpad4;
                case KeyCode.Keypad6: return Key.Numpad6;
                case KeyCode.Keypad8: return Key.Numpad8;
                case KeyCode.Keypad5: return Key.Numpad5;
                case KeyCode.KeypadPlus: return Key.NumpadPlus;
                case KeyCode.KeypadMinus: return Key.NumpadMinus;
                case KeyCode.F1: return Key.F1;
                case KeyCode.F2: return Key.F2;
                case KeyCode.F3: return Key.F3;
                case KeyCode.F4: return Key.F4;
                case KeyCode.F5: return Key.F5;
                case KeyCode.F6: return Key.F6;
            }
            Key result;
            if (System.Enum.TryParse(k.ToString(), out result)) return result;
            return Key.None;
        }
#endif

        /// <summary>프로그램이 누르고 있는 키 (자동 촬영의 수동 조종 연출용, CaptureDirector). 평소에는 비어 있음</summary>
        public static readonly System.Collections.Generic.HashSet<KeyCode> VirtualHeld = new System.Collections.Generic.HashSet<KeyCode>();

        /// <summary>키를 누르고 있는 동안 true</summary>
        public static bool Held(KeyCode k)
        {
            if (VirtualHeld.Count > 0 && VirtualHeld.Contains(k)) return true;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            var kb = Keyboard.current;
            if (kb == null) return false;
            var key = Map(k);
            return key != Key.None && kb[key].isPressed;
#else
            return Input.GetKey(k);
#endif
        }

        /// <summary>키를 누른 순간 한 번 true</summary>
        public static bool Down(KeyCode k)
        {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            var kb = Keyboard.current;
            if (kb == null) return false;
            var key = Map(k);
            return key != Key.None && kb[key].wasPressedThisFrame;
#else
            return Input.GetKeyDown(k);
#endif
        }

        public static bool LeftClickDown()
        {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
            return Input.GetMouseButtonDown(0);
#endif
        }

        public static Vector2 MousePosition()
        {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            return Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
#else
            return Input.mousePosition;
#endif
        }

        /// <summary>마우스 버튼을 누르고 있는 동안 true (0 왼쪽, 1 오른쪽, 2 가운데)</summary>
        public static bool MouseHeld(int button)
        {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            var m = Mouse.current;
            if (m == null) return false;
            switch (button)
            {
                case 0: return m.leftButton.isPressed;
                case 1: return m.rightButton.isPressed;
                default: return m.middleButton.isPressed;
            }
#else
            return Input.GetMouseButton(button);
#endif
        }

        /// <summary>이번 프레임 마우스 이동량 (픽셀)</summary>
        public static Vector2 MouseDelta()
        {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            return Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
#else
            return new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 10f;
#endif
        }

        /// <summary>이번 프레임 휠 (위 = +, 한 칸 ≈ 1)</summary>
        public static float Scroll()
        {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            float s = Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;
#else
            float s = Input.mouseScrollDelta.y;
#endif
            if (Mathf.Abs(s) >= 10f) s /= 120f;   // 플랫폼에 따라 한 칸 = 120
            return Mathf.Clamp(s, -3f, 3f);
        }

        // ---------------------------------------------------------- 이동 키 (방향키 · WASD · 숫자패드 8/4/6/2 모두 같은 뜻)
        public static bool UpHeld() { return Held(KeyCode.UpArrow) || Held(KeyCode.W) || Held(KeyCode.Keypad8); }
        public static bool DownHeld() { return Held(KeyCode.DownArrow) || Held(KeyCode.S) || Held(KeyCode.Keypad2); }
        public static bool LeftHeld() { return Held(KeyCode.LeftArrow) || Held(KeyCode.A) || Held(KeyCode.Keypad4); }
        public static bool RightHeld() { return Held(KeyCode.RightArrow) || Held(KeyCode.D) || Held(KeyCode.Keypad6); }

        /// <summary>지금 눌려 있는 키 목록 (HUD 진단용). Unity 가 키를 받는지 확인할 때 사용</summary>
        public static string PressedKeysText()
        {
            var sb = new System.Text.StringBuilder();
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            var kb = Keyboard.current;
            if (kb == null) return "키보드 장치 없음 (Input System 이 키보드를 못 찾음)";
            foreach (var k in kb.allKeys)
                if (k != null && k.isPressed) sb.Append(k.keyCode).Append(' ');
#else
            foreach (KeyCode k in System.Enum.GetValues(typeof(KeyCode)))
                if (k < KeyCode.Mouse0 && Input.GetKey(k)) sb.Append(k).Append(' ');
#endif
            return sb.Length == 0 ? "-" : sb.ToString();
        }

        /// <summary>마우스가 게임 화면 안에 있는지</summary>
        public static bool MouseInScreen()
        {
            Vector2 p = MousePosition();
            return p.x >= 0f && p.y >= 0f && p.x <= Screen.width && p.y <= Screen.height;
        }
    }

    public static class NavMath
    {
        /// <summary>각도를 [-pi, pi] 로 정규화 (라디안)</summary>
        public static float WrapPi(float a)
        {
            while (a > Mathf.PI) a -= 2f * Mathf.PI;
            while (a < -Mathf.PI) a += 2f * Mathf.PI;
            return a;
        }

        public static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }

        /// <summary>
        /// 로봇 기준 상대각(라디안). 0 = 정면, + = 왼쪽(반시계, ROS 규약), - = 오른쪽.
        /// </summary>
        public static float RelativeAngle(Transform robot, Vector3 worldPoint)
        {
            Vector3 f = Flat(robot.forward);
            Vector3 d = Flat(worldPoint - robot.position);
            if (d.sqrMagnitude < 1e-8f || f.sqrMagnitude < 1e-8f) return 0f;
            // Unity SignedAngle 은 위에서 봤을 때 시계방향(+)이므로 부호를 뒤집는다.
            return -Vector3.SignedAngle(f, d, Vector3.up) * Mathf.Deg2Rad;
        }

        /// <summary>평균 0, 표준편차 1 의 정규분포 난수 (Box-Muller)</summary>
        public static float Gaussian()
        {
            float u1 = Mathf.Max(1e-7f, Random.value), u2 = Random.value;
            return Mathf.Sqrt(-2f * Mathf.Log(u1)) * Mathf.Cos(2f * Mathf.PI * u2);
        }

        public static Transform FindDeep(Transform root, string name)
        {
            if (root == null || string.IsNullOrEmpty(name)) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var r = FindDeep(root.GetChild(i), name);
                if (r != null) return r;
            }
            return null;
        }
    }
}

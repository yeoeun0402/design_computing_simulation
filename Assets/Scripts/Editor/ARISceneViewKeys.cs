// ARI Unity Lab - Scene 뷰(에디터, Play 안 할 때) 키보드 이동
//   Scene 뷰를 한 번 클릭한 뒤
//     Alt + ↑ / ↓        : 보는 방향으로 앞 / 뒤 (높이는 그대로, 바닥을 걷듯이)
//     Alt + ← / →        : 왼쪽 / 오른쪽
//     Alt + PageUp / PageDown : 위 / 아래
//     Alt + Shift + 위 키들 : 3배 빠르게
//   누르고 있는 동안 부드럽게 계속 움직인다. 멀리서 볼수록(줌 아웃) 빠르게 움직인다.
//   단축키는 Edit > Shortcuts… 의 "ARI Lab" 항목에서 바꿀 수 있다.
//   (마우스는 Unity 기본: 오른쪽 드래그 둘러보기, 가운데 드래그 이동, 휠 확대, Alt+왼쪽 드래그 궤도 회전,
//    오른쪽 버튼을 누른 채 WASD/QE = 비행 이동 — 방향키가 안 될 때 대안)
//   두 경로로 받는다: ① Unity 단축키 시스템(ClutchShortcut) ② Scene 뷰 키 이벤트(단축키 시스템이 못 받을 때 대비)
//   메뉴 "ARI Lab/진단: Scene 뷰 키 입력 로그" 를 켜면 Scene 뷰가 받는 키를 Console 에 찍는다 (방향키가 Unity 까지 오는지 확인).
using UnityEditor;
using UnityEditor.ShortcutManagement;
using UnityEngine;

namespace ARILab.EditorTools
{
    [InitializeOnLoad]
    public static class ARISceneViewKeys
    {
        enum Dir { Forward, Back, Left, Right, Up, Down }
        static readonly bool[] held = new bool[12];   // dir*2 + (빠르게 ? 1 : 0)
        static double lastTime;

        const string LogPref = "ARILab.SceneKeyLog";
        const string LogMenu = "ARI Lab/진단: Scene 뷰 키 입력 로그";

        static ARISceneViewKeys()
        {
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            SceneView.duringSceneGui -= OnSceneGui;
            SceneView.duringSceneGui += OnSceneGui;
        }

        [MenuItem(LogMenu, false, 100)]
        static void ToggleLog() { EditorPrefs.SetBool(LogPref, !EditorPrefs.GetBool(LogPref, false)); Debug.Log("[ARI Lab] Scene 뷰 키 로그 " + (EditorPrefs.GetBool(LogPref, false) ? "켜짐 — Scene 뷰를 클릭하고 키를 눌러 보세요" : "꺼짐")); }
        [MenuItem(LogMenu, true)]
        static bool ToggleLogValidate() { Menu.SetChecked(LogMenu, EditorPrefs.GetBool(LogPref, false)); return true; }

        static int DirIndex(KeyCode k)
        {
            switch (k)
            {
                case KeyCode.UpArrow: case KeyCode.Keypad8: return (int)Dir.Forward;
                case KeyCode.DownArrow: case KeyCode.Keypad2: return (int)Dir.Back;
                case KeyCode.LeftArrow: case KeyCode.Keypad4: return (int)Dir.Left;
                case KeyCode.RightArrow: case KeyCode.Keypad6: return (int)Dir.Right;
                case KeyCode.PageUp: case KeyCode.Keypad9: return (int)Dir.Up;
                case KeyCode.PageDown: case KeyCode.Keypad3: return (int)Dir.Down;
            }
            return -1;
        }

        // ② 단축키 시스템이 못 받은 Alt+방향키를 Scene 뷰 이벤트로 받는다
        static void OnSceneGui(SceneView sv)
        {
            var e = Event.current;
            if (e == null || (e.type != EventType.KeyDown && e.type != EventType.KeyUp)) return;
            if (EditorPrefs.GetBool(LogPref, false) && e.keyCode != KeyCode.None)
                Debug.Log("[ARI Lab 키 진단] Scene 뷰 " + e.type + " : " + e.keyCode + (e.alt ? " +Alt" : "") + (e.shift ? " +Shift" : "") + (e.control ? " +Ctrl" : ""));
            int d = DirIndex(e.keyCode);
            if (d < 0) return;
            if (e.type == EventType.KeyDown && e.alt)
            {
                bool wasHeld = held[d * 2] || held[d * 2 + 1];
                held[d * 2 + (e.shift ? 1 : 0)] = true;
                if (!wasHeld) { lastTime = EditorApplication.timeSinceStartup; }
                e.Use();
            }
            else if (e.type == EventType.KeyUp && (held[d * 2] || held[d * 2 + 1]))
            {
                held[d * 2] = held[d * 2 + 1] = false;
                e.Use();
            }
        }

        static void Set(ShortcutArguments a, Dir d, bool fast)
        {
            held[(int)d * 2 + (fast ? 1 : 0)] = a.stage == ShortcutStage.Begin;
            if (a.stage == ShortcutStage.Begin) { lastTime = EditorApplication.timeSinceStartup; Tick(); }
        }

        const ShortcutModifiers Alt = ShortcutModifiers.Alt;
        const ShortcutModifiers AltShift = ShortcutModifiers.Alt | ShortcutModifiers.Shift;

        [ClutchShortcut("ARI Lab/Scene Move Forward", typeof(SceneView), KeyCode.UpArrow, Alt)]
        static void F(ShortcutArguments a) { Set(a, Dir.Forward, false); }
        [ClutchShortcut("ARI Lab/Scene Move Back", typeof(SceneView), KeyCode.DownArrow, Alt)]
        static void B(ShortcutArguments a) { Set(a, Dir.Back, false); }
        [ClutchShortcut("ARI Lab/Scene Move Left", typeof(SceneView), KeyCode.LeftArrow, Alt)]
        static void L(ShortcutArguments a) { Set(a, Dir.Left, false); }
        [ClutchShortcut("ARI Lab/Scene Move Right", typeof(SceneView), KeyCode.RightArrow, Alt)]
        static void R(ShortcutArguments a) { Set(a, Dir.Right, false); }
        [ClutchShortcut("ARI Lab/Scene Move Up", typeof(SceneView), KeyCode.PageUp, Alt)]
        static void U(ShortcutArguments a) { Set(a, Dir.Up, false); }
        [ClutchShortcut("ARI Lab/Scene Move Down", typeof(SceneView), KeyCode.PageDown, Alt)]
        static void D(ShortcutArguments a) { Set(a, Dir.Down, false); }

        [ClutchShortcut("ARI Lab/Scene Move Forward Fast", typeof(SceneView), KeyCode.UpArrow, AltShift)]
        static void FF(ShortcutArguments a) { Set(a, Dir.Forward, true); }
        [ClutchShortcut("ARI Lab/Scene Move Back Fast", typeof(SceneView), KeyCode.DownArrow, AltShift)]
        static void BF(ShortcutArguments a) { Set(a, Dir.Back, true); }
        [ClutchShortcut("ARI Lab/Scene Move Left Fast", typeof(SceneView), KeyCode.LeftArrow, AltShift)]
        static void LF(ShortcutArguments a) { Set(a, Dir.Left, true); }
        [ClutchShortcut("ARI Lab/Scene Move Right Fast", typeof(SceneView), KeyCode.RightArrow, AltShift)]
        static void RF(ShortcutArguments a) { Set(a, Dir.Right, true); }
        [ClutchShortcut("ARI Lab/Scene Move Up Fast", typeof(SceneView), KeyCode.PageUp, AltShift)]
        static void UF(ShortcutArguments a) { Set(a, Dir.Up, true); }
        [ClutchShortcut("ARI Lab/Scene Move Down Fast", typeof(SceneView), KeyCode.PageDown, AltShift)]
        static void DF(ShortcutArguments a) { Set(a, Dir.Down, true); }

        static bool AnyHeld()
        {
            for (int i = 0; i < held.Length; i++) if (held[i]) return true;
            return false;
        }

        static float Axis(Dir plus, Dir minus, ref bool fast)
        {
            float v = 0f;
            for (int f = 0; f < 2; f++)
            {
                if (held[(int)plus * 2 + f]) { v += 1f; if (f == 1) fast = true; }
                if (held[(int)minus * 2 + f]) { v -= 1f; if (f == 1) fast = true; }
            }
            return Mathf.Clamp(v, -1f, 1f);
        }

        static void Tick()
        {
            if (!AnyHeld()) return;
            // Scene 뷰가 포커스를 잃으면 키 떼는 신호가 안 올 수 있으므로 멈춘다
            if (!(EditorWindow.focusedWindow is SceneView sv)) { System.Array.Clear(held, 0, held.Length); return; }

            double now = EditorApplication.timeSinceStartup;
            float dt = Mathf.Clamp((float)(now - lastTime), 0f, 0.1f);
            lastTime = now;
            if (dt <= 0f) { sv.Repaint(); return; }

            bool fast = false;
            float fwd = Axis(Dir.Forward, Dir.Back, ref fast);
            float side = Axis(Dir.Right, Dir.Left, ref fast);
            float up = Axis(Dir.Up, Dir.Down, ref fast);

            Vector3 f, r, u;
            if (sv.in2DMode)
            {
                f = Vector3.up; r = Vector3.right; u = Vector3.zero;
            }
            else
            {
                Quaternion rot = sv.rotation;
                f = NavMath.Flat(rot * Vector3.forward);
                if (f.sqrMagnitude < 1e-4f) f = NavMath.Flat(rot * Vector3.up);   // 위에서 똑바로 내려다볼 때
                f.Normalize();
                r = NavMath.Flat(rot * Vector3.right).normalized;
                u = Vector3.up;
            }
            float speed = Mathf.Clamp(sv.cameraDistance * 0.6f, 2f, 40f) * (fast ? 3f : 1f);
            Vector3 move = (f * fwd + r * side + u * up) * speed * dt;
            if (move.sqrMagnitude > 0f) sv.pivot += move;
            sv.Repaint();
        }
    }
}

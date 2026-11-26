// DCS 판 Reachy2PamphletHandoverTest (원본: Reachy2_Exhibition cs17, Assets/Reachy2/Script/Reachy2PamphletHandoverTest.cs)
//
//   그대로 둔 것 (Reachy 팀 로직)
//     - 무리 대표에게 팜플렛 전달: ReachyHandoverReplay(녹화 클립) → 실제 손-종이 접촉 확인 → 수령 위치 보정 → 전달
//     - 녹화 클립을 못 읽으면 IK(자코비안 전치) 로 집기·내밀기·복귀 (HandoverRoutine)
//     - 종이 배율 보존, 다음 무리용 새 종이 보충 (RefillCrowdStack / PrepareCrowdReceiver)
//   뺀 것 (DCS 데스크톱 시뮬레이션에 필요 없음)
//     - Quest VR 조종(Reachy2VRArmBridge), 수동 전달 키 P/N (ARI 의 P = 관람객 일시정지와 겹침), Dataset Studio 연동
//   바꾼 것
//     - 원본 맵 방향 Vector3.back (데스크→Reachy) 을 Reachy 의 실제 방향(-forward) 으로 → 어느 방향에 놓아도 같은 동작
//     - Unity 6 API (FindAnyObjectByType)
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using ReachyExhibition;

namespace Reachy2Controller
{
    public class Reachy2PamphletHandoverTest : MonoBehaviour
    {
        [Header("Scene references")]
        [SerializeField] private Transform pamphlet;
        [SerializeField] private Transform gripperLink;
        [SerializeField] private float poseDuration = 2.0f;
        [SerializeField] private float pickupDistance = 0.09f;   // 원본 씬 값 (프리팹 기본 0.07)
        [SerializeField] private float deskClearance = 0.02f;

        private readonly Dictionary<string, ArticulationBody> joints = new Dictionary<string, ArticulationBody>();
        private readonly Dictionary<string, float> targets = new Dictionary<string, float>();
        private readonly List<Renderer> gripperContactRenderers = new List<Renderer>();

        private ExhibitionVisitorModel automaticVisitor;
        private Vector3 crowdPaperHome;
        private Quaternion crowdPaperRotation;
        private Vector3 crowdPaperScale;
        private Coroutine routine;
        private bool completed;
        private Reachy2Controller officialController;
        private Vector3 contactOffsetLocal;
        private Transform amazingHand;

        /// <summary>전달 횟수 (성공 / 시도) — 화면 표시용</summary>
        public int HandedOver { get; private set; }
        public int Attempts { get; private set; }
        public string LastResult { get; private set; } = "-";

        internal Vector3 PaperWorldScale => crowdPaperScale;
        internal bool IsAutomaticHandoverRunning => automaticVisitor != null && routine != null;
        internal ExhibitionVisitorModel CurrentReceiver => automaticVisitor;
        internal Transform DemoGripper => gripperLink;
        internal Transform DemoPamphlet => pamphlet;

        public void SetPamphlet(Transform sheet) { pamphlet = sheet; }

        private readonly string[] jointNames =
        {
            "r_shoulder_first_link",
            "r_shoulder_ball_link",
            "r_elbow_first_link",
            "r_elbow_ball_link",
            "r_wrist_dummy_link1",
            "r_wrist_dummy_link2",
            "r_wrist_link",
            "r_hand_virtual_gripper_link"
        };

        internal void RefillCrowdStack()
        {
            if (routine != null || pamphlet == null || automaticVisitor == null || !pamphlet.IsChildOf(automaticVisitor.transform)) return;
            pamphlet = Instantiate(pamphlet.gameObject).transform;
            pamphlet.name = "Pamphlet_Handover (다음 장)";
            pamphlet.SetParent(null, true);
            pamphlet.SetPositionAndRotation(crowdPaperHome, crowdPaperRotation);
            pamphlet.localScale = crowdPaperScale;
            completed = false;
        }

        internal void PrepareCrowdReceiver(ExhibitionVisitorModel receiver)
        {
            if (routine != null) return;
            RefillCrowdStack();
            if (pamphlet != null && automaticVisitor != null && pamphlet.IsChildOf(automaticVisitor.transform))
            {
                // Each visitor keeps their own sheet; create the next sheet at the stack.
                pamphlet = Instantiate(pamphlet.gameObject).transform;
                pamphlet.name = "Pamphlet_Handover (다음 장)";
                pamphlet.SetParent(null, true);
                pamphlet.SetPositionAndRotation(crowdPaperHome, crowdPaperRotation);
                pamphlet.localScale = crowdPaperScale;
            }
            automaticVisitor = receiver;
            completed = false;
        }

        internal bool BeginAutomaticHandover(ExhibitionVisitorModel receiver)
        {
            if (receiver != automaticVisitor || completed || routine != null || pamphlet == null || gripperLink == null)
                return false;
            Attempts++;
            var replay = GetComponent<ReachyHandoverReplay>();
            if (replay != null && replay.enabled && replay.Ready)
                routine = StartCoroutine(PlayRecordedOffer(replay, receiver));
            else
                routine = StartCoroutine(HandoverRoutine());   // 클립이 없으면 IK 로
            return true;
        }

        private IEnumerator PlayRecordedOffer(ReachyHandoverReplay replay, ExhibitionVisitorModel receiver)
        {
            yield return replay.Play(receiver);
            routine = null;
        }

        internal IEnumerator AlignReplayContact(Vector3 point, float seconds)
        {
            foreach (var pair in joints)
                if (pair.Value != null) targets[pair.Key] = pair.Value.xDrive.target;
            yield return MoveArmToWorldTarget(point, seconds, true);
        }

        internal bool AttachReplayPaper()
        {
            var surface = pamphlet.GetComponent<Renderer>();
            Vector3 tip = GetGripperContactPoint();
            Vector3 contact = surface != null ? surface.bounds.ClosestPoint(tip) : pamphlet.position;
            if (Vector3.Distance(tip, contact) > pickupDistance) { LastResult = "집기 실패 (손-종이 " + Vector3.Distance(tip, contact).ToString("F3") + " m)"; return false; }
            if (pamphlet.TryGetComponent<Rigidbody>(out var rb)) rb.isKinematic = true;
            pamphlet.position += tip - contact;
            pamphlet.SetParent(gripperLink, true);
            SetTarget("r_hand_virtual_gripper_link", 3f);
            return true;
        }

        internal IEnumerator GiveReplayPaper(ExhibitionVisitorModel receiver)
        {
            yield return receiver.ReachForPamphlet(pamphlet);
            if (receiver.TryTakePamphlet(pamphlet))
            {
                SetTarget("r_hand_virtual_gripper_link", -135f);
                completed = true;
                HandedOver++;
                LastResult = "전달 성공 (무리 " + (receiver.GroupId + 1) + ")";
            }
            else LastResult = "전달 실패 — 다시 시도";
        }

        internal void RestoreReplayPaper()
        {
            if (pamphlet == null || (automaticVisitor != null && pamphlet.IsChildOf(automaticVisitor.transform))) return;
            pamphlet.SetParent(null, true);
            pamphlet.SetPositionAndRotation(crowdPaperHome, crowdPaperRotation);
            pamphlet.localScale = crowdPaperScale;
            SetTarget("r_hand_virtual_gripper_link", -135f);
        }

        private void Start()
        {
            if (pamphlet != null) { crowdPaperHome = pamphlet.position; crowdPaperRotation = pamphlet.rotation; crowdPaperScale = pamphlet.lossyScale; }
            officialController = GetComponent<Reachy2Controller>();
            foreach (var body in GetComponentsInChildren<ArticulationBody>(true))
                if (System.Array.IndexOf(jointNames, body.name) >= 0) joints[body.name] = body;

            foreach (var child in GetComponentsInChildren<Transform>(true))
                if (child.name == "AmazingHand_Right") { amazingHand = child; break; }

            if (amazingHand != null)
                gripperLink = amazingHand;
            else if (gripperLink == null)
            {
                foreach (var child in GetComponentsInChildren<Transform>(true))
                    if (child.name == "r_hand_virtual_gripper_link") { gripperLink = child; break; }
            }

            foreach (var renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (amazingHand != null && renderer.transform.IsChildOf(amazingHand))
                    gripperContactRenderers.Add(renderer);
                else if (amazingHand == null && gripperLink != null && renderer.transform.IsChildOf(gripperLink.parent))
                {
                    for (var part = renderer.transform; part != gripperLink.parent; part = part.parent)
                    {
                        if (part.name != "pincette_distal" && part.name != "r_hand_distal_link" &&
                            part.name != "r_hand_distal_mimic_link") continue;
                        gripperContactRenderers.Add(renderer);
                        break;
                    }
                }
            }

            if (gripperLink != null && gripperContactRenderers.Count > 0)
                contactOffsetLocal = gripperLink.InverseTransformPoint(GetGripperContactPoint());

            Debug.Log($"[Reachy 2] Handover ready: joints={joints.Count}/{jointNames.Length}, pamphlet={(pamphlet != null)}, gripper={(gripperLink != null)}, contactRenderers={gripperContactRenderers.Count}", this);
        }

        // ------------------------------------------------------------ IK 전달 (녹화 클립이 없을 때)
        private IEnumerator HandoverRoutine()
        {
            if (pamphlet == null || gripperLink == null || automaticVisitor == null)
            {
                yield return ReturnAfterFailedPickup();
                yield break;
            }

            var pamphletRenderer = pamphlet.GetComponent<Renderer>();
            Vector3 pamphletHomePosition = pamphlet.position;
            Quaternion pamphletHomeRotation = pamphlet.rotation;
            Vector3 pamphletHomeContactPoint = pamphletHomePosition + Vector3.up *
                (pamphletRenderer != null ? pamphletRenderer.bounds.extents.y + 0.005f : 0.02f);
            bool carryingPamphlet = false;

            Vector3 pamphletCenter = pamphletRenderer != null ? pamphletRenderer.bounds.center : pamphlet.position;
            Vector3 desiredContactPoint = pamphletRenderer != null
                ? new Vector3(pamphletCenter.x, pamphletRenderer.bounds.max.y + 0.005f, pamphletCenter.z)
                : pamphletCenter + Vector3.up * deskClearance;
            Vector3 pickupTarget = desiredContactPoint;
            if (gripperContactRenderers.Count > 0)
                pickupTarget -= gripperLink.TransformDirection(contactOffsetLocal);
            // 원본: Vector3.back (데스크 → Reachy 쪽) = Reachy 의 -forward
            Vector3 rearStageTarget = pickupTarget - transform.forward * 0.20f + Vector3.down * 0.05f;
            yield return MoveArmToWorldTarget(rearStageTarget, 1.5f);
            yield return new WaitForSeconds(0.45f);
            yield return MoveArmToWorldTarget(pickupTarget, 4.5f);
            yield return new WaitForSeconds(0.3f);

            Vector3 gripperContactPoint = GetGripperContactPoint();
            Vector3 contactPoint = pamphletRenderer != null ? pamphletRenderer.bounds.ClosestPoint(gripperContactPoint) : pamphlet.position;
            float pickupGap = Vector3.Distance(gripperContactPoint, contactPoint);
            if (pickupGap > pickupDistance)
            {
                Debug.LogWarning($"[Reachy 2] Pickup failed: gap {pickupGap:F3} m", this);
                LastResult = "집기 실패 (IK)";
                yield return ReturnAfterFailedPickup();
                yield break;
            }

            pamphlet.position += gripperContactPoint - contactPoint;
            pamphlet.SetParent(gripperLink, true);
            carryingPamphlet = true;
            if (amazingHand == null) SetTarget("r_hand_virtual_gripper_link", 3f);

            Vector3 lifted = GetGripperContactPoint() + Vector3.up * 0.24f;
            yield return MoveArmToWorldTarget(lifted, 2.0f, useContactPoint: true);
            yield return MoveArmToWorldTarget(automaticVisitor.ReceivingPosition, 4.5f, useContactPoint: true);

            yield return automaticVisitor.ReachForPamphlet(pamphlet);
            if (automaticVisitor.TryTakePamphlet(pamphlet))
            {
                if (amazingHand == null) SetTarget("r_hand_virtual_gripper_link", -135f);
                carryingPamphlet = false;
                HandedOver++;
                LastResult = "전달 성공 (IK, 무리 " + (automaticVisitor.GroupId + 1) + ")";
            }

            if (carryingPamphlet)
            {
                Vector3 stackTarget = pamphletHomeContactPoint;
                if (gripperContactRenderers.Count > 0) stackTarget -= gripperLink.TransformDirection(contactOffsetLocal);
                yield return MoveArmToWorldTarget(stackTarget + Vector3.up * 0.15f, 3.5f);
                yield return MoveArmToWorldTarget(stackTarget, 2.0f);
                if (amazingHand == null) SetTarget("r_hand_virtual_gripper_link", -135f);
                pamphlet.SetParent(null, true);
                pamphlet.SetPositionAndRotation(pamphletHomePosition, pamphletHomeRotation);
                carryingPamphlet = false;
                LastResult = "전달 실패 — 종이를 데스크에 되돌림";
            }

            yield return MoveToPose(new Dictionary<string, float>
            {
                { "r_shoulder_first_link", 0f }, { "r_shoulder_ball_link", 0f },
                { "r_elbow_first_link", 0f }, { "r_elbow_ball_link", -90f },
                { "r_wrist_dummy_link1", 0f }, { "r_wrist_dummy_link2", 0f },
                { "r_wrist_link", 0f }, { "r_hand_virtual_gripper_link", -135f }
            });
            yield return MoveToPose(new Dictionary<string, float>
            {
                { "r_shoulder_first_link", 0f }, { "r_shoulder_ball_link", 0f },
                { "r_elbow_first_link", 0f }, { "r_elbow_ball_link", 0f },
                { "r_wrist_dummy_link1", 0f }, { "r_wrist_dummy_link2", 0f },
                { "r_wrist_link", 0f }, { "r_hand_virtual_gripper_link", 0f }
            });

            completed = automaticVisitor.HasPamphlet;
            routine = null;
            if (!automaticVisitor.HasPamphlet) automaticVisitor.HandoverFailed();
        }

        internal Vector3 GetGripperContactPoint()
        {
            if (gripperContactRenderers.Count == 0)
                return gripperLink != null ? gripperLink.position : transform.position;
            Vector3 sum = Vector3.zero;
            foreach (var renderer in gripperContactRenderers) sum += renderer.bounds.center;
            return sum / gripperContactRenderers.Count;
        }

        private IEnumerator ReturnAfterFailedPickup()
        {
            yield return MoveToPose(new Dictionary<string, float>
            {
                { "r_shoulder_first_link", 0f }, { "r_shoulder_ball_link", 0f },
                { "r_elbow_first_link", 0f }, { "r_elbow_ball_link", 0f },
                { "r_wrist_dummy_link1", 0f }, { "r_wrist_dummy_link2", 0f },
                { "r_wrist_link", 0f }, { "r_hand_virtual_gripper_link", -135f }
            });
            completed = false;
            routine = null;
            if (automaticVisitor != null) automaticVisitor.HandoverFailed();
        }

        private IEnumerator MoveArmToWorldTarget(Vector3 target, float duration, bool useContactPoint = false)
        {
            string[] ikJoints = { "r_shoulder_first_link", "r_shoulder_ball_link", "r_elbow_first_link", "r_elbow_ball_link" };

            float endTime = Time.time + duration;
            while (Time.time < endTime)
            {
                Vector3 contact = useContactPoint ? GetGripperContactPoint() : gripperLink.position;
                Vector3 error = target - contact;
                if (error.magnitude <= 0.035f) break;

                foreach (string jointName in ikJoints)
                {
                    if (!joints.TryGetValue(jointName, out var body)) continue;
                    Vector3 axisWorld = body.transform.TransformDirection(LocalJointAxis(jointName)).normalized;
                    if (useContactPoint)
                    {
                        axisWorld = body.transform.TransformDirection(body.anchorRotation * Vector3.right).normalized;
                        contact = GetGripperContactPoint();
                        error = target - contact;
                    }
                    Vector3 lever = contact - body.transform.position;
                    Vector3 jacobianColumn = Vector3.Cross(axisWorld, lever);
                    float denominator = Vector3.Dot(jacobianColumn, jacobianColumn);
                    if (denominator < 0.000001f) continue;

                    float deltaRadians = Vector3.Dot(error, jacobianColumn) / denominator;
                    deltaRadians = Mathf.Clamp(deltaRadians * 0.16f, -0.05f, 0.05f);
                    SetTarget(jointName, CurrentTarget(jointName) + deltaRadians * Mathf.Rad2Deg);
                    yield return new WaitForFixedUpdate();
                }
                yield return null;
            }
        }

        private static Vector3 LocalJointAxis(string jointName)
        {
            switch (jointName)
            {
                case "r_shoulder_first_link": return new Vector3(1f, 0f, 0f);
                case "r_shoulder_ball_link": return new Vector3(0f, 0f, -1f);
                case "r_elbow_first_link": return new Vector3(0f, -1f, 0f);
                case "r_elbow_ball_link": return new Vector3(1f, 0f, 0f);
                default: return Vector3.right;
            }
        }

        private IEnumerator MoveToPose(Dictionary<string, float> pose)
        {
            var start = new Dictionary<string, float>();
            foreach (var pair in pose) start[pair.Key] = CurrentTarget(pair.Key);
            float elapsed = 0f;
            while (elapsed < poseDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / poseDuration));
                foreach (var pair in pose) SetTarget(pair.Key, Mathf.Lerp(start[pair.Key], pair.Value, t));
                yield return null;
            }
        }

        private float CurrentTarget(string name) { return targets.TryGetValue(name, out var target) ? target : 0f; }

        private void SetTarget(string name, float target)
        {
            if (!joints.TryGetValue(name, out var body))
            {
                Debug.LogWarning($"[Reachy 2] Handover joint not found: {name}", this);
                return;
            }
            targets[name] = target;
            if (officialController != null)
            {
                officialController.HandleCommand(new Dictionary<string, float> { { MotorNameFor(name), target } });
                return;
            }
            var drive = body.xDrive;
            drive.target = Mathf.Clamp(target, drive.lowerLimit, drive.upperLimit);
            body.xDrive = drive;
        }

        private static string MotorNameFor(string linkName)
        {
            switch (linkName)
            {
                case "r_shoulder_first_link": return "r_arm_shoulder_axis_1";
                case "r_shoulder_ball_link": return "r_arm_shoulder_axis_2";
                case "r_elbow_first_link": return "r_arm_elbow_axis_1";
                case "r_elbow_ball_link": return "r_arm_elbow_axis_2";
                case "r_wrist_dummy_link1": return "r_arm_wrist_roll";
                case "r_wrist_dummy_link2": return "r_arm_wrist_pitch";
                case "r_wrist_link": return "r_arm_wrist_yaw";
                case "r_hand_virtual_gripper_link": return "r_hand";
                default: return linkName;
            }
        }
    }
}

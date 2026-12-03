// DCS 판 ExhibitionVisitorModel (원본: Reachy2_Exhibition cs17, Assets/ExhibitionLayout/ExhibitionVisitorModel.cs)
//   Mixamo X Bot 관람객: 걷기/서기 애니메이션, 키 1.50~1.91 m, 상의 색, 팜플렛 받으려고 왼팔 뻗기(2관절 IK),
//   손가락 끝이 종이에 실제로 닿아야(10 cm 이내) 받음, 받은 뒤 종이 배율 유지.
//   바뀐 점
//     - 원본 맵 좌표·방향 → ReachyStation 기준 (데스크를 바라보는 방향 = FacingDesk)
//     - 화면 반반(로봇 눈 | 관람객 시점) 카메라는 ReachyViewController 가 [5] 키로 켤 때만 만든다
//       (원본은 Play 하면 항상 화면을 반으로 나눠서 ARI 화면을 덮었음)
//     - 상의 색: 원본의 Built-in 표면 셰이더 대신 URP Lit 재질 2개 (상체 뼈대 가중치로 삼각형을 나눔)
//     - (2026-11-30) 사람끼리 통과하던 문제: All 목록에 등록 → CrowdSeparation 이 매 프레임 겹침을 풀어 줌
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Reachy2Controller;

namespace ReachyExhibition
{
    [RequireComponent(typeof(CapsuleCollider))]
    public sealed class ExhibitionVisitorModel : MonoBehaviour
    {
        private const string ModelPath = "ReachyExhibition/Visitor_Xbot";
        private const float Height = 1.75f;
        public float PersonHeight { get; private set; } = Height;
        public Color TorsoColor { get; private set; } = Color.white;
        private readonly List<UnityEngine.Object> appearanceAssets = new List<UnityEngine.Object>();
        private const float Speed = 1.35f;
        private const float TakeDistance = 0.10f;
        private Reachy2PamphletHandoverTest handover;

        private Animation visitorAnimation;
        private Transform spine, upperArm, forearm, hand, grip, head;
        private Transform carryAnchor;
        private Vector3 followVelocity;
        private bool atDesk;
        private bool approachingDesk = true;
        private Transform offeredPamphlet;
        private float reachWeight;
        private bool handoverFailed;

        public bool HasPamphlet { get; private set; }
        public bool DatasetReady { get; private set; }
        public Transform Head => head;
        public ExhibitionCrowd Crowd;
        public int CrowdId;
        public int GroupId;
        public bool AtDesk => atDesk;
        public bool HandoverHasFailed => handoverFailed;

        /// <summary>씬의 Reachy 관람객 전부 — CrowdSeparation 이 사람끼리 겹치지 않게 할 때 씀</summary>
        public static readonly List<ExhibitionVisitorModel> All = new List<ExhibitionVisitorModel>();
        private void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        private void OnDisable() { All.Remove(this); }

        internal void ConfigureCrowd(ExhibitionCrowd crowd, int id, Reachy2PamphletHandoverTest service)
        { Crowd = crowd; CrowdId = id; handover = service; }

        internal void FollowGroup(Vector3 target)
        {
            if (!DatasetReady) return;
            Vector3 delta = target - transform.position;
            delta.y = 0;
            bool moving = delta.magnitude > 0.16f;
            visitorAnimation.CrossFade(moving ? "walk" : "idle", 0.15f);
            if (!moving) { followVelocity = Vector3.zero; return; }
            Vector3 next = Vector3.SmoothDamp(transform.position, target, ref followVelocity, 0.28f, Speed, Time.deltaTime);
            Vector3 motion = next - transform.position;
            motion.y = 0f;
            if (motion.sqrMagnitude > 0.000001f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(motion), 120f * Time.deltaTime);
            transform.position = new Vector3(next.x, target.y, next.z);
        }

        internal void FaceDesk()
        {
            var station = ReachyStation.Active;
            transform.rotation = station != null ? station.FacingDesk : Quaternion.LookRotation(Vector3.back);
            approachingDesk = false; atDesk = true;
        }
        internal void Face(Vector3 worldDirection)
        {
            worldDirection.y = 0f;
            if (worldDirection.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(worldDirection.normalized, Vector3.up);
        }
        internal void LeaveDesk() { atDesk = false; approachingDesk = false; }

        // DCS: 키 작은 관람객도 손이 ARI 카운터(0.94 m) 위에 오도록 ReachyStation.MinReceiveHeight 아래로 내려가지 않게 함
        internal Vector3 ReceivingPosition => transform.position + transform.forward * 0.65f
            - transform.right * 0.20f + Vector3.up * Mathf.Max(1.04f * PersonHeight / Height,
                ReachyStation.Active != null ? ReachyStation.Active.MinReceiveHeight - transform.position.y : 0f);

        private IEnumerator Start()
        {
            var prefab = Resources.Load<GameObject>(ModelPath);
            if (prefab == null) { Debug.LogError("Visitor_Xbot.fbx could not be loaded.", this); yield break; }

            var mount = new GameObject("Visitor Model").transform;
            mount.SetParent(transform, false);
            var model = Instantiate(prefab, mount, false);
            var clips = Resources.LoadAll<AnimationClip>(ModelPath);
            visitorAnimation = model.GetComponentInChildren<Animation>();
            if (visitorAnimation == null) visitorAnimation = model.AddComponent<Animation>();
            if (!AddClip(clips, "idle") || !AddClip(clips, "walk"))
            {
                Debug.LogError("Visitor_Xbot requires its idle and walk clips.", this);
                yield break;
            }
            visitorAnimation.cullingType = AnimationCullingType.AlwaysAnimate;
            visitorAnimation.Play("idle");
            visitorAnimation.Sample();

            var bones = model.GetComponentsInChildren<Transform>();
            head = bones.FirstOrDefault(bone => bone.name.EndsWith(":Head", StringComparison.Ordinal));
            spine = bones.FirstOrDefault(bone => bone.name.EndsWith(":Spine", StringComparison.Ordinal));
            upperArm = bones.FirstOrDefault(bone => bone.name.EndsWith(":LeftArm", StringComparison.Ordinal));
            forearm = bones.FirstOrDefault(bone => bone.name.EndsWith(":LeftForeArm", StringComparison.Ordinal));
            hand = bones.FirstOrDefault(bone => bone.name.EndsWith(":LeftHand", StringComparison.Ordinal));
            if (upperArm == null || forearm == null || hand == null || handover == null)
            {
                Debug.LogError("Visitor hand bones or Reachy handover component are missing.", this);
                yield break;
            }

            var middleFinger = bones.FirstOrDefault(bone => bone.name.EndsWith(":LeftHandMiddle1", StringComparison.Ordinal));
            grip = new GameObject("Pamphlet Grip").transform;
            grip.SetParent(hand, false);
            // FBX bones carry import scaling and animation scale curves. Keep the carried prop under the unscaled actor root.
            carryAnchor = new GameObject("Pamphlet carry anchor - world scale").transform;
            carryAnchor.SetParent(transform, false);
            if (middleFinger != null) grip.position = Vector3.Lerp(hand.position, middleFinger.position, 0.8f);
            var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>();
            foreach (var skin in skins) skin.updateWhenOffscreen = true;
            yield return null;
            if (skins.Length == 0) yield break;
            float bottom = skins.Min(skin => skin.bounds.min.y);
            float top = skins.Max(skin => skin.bounds.max.y);
            if (top - bottom < 0.001f) yield break;
            PersonHeight = UnityEngine.Random.Range(1.50f, 1.91f);
            float scale = PersonHeight / (top - bottom);
            mount.localScale = Vector3.one * scale;
            mount.localPosition = Vector3.down * ((bottom - transform.position.y) * scale);
            var capsule = GetComponent<CapsuleCollider>();
            capsule.height = PersonHeight;
            capsule.center = Vector3.up * PersonHeight * 0.5f;
            ColorTorso(skins);
            DatasetReady = true;
            if (Crowd != null) yield return Crowd.Visit(this);
        }

        private bool AddClip(AnimationClip[] clips, string name)
        {
            var clip = clips.FirstOrDefault(candidate => candidate.legacy &&
                candidate.name.EndsWith("|" + name, StringComparison.OrdinalIgnoreCase));
            if (clip == null) return false;
            visitorAnimation.AddClip(clip, name);
            visitorAnimation[name].wrapMode = WrapMode.Loop;
            return true;
        }

        internal IEnumerator ReachForPamphlet(Transform pamphlet)
        {
            offeredPamphlet = pamphlet;
            for (float elapsed = 0f; elapsed < 0.7f; elapsed += Time.deltaTime)
            {
                reachWeight = Mathf.Clamp01(elapsed / 0.6f);
                yield return null;
            }
            // Take a small step toward the offered sheet for different arm lengths.
            // Actual fingertip contact is still required before ownership changes.
            Vector3 start = transform.position;
            float end = Time.time + 1.2f;
            while (Time.time < end)
            {
                var surface = pamphlet.GetComponent<Renderer>();
                Vector3 point = surface != null ? surface.bounds.ClosestPoint(grip.position) : pamphlet.position;
                if (Vector3.Distance(point, grip.position) <= TakeDistance * 0.75f) break;
                Vector3 step = Vector3.ProjectOnPlane(point - grip.position, Vector3.up);
                Vector3 goal = start + Vector3.ClampMagnitude(transform.position + step - start, 0.30f);
                transform.position = Vector3.MoveTowards(transform.position, goal, 0.28f * Time.deltaTime);
                yield return null;
            }
        }

        internal bool TryTakePamphlet(Transform pamphlet)
        {
            var surface = pamphlet.GetComponent<Renderer>();
            Vector3 contact = surface != null ? surface.bounds.ClosestPoint(grip.position) : pamphlet.position;
            float gap = Vector3.Distance(grip.position, contact);
            offeredPamphlet = null;
            reachWeight = 0f;
            if (gap > TakeDistance)
            {
                Debug.LogWarning($"[Exhibition] Visitor could not reach the pamphlet ({gap:F3} m gap).", this);
                return false;
            }
            pamphlet.position += grip.position - contact;
            carryAnchor.SetPositionAndRotation(grip.position, grip.rotation);
            pamphlet.SetParent(carryAnchor, true);
            pamphlet.localScale = handover.PaperWorldScale;
            HasPamphlet = true;
            Debug.Log("[Exhibition] Visitor " + CrowdId + " received the pamphlet.", this);
            return true;
        }

        internal void HandoverFailed()
        {
            handoverFailed = true;
            Debug.LogWarning("[Exhibition] Handover did not complete. Visitor is waiting at the desk.", this);
        }

        /// <summary>관람객 1인칭 카메라 자세 (원본 LateUpdate 의 시점 계산 그대로): 데스크로 오는 동안·데스크에서는 Reachy 를 봄</summary>
        internal void PovPose(out Vector3 position, out Quaternion rotation, out float fieldOfView)
        {
            Vector3 eye = head != null ? head.position + Vector3.up * 0.06f : transform.position + Vector3.up * 1.62f;
            position = eye + transform.forward * 0.16f;
            Vector3 forward = transform.forward - Vector3.up * 0.12f;
            fieldOfView = 65f;
            if (handover != null && (approachingDesk || atDesk))
            {
                Vector3 reachy = handover.transform.position + Vector3.up * 1.05f - position;
                float distanceToReachy = Vector3.ProjectOnPlane(reachy, Vector3.up).magnitude;
                fieldOfView = Mathf.SmoothStep(47f, 26f, Mathf.InverseLerp(3f, 16f, distanceToReachy));
                forward = atDesk ? reachy : Vector3.Slerp(forward.normalized, reachy.normalized, 0.82f);
            }
            rotation = Quaternion.LookRotation(forward);
        }

        private void OnDestroy()
        {
            foreach (var asset in appearanceAssets) if (asset != null) Destroy(asset);
        }

        private void ColorTorso(SkinnedMeshRenderer[] skins)
        {
            TorsoColor = Color.HSVToRGB(UnityEngine.Random.value, UnityEngine.Random.Range(0.45f, 0.85f), UnityEngine.Random.Range(0.45f, 0.9f));
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) return;
            var baseMaterial = new Material(lit) { name = "Visitor base" };
            baseMaterial.SetColor("_BaseColor", new Color(0.82f, 0.82f, 0.82f));
            baseMaterial.SetFloat("_Smoothness", 0.22f);
            var torsoMaterial = new Material(lit) { name = "Visitor torso" };
            torsoMaterial.SetColor("_BaseColor", TorsoColor);
            torsoMaterial.SetFloat("_Smoothness", 0.22f);
            appearanceAssets.Add(baseMaterial);
            appearanceAssets.Add(torsoMaterial);
            foreach (var skin in skins)
            {
                if (skin.sharedMesh == null || !skin.sharedMesh.isReadable) continue;
                var mesh = Instantiate(skin.sharedMesh);
                appearanceAssets.Add(mesh);
                var weights = mesh.boneWeights;
                var torso = new float[mesh.vertexCount];
                for (int i = 0; i < torso.Length && i < weights.Length; i++)
                {
                    var w = weights[i];
                    torso[i] = TorsoWeight(skin, w.boneIndex0, w.weight0) + TorsoWeight(skin, w.boneIndex1, w.weight1)
                        + TorsoWeight(skin, w.boneIndex2, w.weight2) + TorsoWeight(skin, w.boneIndex3, w.weight3);
                }
                var baseTris = new List<int>();
                var torsoTris = new List<int>();
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    var tris = mesh.GetTriangles(sub);
                    for (int t = 0; t + 2 < tris.Length; t += 3)
                    {
                        float w = (torso[tris[t]] + torso[tris[t + 1]] + torso[tris[t + 2]]) / 3f;
                        var list = w >= 0.5f ? torsoTris : baseTris;
                        list.Add(tris[t]); list.Add(tris[t + 1]); list.Add(tris[t + 2]);
                    }
                }
                mesh.subMeshCount = 2;
                mesh.SetTriangles(baseTris, 0);
                mesh.SetTriangles(torsoTris, 1);
                skin.sharedMesh = mesh;
                skin.sharedMaterials = new[] { baseMaterial, torsoMaterial };
            }
        }

        private static float TorsoWeight(SkinnedMeshRenderer skin, int index, float weight)
        {
            if (index >= skin.bones.Length || skin.bones[index] == null) return 0;
            return skin.bones[index].name.Contains("Spine") ? weight : 0;
        }

        private void LateUpdate()
        {
            if (carryAnchor != null && grip != null) carryAnchor.SetPositionAndRotation(grip.position, grip.rotation);
            if (offeredPamphlet == null) return;

            if (spine != null)
                spine.rotation = Quaternion.AngleAxis(34f * reachWeight, transform.right) * spine.rotation;
            var surface = offeredPamphlet.GetComponent<Renderer>();
            Vector3 contact = surface != null ? surface.bounds.ClosestPoint(grip.position) : offeredPamphlet.position;
            Vector3 target = hand.position + (contact - grip.position) * reachWeight;
            Vector3 shoulder = upperArm.position;
            float upperLength = Vector3.Distance(shoulder, forearm.position);
            float lowerLength = Vector3.Distance(forearm.position, hand.position);
            Vector3 delta = target - shoulder;
            if (delta.sqrMagnitude < 0.0001f || upperLength < 0.01f || lowerLength < 0.01f) return;

            Vector3 axis = delta.normalized;
            float distance = Mathf.Clamp(delta.magnitude, Mathf.Abs(upperLength - lowerLength) + 0.001f, upperLength + lowerLength - 0.001f);
            Vector3 bend = Vector3.ProjectOnPlane(Vector3.down, axis).normalized;
            float along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2f * distance);
            Vector3 elbow = shoulder + axis * along + bend * Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));
            upperArm.rotation = Quaternion.FromToRotation(forearm.position - shoulder, elbow - shoulder) * upperArm.rotation;
            forearm.rotation = Quaternion.FromToRotation(hand.position - forearm.position, target - forearm.position) * forearm.rotation;
        }
    }
}

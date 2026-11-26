// ARI Unity Lab - URDF 시각 모델 로더 (Unity URDF Importer 없이 동작)
//
// URDF Importer 로 가져오면 환경에 따라 팔/손 링크가 빠지는 문제가 있어, 실습에 필요한
// "보이는 모델"만 직접 만든다. 물리(ArticulationBody)는 만들지 않는다 (실습은 운동학적 이동).
//   - ari.urdf 의 link / joint / visual 을 읽어 링크 이름 그대로 GameObject 계층을 만든다
//   - STL 을 직접 읽어 Mesh 에셋으로 저장 (_generated 폴더, 32bit index 라 분할 없음)
//   - 좌표 변환은 URDF Importer 와 동일: 위치 (x,y,z)->(-y,z,x), 회전 쿼터니언 (x,y,z,w)->(y,-z,-x,w)
// 메뉴: ARI Lab > 2-a. 아리 로봇 불러오기
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ARILab.EditorTools
{
    public static class ARIUrdfLoader
    {
        /// <summary>ari.urdf 의 에셋 경로. 패키지 폴더를 Assets 어디에 두어도 찾는다 (Assets/ARI_Unity_Lab/… 또는 Assets/URDF/…)</summary>
        public static string DefaultUrdfPath
        {
            get
            {
                string[] hits = Directory.GetFiles(Application.dataPath, "ari.urdf", SearchOption.AllDirectories);
                if (hits.Length == 0) return "Assets/ARI_Unity_Lab/URDF/ari/ari.urdf";
                string p = hits[0].Replace('\\', '/');
                return "Assets" + p.Substring(Application.dataPath.Length);
            }
        }

        /// <summary>패키지 루트 에셋 폴더 (URDF 폴더의 부모). 예: Assets/ARI_Unity_Lab 또는 Assets</summary>
        public static string PackageRoot
        {
            get
            {
                string u = DefaultUrdfPath;                      // .../URDF/ari/ari.urdf
                int i = u.LastIndexOf("/URDF/");
                return i > 0 ? u.Substring(0, i) : "Assets";
            }
        }

        class VisualInfo
        {
            public Vector3 xyz, rpy;
            public string meshFile;
            public Vector3 meshScale = Vector3.one;
            public string primitive; // box / cylinder / sphere
            public Vector3 size;
            public float radius, length;
            public Color color = new Color(0.85f, 0.85f, 0.85f, 1f);
        }

        class JointInfo
        {
            public string name, parent, child;
            public Vector3 xyz, rpy;
        }

        // ---------------------------------------------------------------- 수학 (ROS -> Unity)
        static Vector3 RosToUnity(Vector3 v) { return new Vector3(-v.y, v.z, v.x); }

        static Quaternion RpyToUnity(Vector3 rpy)
        {
            double r = rpy.x, p = rpy.y, y = rpy.z;
            double cr = Math.Cos(r / 2), sr = Math.Sin(r / 2);
            double cp = Math.Cos(p / 2), sp = Math.Sin(p / 2);
            double cy = Math.Cos(y / 2), sy = Math.Sin(y / 2);
            // ROS: q = qz(yaw) * qy(pitch) * qx(roll)
            double qw = cr * cp * cy + sr * sp * sy;
            double qx = sr * cp * cy - cr * sp * sy;
            double qy = cr * sp * cy + sr * cp * sy;
            double qz = cr * cp * sy - sr * sp * cy;
            return new Quaternion((float)qy, (float)-qz, (float)-qx, (float)qw);
        }

        static Vector3 ParseVec(string s, Vector3 def)
        {
            if (string.IsNullOrEmpty(s)) return def;
            var parts = s.Split(new[] { ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3) return def;
            return new Vector3(
                float.Parse(parts[0], CultureInfo.InvariantCulture),
                float.Parse(parts[1], CultureInfo.InvariantCulture),
                float.Parse(parts[2], CultureInfo.InvariantCulture));
        }

        static Color ParseColor(string s)
        {
            var parts = s.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            var c = new Color(0.85f, 0.85f, 0.85f, 1f);
            if (parts.Length >= 3)
            {
                c.r = float.Parse(parts[0], CultureInfo.InvariantCulture);
                c.g = float.Parse(parts[1], CultureInfo.InvariantCulture);
                c.b = float.Parse(parts[2], CultureInfo.InvariantCulture);
            }
            c.a = 1f;
            return c;
        }

        static void ReadOrigin(XmlNode parent, out Vector3 xyz, out Vector3 rpy)
        {
            xyz = Vector3.zero; rpy = Vector3.zero;
            var o = parent.SelectSingleNode("origin");
            if (o == null || o.Attributes == null) return;
            var a = o.Attributes["xyz"]; if (a != null) xyz = ParseVec(a.Value, Vector3.zero);
            var b = o.Attributes["rpy"]; if (b != null) rpy = ParseVec(b.Value, Vector3.zero);
        }

        // ---------------------------------------------------------------- 메인
        public static GameObject Load(string urdfAssetPath)
        {
            if (!File.Exists(urdfAssetPath))
            {
                EditorUtility.DisplayDialog("ARI Lab", "URDF 파일이 없습니다: " + urdfAssetPath, "OK");
                return null;
            }
            string urdfDir = Path.GetDirectoryName(urdfAssetPath).Replace('\\', '/');
            string genDir = urdfDir + "/_generated";
            if (!AssetDatabase.IsValidFolder(genDir)) AssetDatabase.CreateFolder(urdfDir, "_generated");

            var doc = new XmlDocument();
            doc.Load(urdfAssetPath);
            var robot = doc.SelectSingleNode("robot");
            string robotName = robot.Attributes["name"] != null ? robot.Attributes["name"].Value : "robot";

            // 이름 있는 재질 (최상위 <material>)
            var namedColors = new Dictionary<string, Color>();
            foreach (XmlNode m in robot.SelectNodes("material"))
            {
                var colorNode = m.SelectSingleNode("color");
                if (m.Attributes["name"] != null && colorNode != null && colorNode.Attributes["rgba"] != null)
                    namedColors[m.Attributes["name"].Value] = ParseColor(colorNode.Attributes["rgba"].Value);
            }

            // 링크와 visual
            var links = new Dictionary<string, List<VisualInfo>>();
            var linkOrder = new List<string>();
            foreach (XmlNode l in robot.SelectNodes("link"))
            {
                string name = l.Attributes["name"].Value;
                var visuals = new List<VisualInfo>();
                foreach (XmlNode v in l.SelectNodes("visual"))
                {
                    var vi = new VisualInfo();
                    ReadOrigin(v, out vi.xyz, out vi.rpy);
                    var geom = v.SelectSingleNode("geometry");
                    if (geom == null) continue;
                    var mesh = geom.SelectSingleNode("mesh");
                    var box = geom.SelectSingleNode("box");
                    var cyl = geom.SelectSingleNode("cylinder");
                    var sph = geom.SelectSingleNode("sphere");
                    if (mesh != null)
                    {
                        vi.meshFile = mesh.Attributes["filename"].Value;
                        if (mesh.Attributes["scale"] != null) vi.meshScale = ParseVec(mesh.Attributes["scale"].Value, Vector3.one);
                    }
                    else if (box != null) { vi.primitive = "box"; vi.size = ParseVec(box.Attributes["size"].Value, Vector3.one * 0.1f); }
                    else if (cyl != null)
                    {
                        vi.primitive = "cylinder";
                        vi.radius = float.Parse(cyl.Attributes["radius"].Value, CultureInfo.InvariantCulture);
                        vi.length = float.Parse(cyl.Attributes["length"].Value, CultureInfo.InvariantCulture);
                    }
                    else if (sph != null)
                    {
                        vi.primitive = "sphere";
                        vi.radius = float.Parse(sph.Attributes["radius"].Value, CultureInfo.InvariantCulture);
                    }
                    else continue;

                    var mat = v.SelectSingleNode("material");
                    if (mat != null)
                    {
                        var colorNode = mat.SelectSingleNode("color");
                        if (colorNode != null && colorNode.Attributes["rgba"] != null) vi.color = ParseColor(colorNode.Attributes["rgba"].Value);
                        else if (mat.Attributes["name"] != null && namedColors.ContainsKey(mat.Attributes["name"].Value)) vi.color = namedColors[mat.Attributes["name"].Value];
                    }
                    visuals.Add(vi);
                }
                links[name] = visuals;
                linkOrder.Add(name);
            }

            // 조인트
            var joints = new List<JointInfo>();
            var childSet = new HashSet<string>();
            foreach (XmlNode j in robot.SelectNodes("joint"))
            {
                var ji = new JointInfo();
                ji.name = j.Attributes["name"].Value;
                ji.parent = j.SelectSingleNode("parent").Attributes["link"].Value;
                ji.child = j.SelectSingleNode("child").Attributes["link"].Value;
                ReadOrigin(j, out ji.xyz, out ji.rpy);
                joints.Add(ji);
                childSet.Add(ji.child);
            }
            string rootLink = null;
            foreach (var n in linkOrder) if (!childSet.Contains(n)) { rootLink = n; break; }
            if (rootLink == null) { Debug.LogError("[ARI Lab] 루트 링크를 찾지 못했습니다."); return null; }

            // 계층 만들기
            var root = new GameObject(robotName);
            var linkObjs = new Dictionary<string, Transform>();
            var rootT = new GameObject(rootLink).transform;
            rootT.SetParent(root.transform, false);
            linkObjs[rootLink] = rootT;
            // 부모가 먼저 만들어지도록 반복
            var pending = new List<JointInfo>(joints);
            int guard = 0;
            while (pending.Count > 0 && guard++ < 1000)
            {
                for (int i = pending.Count - 1; i >= 0; i--)
                {
                    var ji = pending[i];
                    if (!linkObjs.ContainsKey(ji.parent)) continue;
                    var t = new GameObject(ji.child).transform;
                    t.SetParent(linkObjs[ji.parent], false);
                    t.localPosition = RosToUnity(ji.xyz);
                    t.localRotation = RpyToUnity(ji.rpy);
                    linkObjs[ji.child] = t;
                    pending.RemoveAt(i);
                }
            }

            // 재질 캐시
            var matCache = new Dictionary<Color, Material>();
            var meshCache = new Dictionary<string, Mesh>();
            int meshCount = 0, skipped = 0;
            foreach (var kv in links)
            {
                Transform lt;
                if (!linkObjs.TryGetValue(kv.Key, out lt)) continue;
                int idx = 0;
                foreach (var vi in kv.Value)
                {
                    var vt = new GameObject(kv.Key + "_visual" + (idx++)).transform;
                    vt.SetParent(lt, false);
                    vt.localPosition = RosToUnity(vi.xyz);
                    vt.localRotation = RpyToUnity(vi.rpy);
                    Material mat = GetMaterial(vi.color, genDir, matCache);

                    if (vi.meshFile != null)
                    {
                        string path = ResolvePackagePath(vi.meshFile, urdfDir);
                        if (path.ToLowerInvariant().EndsWith(".stl"))
                        {
                            Mesh m = GetStlMesh(path, vi.meshScale, genDir, meshCache);
                            if (m == null) { skipped++; continue; }
                            vt.gameObject.AddComponent<MeshFilter>().sharedMesh = m;
                            vt.gameObject.AddComponent<MeshRenderer>().sharedMaterial = mat;
                            meshCount++;
                        }
                        else
                        {
                            // DAE(카메라 모델)는 크기가 작고 축 변환이 달라 생략
                            skipped++;
                        }
                    }
                    else
                    {
                        GameObject prim = null;
                        if (vi.primitive == "box")
                        {
                            prim = GameObject.CreatePrimitive(PrimitiveType.Cube);
                            prim.transform.localScale = new Vector3(vi.size.y, vi.size.z, vi.size.x);
                        }
                        else if (vi.primitive == "cylinder")
                        {
                            prim = GameObject.CreatePrimitive(PrimitiveType.Cylinder); // Unity 원기둥은 y 축, 높이 2
                            prim.transform.localScale = new Vector3(vi.radius * 2f, vi.length * 0.5f, vi.radius * 2f);
                        }
                        else if (vi.primitive == "sphere")
                        {
                            prim = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                            prim.transform.localScale = Vector3.one * vi.radius * 2f;
                        }
                        if (prim != null)
                        {
                            UnityEngine.Object.DestroyImmediate(prim.GetComponent<Collider>());
                            prim.transform.SetParent(vt, false);
                            prim.GetComponent<Renderer>().sharedMaterial = mat;
                            meshCount++;
                        }
                    }
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[ARI Lab] URDF 로드 완료: 링크 " + linkObjs.Count + "개, 시각 메쉬 " + meshCount + "개" + (skipped > 0 ? ", 건너뜀 " + skipped + "개" : "")
                      + "  (팔 링크: " + (linkObjs.ContainsKey("arm_left_4_link") && linkObjs.ContainsKey("arm_right_4_link") ? "있음" : "없음") + ")");
            return root;
        }

        static string ResolvePackagePath(string filename, string urdfDir)
        {
            string p = filename;
            if (p.StartsWith("package://")) p = p.Substring("package://".Length);
            else if (p.StartsWith("file://")) p = p.Substring("file://".Length);
            return (urdfDir + "/" + p).Replace('\\', '/');
        }

        static Material GetMaterial(Color c, string genDir, Dictionary<Color, Material> cache)
        {
            Material m;
            if (cache.TryGetValue(c, out m)) return m;
            string name = "ari_mat_" + ColorUtility.ToHtmlStringRGB(c);
            string path = genDir + "/" + name + ".mat";
            m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                Shader sh = null;
                if (GraphicsSettings.currentRenderPipeline != null) sh = Shader.Find("Universal Render Pipeline/Lit");
                if (sh == null) sh = Shader.Find("Standard");
                m = new Material(sh);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
                if (m.HasProperty("_Color")) m.SetColor("_Color", c);
                AssetDatabase.CreateAsset(m, path);
            }
            cache[c] = m;
            return m;
        }

        static Mesh GetStlMesh(string assetPath, Vector3 rosScale, string genDir, Dictionary<string, Mesh> cache)
        {
            string key = assetPath + "|" + rosScale;
            Mesh mesh;
            if (cache.TryGetValue(key, out mesh)) return mesh;

            string tag = (rosScale.x < 0 ? "mx" : "") + (rosScale.y < 0 ? "my" : "") + (rosScale.z < 0 ? "mz" : "");
            string meshName = Path.GetFileNameWithoutExtension(assetPath) + (tag.Length > 0 ? "_" + tag : "");
            if (Mathf.Abs(Mathf.Abs(rosScale.x) - 1f) > 1e-4f || Mathf.Abs(Mathf.Abs(rosScale.y) - 1f) > 1e-4f || Mathf.Abs(Mathf.Abs(rosScale.z) - 1f) > 1e-4f)
                meshName += "_s" + rosScale.x.ToString("0.###", CultureInfo.InvariantCulture);
            string outPath = genDir + "/" + meshName + ".asset";

            mesh = AssetDatabase.LoadAssetAtPath<Mesh>(outPath);
            if (mesh != null) { cache[key] = mesh; return mesh; }

            if (!File.Exists(assetPath)) { Debug.LogWarning("[ARI Lab] 메쉬 없음: " + assetPath); return null; }
            byte[] b = File.ReadAllBytes(assetPath);
            var tris = new List<Vector3>();
            bool binary = b.Length >= 84 && 84L + 50L * BitConverter.ToUInt32(b, 80) == b.Length;
            if (binary)
            {
                uint n = BitConverter.ToUInt32(b, 80);
                for (uint i = 0; i < n; i++)
                {
                    int o = 84 + (int)i * 50 + 12; // 법선 12바이트 건너뜀
                    for (int k = 0; k < 3; k++)
                    {
                        int q = o + k * 12;
                        tris.Add(new Vector3(BitConverter.ToSingle(b, q), BitConverter.ToSingle(b, q + 4), BitConverter.ToSingle(b, q + 8)));
                    }
                }
            }
            else
            {
                foreach (var line in File.ReadAllLines(assetPath))
                {
                    var t = line.Trim();
                    if (t.StartsWith("vertex")) tris.Add(ParseVec(t.Substring(6), Vector3.zero));
                }
            }
            if (tris.Count < 3) { Debug.LogWarning("[ARI Lab] 빈 STL: " + assetPath); return null; }

            // 좌표 변환은 반사 변환이라 삼각형 방향이 뒤집힘 → (0,2,1).
            // 거울 스케일(부호 하나가 음수)이면 한 번 더 뒤집힘 → (0,1,2).
            bool mirrored = rosScale.x * rosScale.y * rosScale.z < 0f;
            int count = tris.Count / 3 * 3;
            var verts = new Vector3[count];
            var idx = new int[count];
            for (int i = 0; i < count; i += 3)
            {
                Vector3 a = RosToUnity(Vector3.Scale(tris[i], rosScale));
                Vector3 c1 = RosToUnity(Vector3.Scale(tris[i + 1], rosScale));
                Vector3 c2 = RosToUnity(Vector3.Scale(tris[i + 2], rosScale));
                verts[i] = a;
                if (mirrored) { verts[i + 1] = c1; verts[i + 2] = c2; }
                else { verts[i + 1] = c2; verts[i + 2] = c1; }
                idx[i] = i; idx[i + 1] = i + 1; idx[i + 2] = i + 2;
            }
            mesh = new Mesh();
            mesh.name = meshName;
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.vertices = verts;
            mesh.triangles = idx;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, outPath);
            cache[key] = mesh;
            return mesh;
        }
    }
}

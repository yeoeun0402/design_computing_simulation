// ARI Unity Lab - 렌더 설정 (메뉴 "ARI Lab/8. 렌더 설정 적용")
//   창고 갠트리 팀 문서 "unity_render_settings.md" (Unity 6.6 + URP) 의 2·3장 값을 이 프로젝트에 맞게 적용한다.
//   ① URP 파이프라인 : 주광 그림자 4096, 4단 캐스케이드, Soft Shadow High, HDR, Render Scale 1, SSAO 0.7 / 0.3 / 0.25
//                      ※ 그림자 거리 50 m → 100 m: 전시장(66.5 × 34.1 m)은 창고보다 크고, 탑뷰 카메라가 52 m 높이라 50 m 면 그림자가 사라짐
//   ② 조명 : 주광(해) = 전시장 디자인 값(ARILabMenu.SunEuler · SunColor · SunIntensity: 남서쪽 낮은 각도의 따뜻한 빛) · 그림자 0.9
//            / 보조광 0.35 푸른 흰색(반대편, 그림자 없음) / 바닥 반사광 0.3(아래→위)   (2026-11-16 디자인 반영)
//   ③ 반사 환경 : 코드로 만든 256 px 스튜디오 큐브맵(회색 배경 + 위 소프트박스 + 옆 스트립 + 림) → Reflections = Custom
//      앰비언트 : 같은 큐브맵의 위·옆·아래 평균 × 0.35 (Trilight)
//   ④ 후처리 Global Volume : Tonemapping Neutral, 대비 +15, 채도 +6, Bloom 1.05 / 0.1 / 0.6, Vignette 0.16
//   ⑤ 카메라 : Post Processing 켬, SMAA High, HDR
//   ⑥ 재질 : 금속(선반·레일·프레임·도크) Metallic 0.92 / Smoothness 0.62, 어두운 부품(밝기 < 0.12) 0 / 0.38,
//            로봇 도장면 0 / 0.58. 벽·바닥·다이·가벽은 디자인 자료(흰 무광·노출 콘크리트·벽돌)대로 무광 유지.
//            전시장 디자인 재질(이름 ARI_D_* : 목재 · 석재 · 콘크리트 · 패브릭 · 철재 등)은 메뉴 1 / 1-b 에서 정한 값을 그대로 둔다.
//   문서의 4장(프레임 단위 녹화)·5장(Fusion 정지컷)은 이 메뉴에 포함하지 않는다.
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace ARILab.EditorTools
{
    public static class ARIRenderLook
    {
        const string Folder = "Assets/Rendering";
        const string CubemapPath = Folder + "/ARI_StudioEnvironment.cubemap";
        const string ProfilePath = Folder + "/ARI_PostProcessProfile.asset";

        [MenuItem("ARI Lab/8. 렌더 설정 적용 (조명 · 반사 · 후처리)", false, 8)]
        public static void Apply()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "Rendering");
            var log = new System.Text.StringBuilder("[ARI Lab] 렌더 설정 적용\n");
            ApplyPipeline(log);
            ApplyLights(log);
            var cube = BuildStudioCubemap(log);
            ApplyEnvironment(cube, log);
            ApplyPostProcess(log);
            ApplyCamera(log);
            ApplyMaterials(log);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
            AssetDatabase.SaveAssets();
            Debug.Log(log.ToString());
        }

        // ------------------------------------------------------------ ① URP 파이프라인
        static void Set(SerializedObject so, string prop, int v, System.Text.StringBuilder log)
        {
            var p = so.FindProperty(prop);
            if (p == null) { log.AppendLine("  (없음) " + prop); return; }
            if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = v != 0; else p.intValue = v;
        }

        static void SetF(SerializedObject so, string prop, float v, System.Text.StringBuilder log)
        {
            var p = so.FindProperty(prop);
            if (p == null) { log.AppendLine("  (없음) " + prop); return; }
            p.floatValue = v;
        }

        static void ApplyPipeline(System.Text.StringBuilder log)
        {
            var rp = QualitySettings.renderPipeline != null ? QualitySettings.renderPipeline : GraphicsSettings.defaultRenderPipeline;
            var urp = rp as UniversalRenderPipelineAsset;
            if (urp == null) { log.AppendLine("  URP 파이프라인 에셋을 찾지 못함 → 파이프라인 설정 건너뜀"); return; }
            var so = new SerializedObject(urp);
            Set(so, "m_MainLightShadowmapResolution", 4096, log);
            SetF(so, "m_ShadowDistance", 100f, log);
            Set(so, "m_ShadowCascadeCount", 4, log);
            Set(so, "m_SoftShadowsSupported", 1, log);
            Set(so, "m_SoftShadowQuality", 3, log);     // High
            Set(so, "m_SupportsHDR", 1, log);
            SetF(so, "m_RenderScale", 1f, log);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(urp);
            log.AppendLine("  파이프라인 " + urp.name + ": 그림자 4096 · 100 m · 4단 · Soft High · HDR · Scale 1");

            // SSAO (Renderer Feature)
            var rlist = so.FindProperty("m_RendererDataList");
            int found = 0;
            if (rlist != null)
                for (int i = 0; i < rlist.arraySize; i++)
                {
                    var rd = rlist.GetArrayElementAtIndex(i).objectReferenceValue as ScriptableRendererData;
                    if (rd == null) continue;
                    foreach (var f in rd.rendererFeatures)
                    {
                        if (f == null || f.GetType().Name != "ScreenSpaceAmbientOcclusion") continue;
                        var fso = new SerializedObject(f);
                        SetF(fso, "m_Settings.Intensity", 0.7f, log);
                        SetF(fso, "m_Settings.Radius", 0.3f, log);
                        SetF(fso, "m_Settings.DirectLightingStrength", 0.25f, log);
                        fso.ApplyModifiedPropertiesWithoutUndo();
                        f.SetActive(true);
                        EditorUtility.SetDirty(f); EditorUtility.SetDirty(rd);
                        found++;
                    }
                }
            log.AppendLine(found > 0 ? "  SSAO: Intensity 0.7 · Radius 0.3 · Direct Lighting 0.25" : "  SSAO Renderer Feature 가 없음 (PC_Renderer 에 추가하면 적용 가능)");
        }

        // ------------------------------------------------------------ ② 조명
        static void ApplyLights(System.Text.StringBuilder log)
        {
            Light main = null;
            foreach (var l in SceneQuery.FindAll<Light>())
                if (l.type == LightType.Directional && l.name != "ARI_FillLight" && l.name != "ARI_BounceLight") { main = l; break; }
            if (main == null) { main = new GameObject("Directional Light").AddComponent<Light>(); main.type = LightType.Directional; }
            main.transform.rotation = Quaternion.Euler(ARILabMenu.SunEuler);   // 전시장 디자인의 해 (유리 커튼월로 길게 들어오는 빛)
            main.intensity = ARILabMenu.SunIntensity; main.color = ARILabMenu.SunColor;
            RenderSettings.sun = main;
            main.shadows = LightShadows.Soft; main.shadowStrength = 0.9f;
            Vector3 e = main.transform.eulerAngles;

            var fill = Ensure("ARI_FillLight");
            fill.type = LightType.Directional; fill.intensity = 0.35f; fill.color = new Color(0.82f, 0.88f, 1f); fill.shadows = LightShadows.None;
            fill.transform.rotation = Quaternion.Euler(35f, e.y + 180f, 0f);                // 주광 반대편에서

            var bounce = Ensure("ARI_BounceLight");
            bounce.type = LightType.Directional; bounce.intensity = 0.3f; bounce.color = new Color(1f, 0.97f, 0.92f); bounce.shadows = LightShadows.None;
            bounce.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);                     // 아래에서 위로 (바닥 반사광)
            log.AppendLine("  조명: 주광 " + ARILabMenu.SunIntensity.ToString("F1") + " 따뜻한 해 (그림자 0.9) · 보조광 0.35 · 바닥 반사광 0.3");
        }

        static Light Ensure(string name)
        {
            var go = GameObject.Find(name);
            if (go == null) { go = new GameObject(name); Undo.RegisterCreatedObjectUndo(go, name); }
            var l = go.GetComponent<Light>();
            if (l == null) l = go.AddComponent<Light>();
            return l;
        }

        // ------------------------------------------------------------ ③ 스튜디오 큐브맵 · 반사 · 앰비언트
        static Color StudioRadiance(Vector3 d)
        {
            d.Normalize();
            float y = d.y;
            float az = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;   // -180..180
            Color c = Color.Lerp(new Color(0.30f, 0.30f, 0.31f), new Color(0.58f, 0.59f, 0.61f), Mathf.InverseLerp(-0.6f, 0.6f, y));   // 회색 스튜디오 (아래 어둡고 위 밝게)
            if (y > 0.82f) c = Color.Lerp(c, new Color(4.0f, 3.95f, 3.85f), Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.82f, 0.9f, y)));   // 위쪽 큰 소프트박스
            foreach (float s in new[] { 90f, -90f })   // 옆 스트립 2개
            {
                float da = Mathf.Abs(Mathf.DeltaAngle(az, s));
                if (da < 9f && y > -0.25f && y < 0.65f) c += new Color(2.0f, 2.0f, 2.05f) * Mathf.SmoothStep(1f, 0f, da / 9f);
            }
            float rim = Mathf.Abs(Mathf.DeltaAngle(az, 180f));   // 뒤쪽 림
            if (rim < 20f && y > 0.05f && y < 0.45f) c += new Color(1.2f, 1.25f, 1.35f) * Mathf.SmoothStep(1f, 0f, rim / 20f);
            return c;
        }

        static Cubemap BuildStudioCubemap(System.Text.StringBuilder log)
        {
            const int size = 256;
            var cube = new Cubemap(size, TextureFormat.RGBAHalf, true) { name = "ARI_StudioEnvironment" };
            var faces = new[] { CubemapFace.PositiveX, CubemapFace.NegativeX, CubemapFace.PositiveY, CubemapFace.NegativeY, CubemapFace.PositiveZ, CubemapFace.NegativeZ };
            var px = new Color[size * size];
            foreach (var f in faces)
            {
                for (int yy = 0; yy < size; yy++)
                    for (int xx = 0; xx < size; xx++)
                    {
                        float u = (xx + 0.5f) / size * 2f - 1f, v = (yy + 0.5f) / size * 2f - 1f;
                        Vector3 d;
                        switch (f)   // Unity 큐브맵 면 방향 (y 는 아래로 증가)
                        {
                            case CubemapFace.PositiveX: d = new Vector3(1f, -v, -u); break;
                            case CubemapFace.NegativeX: d = new Vector3(-1f, -v, u); break;
                            case CubemapFace.PositiveY: d = new Vector3(u, 1f, v); break;
                            case CubemapFace.NegativeY: d = new Vector3(u, -1f, -v); break;
                            case CubemapFace.PositiveZ: d = new Vector3(u, -v, 1f); break;
                            default: d = new Vector3(-u, -v, -1f); break;
                        }
                        px[yy * size + xx] = StudioRadiance(d);
                    }
                cube.SetPixels(px, f);
            }
            cube.Apply(true);
            var old = AssetDatabase.LoadAssetAtPath<Cubemap>(CubemapPath);
            if (old != null) AssetDatabase.DeleteAsset(CubemapPath);
            AssetDatabase.CreateAsset(cube, CubemapPath);
            log.AppendLine("  반사 환경: " + CubemapPath + " (256 px 스튜디오 큐브맵)");
            return AssetDatabase.LoadAssetAtPath<Cubemap>(CubemapPath);
        }

        static void ApplyEnvironment(Cubemap cube, System.Text.StringBuilder log)
        {
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = cube;
            RenderSettings.reflectionIntensity = 1f;
            // 앰비언트: 큐브맵을 위·옆·아래로 나눠 평균 × 0.35 (실내라 낮춤)
            Color up = Color.black, mid = Color.black, down = Color.black; int nu = 0, nm = 0, nd = 0;
            var rng = new System.Random(7);
            for (int i = 0; i < 6000; i++)
            {
                Vector3 d = new Vector3((float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f, (float)rng.NextDouble() * 2f - 1f);
                if (d.sqrMagnitude > 1f || d.sqrMagnitude < 1e-4f) continue;
                d.Normalize();
                Color c = StudioRadiance(d);
                if (d.y > 0.33f) { up += c; nu++; } else if (d.y < -0.33f) { down += c; nd++; } else { mid += c; nm++; }
            }
            const float k = 0.35f;
            up = up / Mathf.Max(1, nu) * k; mid = mid / Mathf.Max(1, nm) * k; down = down / Mathf.Max(1, nd) * k;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = up; RenderSettings.ambientEquatorColor = mid; RenderSettings.ambientGroundColor = down;
            log.AppendLine("  앰비언트 (큐브맵 × 0.35): 위 " + Fmt(up) + " · 옆 " + Fmt(mid) + " · 아래 " + Fmt(down));
        }

        static string Fmt(Color c) { return "(" + c.r.ToString("F2") + ", " + c.g.ToString("F2") + ", " + c.b.ToString("F2") + ")"; }

        // ------------------------------------------------------------ ④ 후처리
        static void ApplyPostProcess(System.Text.StringBuilder log)
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (profile == null) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, ProfilePath); }
            Tonemapping tm; if (!profile.TryGet(out tm)) tm = profile.Add<Tonemapping>(true);
            tm.active = true; tm.mode.Override(TonemappingMode.Neutral);
            ColorAdjustments ca; if (!profile.TryGet(out ca)) ca = profile.Add<ColorAdjustments>(true);
            ca.active = true; ca.postExposure.Override(0f); ca.contrast.Override(15f); ca.saturation.Override(6f);
            Bloom bl; if (!profile.TryGet(out bl)) bl = profile.Add<Bloom>(true);
            bl.active = true; bl.threshold.Override(1.05f); bl.intensity.Override(0.1f); bl.scatter.Override(0.6f);
            Vignette vg; if (!profile.TryGet(out vg)) vg = profile.Add<Vignette>(true);
            vg.active = true; vg.intensity.Override(0.16f);
            foreach (var c in profile.components) if (c != null && !AssetDatabase.Contains(c)) AssetDatabase.AddObjectToAsset(c, profile);
            EditorUtility.SetDirty(profile);

            var go = GameObject.Find("ARI_PostProcessVolume");
            if (go == null) { go = new GameObject("ARI_PostProcessVolume"); Undo.RegisterCreatedObjectUndo(go, "Post Volume"); }
            var vol = go.GetComponent<Volume>();
            if (vol == null) vol = go.AddComponent<Volume>();
            vol.isGlobal = true; vol.priority = 10f; vol.weight = 1f; vol.sharedProfile = profile;
            log.AppendLine("  후처리: Neutral 톤매핑 · 대비 +15 · 채도 +6 · Bloom 1.05/0.1/0.6 · Vignette 0.16 (" + ProfilePath + ")");
        }

        // ------------------------------------------------------------ ⑤ 카메라
        static void ApplyCamera(System.Text.StringBuilder log)
        {
            var cam = Camera.main;
            if (cam == null) { log.AppendLine("  Main Camera 없음"); return; }
            cam.allowHDR = true;
            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            EditorUtility.SetDirty(data);
            log.AppendLine("  카메라: Post Processing · SMAA High · HDR (로봇 머리 카메라 RenderTexture 4× MSAA)");
        }

        // ------------------------------------------------------------ ⑥ 재질
        static void ApplyMaterials(System.Text.StringBuilder log)
        {
            var done = new HashSet<Material>();
            int metal = 0, dark = 0, paint = 0;
            var robots = SceneQuery.FindAll<RobotController>();
            foreach (var r in SceneQuery.FindAll<MeshRenderer>())
            {
                if (r.GetComponent<TextMesh>() != null) continue;
                bool onRobot = false;
                foreach (var rc in robots) if (rc != null && r.transform.IsChildOf(rc.transform)) { onRobot = true; break; }
                foreach (var m in r.sharedMaterials)
                {
                    if (m == null || done.Contains(m) || !m.HasProperty("_Smoothness") || !m.HasProperty("_Metallic")) continue;
                    if (m.shader == null || !m.shader.name.Contains("Lit") || m.shader.name.Contains("Unlit")) continue;
                    done.Add(m);
                    string n = m.name.ToLowerInvariant();
                    if (n.StartsWith("ari_d_")) continue;   // 전시장 디자인 재질 (메뉴 1 / 1-b 값 유지)
                    Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : (m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white);
                    float lum = 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
                    bool isMetal = m.GetFloat("_Metallic") > 0.2f || n.Contains("rack") || n.Contains("rail") || n.Contains("darkgray") || n.Contains("metal") || n.Contains("frame");
                    if (isMetal && !n.Contains("glass")) { m.SetFloat("_Metallic", 0.92f); m.SetFloat("_Smoothness", 0.62f); metal++; }
                    else if (lum < 0.12f) { m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", 0.38f); dark++; }
                    else if (onRobot) { m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", 0.58f); paint++; }
                    else continue;   // 벽·바닥·다이·가벽: 디자인 자료대로 무광 유지
                    EditorUtility.SetDirty(m);
                }
            }
            log.AppendLine("  재질: 금속 " + metal + " · 어두운 부품 " + dark + " · 로봇 도장면 " + paint + " (벽·바닥·다이·가벽은 무광 유지)");
        }
    }
}

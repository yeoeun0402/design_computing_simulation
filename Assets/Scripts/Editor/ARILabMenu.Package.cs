// ARI Unity Lab - 공유용 .unitypackage 내보내기 (2026-11-19)
//   메뉴 "ARI Lab/13. 공유용 패키지 내보내기 (.unitypackage)"
//   Assets → Export Package… 의 저장 위치 창이 이 PC(Linux)에서 뜨지 않아서, 창 없이 정해진 곳에 바로 저장한다.
//     저장 위치 = 프로젝트 폴더 Exports/ARI_project_<날짜_시각>.unitypackage (Assets 밖이라 임포트되지 않음)
//     내용     = Assets 전체 + 프로젝트 설정(태그 · 레이어 · 입력 · 그래픽 등). 이름이 ~ 로 끝나는 폴더는 Unity 가 원래 빼고 묶는다.
//   받는 쪽: Unity 6000.6 새 프로젝트(URP) → Assets → Import Package → Custom Package… 로 이 파일을 열면 된다.
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ARILab.EditorTools
{
    public static partial class ARILabMenu
    {
        [MenuItem("ARI Lab/13. 공유용 패키지 내보내기 (.unitypackage)", false, 120)]
        public static void ExportSharePackage()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("패키지 내보내기", "Play 를 멈춘 뒤 다시 눌러 주세요.", "확인");
                return;
            }
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorUtility.DisplayDialog("패키지 내보내기", "Unity 가 스크립트 컴파일 · 임포트 중이에요. 끝난 뒤 다시 눌러 주세요.", "확인");
                return;
            }
            // 저장 안 한 씬 변경은 패키지에 안 들어가므로 먼저 저장할지 묻는다 (취소하면 내보내지 않음)
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            AssetDatabase.SaveAssets();

            string projectDir = Path.GetDirectoryName(Application.dataPath);
            string outDir = Path.Combine(projectDir, "Exports");
            string file = Path.Combine(outDir, "ARI_project_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".unitypackage");
            try
            {
                Directory.CreateDirectory(outDir);
                Debug.Log("[ARI Export] 패키지 만드는 중… → " + file);
                var t0 = DateTime.Now;
                const ExportPackageOptions opts = ExportPackageOptions.Recurse | ExportPackageOptions.IncludeLibraryAssets;
                try
                {
                    // Unity 6.6 새 방식 (조직 ID 없이 = 서명 없는 일반 패키지)
                    UnityEditor.AssetPackage.Package.Export(new UnityEditor.AssetPackage.ExportPackageParameters("Assets", file, null, opts));
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[ARI Export] 새 방식 실패 → 예전 방식으로 다시 시도: " + e.Message);
#pragma warning disable 0618
                    AssetDatabase.ExportPackage("Assets", file, opts);
#pragma warning restore 0618
                }
                if (!File.Exists(file))
                {
                    Debug.LogError("[ARI Export] 패키지 파일이 만들어지지 않았어요: " + file + "  (위 Console 오류를 확인해 주세요)");
                    EditorUtility.DisplayDialog("패키지 내보내기", "파일이 만들어지지 않았어요. Console 의 빨간 오류를 확인해 주세요.", "확인");
                    return;
                }
                double mb = new FileInfo(file).Length / (1024.0 * 1024.0);
                string msg = string.Format("완료: {0}\n크기 {1:0.0} MB · {2:0.0} 초", file, mb, (DateTime.Now - t0).TotalSeconds);
                Debug.Log("[ARI Export] " + msg);
                EditorUtility.RevealInFinder(file);
                EditorUtility.DisplayDialog("패키지 내보내기", msg, "확인");
            }
            catch (Exception e)
            {
                Debug.LogError("[ARI Export] 실패: " + e.Message);
                Debug.LogException(e);
                EditorUtility.DisplayDialog("패키지 내보내기", "실패했어요: " + e.Message, "확인");
            }
        }
    }
}

// ARI Unity Lab - Assets/ThirdParty 임포트 설정 자동화
//   People/*.fbx : Legacy 애니메이션, 모든 클립 반복(Loop), 머티리얼은 메뉴가 직접 지정
//   그 외 *.fbx  : 애니메이션 없음, 머티리얼 임포트 없음 (메뉴가 URP 머티리얼을 만들어 붙임)
//   *_Normal.*   : 노멀맵 텍스처
using UnityEditor;
using UnityEngine;

namespace ARILab.EditorTools
{
    public class ARIThirdPartyImport : AssetPostprocessor
    {
        static bool IsOurs(string path) { return path.Replace('\\', '/').Contains("/ThirdParty/"); }

        void OnPreprocessModel()
        {
            if (!IsOurs(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.useFileScale = true;
            if (assetPath.Contains("/People/"))
            {
                mi.importAnimation = true;
                mi.animationType = ModelImporterAnimationType.Legacy;
            }
            else
            {
                mi.importAnimation = false;
                mi.animationType = ModelImporterAnimationType.None;
            }
        }

        void OnPreprocessAnimation()
        {
            if (!IsOurs(assetPath) || !assetPath.Contains("/People/")) return;
            var mi = (ModelImporter)assetImporter;
            var clips = mi.defaultClipAnimations;
            if (clips == null || clips.Length == 0) return;
            foreach (var c in clips) { c.loopTime = true; c.wrapMode = WrapMode.Loop; }
            mi.clipAnimations = clips;
        }

        void OnPreprocessTexture()
        {
            if (!IsOurs(assetPath)) return;
            var ti = (TextureImporter)assetImporter;
            if (assetPath.Contains("_Normal")) ti.textureType = TextureImporterType.NormalMap;
            ti.maxTextureSize = 2048;
        }
    }
}

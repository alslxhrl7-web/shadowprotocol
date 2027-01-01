namespace ShadowProtocol.EditorTools
{
    /// <summary>
    /// 2026-12-30 Leap 손(Resources/LeapHands) 가져오기 설정을 늘 같게 둔다(몇 번 다시 가져와도 같은 결과).
    /// 손만 있는 뼈대라 Generic, 뼈 오브젝트를 남겨야 손가락을 돌릴 수 있어 optimizeGameObjects = false(None이면 스킨 메시가 빠진다).
    /// 재질은 실행 중 LeapHandMount가 게임 손 재질(HDRP Lit)을 복사해 만든다 → FBX 재질은 가져오지 않는다.
    /// 되돌리기: Resources/LeapHands 폴더와 이 파일, Scripts/LeapHands.cs를 지운다.
    /// </summary>
    public class ShadowProtocolLeapHandsImport : UnityEditor.AssetPostprocessor
    {
        const string Dir = "Assets/ShadowProtocol/Resources/LeapHands/";

        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(Dir)) return;
            var mi = (UnityEditor.ModelImporter)assetImporter;
            mi.animationType = UnityEditor.ModelImporterAnimationType.Generic;
            mi.optimizeGameObjects = false;
            mi.materialImportMode = UnityEditor.ModelImporterMaterialImportMode.None;
            mi.importBlendShapes = true;
            mi.importAnimation = true;
            mi.useFileScale = true;
            mi.globalScale = 1f;
            mi.importCameras = false;
            mi.importLights = false;
        }

        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Dir)) return;
            var ti = (UnityEditor.TextureImporter)assetImporter;
            ti.textureType = assetPath.Contains("normal") ? UnityEditor.TextureImporterType.NormalMap : UnityEditor.TextureImporterType.Default;
            ti.sRGBTexture = !assetPath.Contains("normal");
            ti.maxTextureSize = 2048;
            ti.anisoLevel = 8;
        }
    }
}

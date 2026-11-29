using UnityEditor;
using UnityEngine;

// Import settings for everything tools/fetch_assets.sh puts in Assets/Resources/Downloaded:
//  - readable meshes (AssetLibrary reads vertices to work out which end of a gun is the muzzle)
//  - no cameras / lights from the model files
//  - standard material import: AssetLibrary rebuilds every material as URP Lit at runtime and only
//    reads the colour and texture from the imported one
public class DownloadedAssetImport : AssetPostprocessor
{
    // bump when the settings below change so Unity re-imports cached models
    public override uint GetVersion() { return 1; }

    void OnPreprocessModel()
    {
        if (!assetPath.Replace('\\', '/').Contains("/Resources/Downloaded/")) return;
        var mi = assetImporter as ModelImporter;
        if (mi == null) return;
        mi.isReadable = true;
        mi.importCameras = false;
        mi.importLights = false;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
    }
}

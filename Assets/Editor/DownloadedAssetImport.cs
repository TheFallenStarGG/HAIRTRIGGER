using UnityEditor;
using UnityEngine;

public class DownloadedAssetImport : AssetPostprocessor
{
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

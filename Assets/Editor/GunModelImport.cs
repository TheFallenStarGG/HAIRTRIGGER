using UnityEditor;
using UnityEngine;

// Makes the downloaded gun mesh readable so the magazine can be split off it at runtime.
public class GunModelImport : AssetPostprocessor
{
    public override uint GetVersion() { return 2; }

    void OnPreprocessModel()
    {
        string p = assetPath.Replace('\\', '/');
        if (!p.Contains("Resources/Downloaded/guns")) return;
        var mi = assetImporter as ModelImporter;
        if (mi == null) return;
        mi.isReadable = true;
        mi.meshCompression = ModelImporterMeshCompression.Off;
    }
}

using UnityEditor;

/// <summary>Import settings for the MakeHuman textures: capped size + crunch so the (web) build stays small.</summary>
public class GutroomTexImport : AssetPostprocessor
{
    void OnPreprocessTexture()
    {
        if (!assetPath.Replace((char)92, (char)47).Contains("Resources/GutroomMH/tex/")) return;
        var ti = (TextureImporter)assetImporter;
        bool normal = assetPath.Contains("_normal");
        bool face = assetPath.Contains("skins_") || assetPath.Contains("eyes_");
        ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        ti.maxTextureSize = normal ? 512 : face ? 2048 : 1024;
        ti.mipmapEnabled = true;
        ti.alphaIsTransparency = !normal && (assetPath.Contains("hair_") || assetPath.Contains("eyebrows_") || assetPath.Contains("eyelashes_"));
        ti.crunchedCompression = true;
        ti.compressionQuality = 70;
        ti.textureCompression = TextureImporterCompression.Compressed;
    }
}

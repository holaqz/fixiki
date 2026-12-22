using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace MicroRepair.Editor
{
    /// <summary>
    /// Automatically configures optimal PCVR URP import settings for all Blender HeroTools,
    /// Stage2Parts, and Motherboard textures & FBX models when opened in Unity Editor.
    /// </summary>
    public class FixikiHeroAssetPostprocessor : AssetPostprocessor
    {
        private static readonly string[] TextureRoots =
        {
            "Assets/Textures/HeroTools/",
            "Assets/Textures/Motherboard/",
            "Assets/Textures/Environment/"
        };

        private static readonly string[] ModelRoots =
        {
            "Assets/Models/HeroTools/",
            "Assets/Models/Stage2Parts/",
            "Assets/Resources/Models/"
        };

        private static bool MatchesAny(string path, string[] roots)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string norm = path.Replace('\\', '/');
            for (int i = 0; i < roots.Length; i++)
            {
                if (norm.StartsWith(roots[i], StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private void OnPreprocessTexture()
        {
            if (!MatchesAny(assetPath, TextureRoots)) return;

            var imp = assetImporter as TextureImporter;
            if (imp == null) return;

            string fname = Path.GetFileNameWithoutExtension(assetPath);
            if (fname.EndsWith("_N", StringComparison.OrdinalIgnoreCase))
            {
                imp.textureType = TextureImporterType.NormalMap;
                imp.sRGBTexture = false;
            }
            else if (fname.EndsWith("_MS", StringComparison.OrdinalIgnoreCase))
            {
                imp.textureType = TextureImporterType.Default;
                imp.sRGBTexture = false;
                imp.alphaSource = TextureImporterAlphaSource.FromInput;
            }
            else
            {
                imp.textureType = TextureImporterType.Default;
                imp.sRGBTexture = true;
            }

            imp.wrapMode = TextureWrapMode.Repeat;
            imp.anisoLevel = 8;
            imp.maxTextureSize = 2048;
        }

        private void OnPreprocessModel()
        {
            if (!MatchesAny(assetPath, ModelRoots)) return;

            var imp = assetImporter as ModelImporter;
            if (imp == null) return;

            imp.globalScale = 1f;
            imp.useFileScale = true;
            imp.importBlendShapes = false;
            imp.importCameras = false;
            imp.importLights = false;
            imp.importAnimation = false;
            imp.meshCompression = ModelImporterMeshCompression.Off;
            imp.isReadable = true;
            imp.importNormals = ModelImporterNormals.Import;
            imp.importTangents = ModelImporterTangents.CalculateMikk;
            imp.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        }
    }
}

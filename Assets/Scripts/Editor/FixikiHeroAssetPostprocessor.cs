using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace MicroRepair.Editor
{
    /// <summary>
    /// Automatically configures optimal PCVR URP import settings for Blender HeroTools textures & FBX models
    /// the moment the project is opened in Unity Editor.
    /// </summary>
    public class FixikiHeroAssetPostprocessor : AssetPostprocessor
    {
        private const string HeroTexturesRoot = "Assets/Textures/HeroTools/";
        private const string HeroModelsRoot = "Assets/Models/HeroTools/";

        private void OnPreprocessTexture()
        {
            if (string.IsNullOrEmpty(assetPath) ||
                !assetPath.Replace('\\', '/').StartsWith(HeroTexturesRoot, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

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
            imp.anisoLevel = 4;
            imp.maxTextureSize = 1024;
        }

        private void OnPreprocessModel()
        {
            if (string.IsNullOrEmpty(assetPath) ||
                !assetPath.Replace('\\', '/').StartsWith(HeroModelsRoot, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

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

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace HanRiverRPG.Editor
{
    /// <summary>
    /// Keeps every shipped game image crisp. Source/reference files are intentionally
    /// ignored so only assets used by the game are imported as sprites.
    /// </summary>
    internal sealed class PixelArtTextureImporter : AssetPostprocessor
    {
        private const string ArtRoot = "Assets/Game/Art/";
        private const string SourceRoot = "Assets/Game/Art/Source/";
        private const string StreetPropsPath = "Assets/Game/Art/MapObjects/KoreanStreet_Props.png";
        private const string RoadBlocksPath = "Assets/Game/Art/Tiles/KoreanRoad_Blocks.png";
        private const string ObjectCatalogRoot = "Assets/Game/Art/MapObjects/Catalog/";
        private const string ThemePropsRoot = "Assets/Game/Art/MapObjects/Themes/";
        private const string ThemeBlocksRoot = "Assets/Game/Art/Tiles/Themes/";

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(ArtRoot) || assetPath.StartsWith(SourceRoot))
            {
                return;
            }

            TextureImporter importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spritePixelsPerUnit = assetPath.Contains("/Characters/") ? 320f : 100f;
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency =
                assetPath.Contains("/Characters/") ||
                assetPath.Contains("/MapObjects/") ||
                assetPath.Contains("/Tiles/");
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.crunchedCompression = false;
            importer.npotScale = TextureImporterNPOTScale.None;

            if (TryGetAtlasGrid(assetPath, out int columns, out int rows))
            {
                ConfigureFixedGridAtlas(importer, columns, rows);
            }
            else
            {
                importer.spriteImportMode = SpriteImportMode.Single;
            }
        }

        [MenuItem("Tools/Han River RPG/Reimport Pixel Art")]
        private static void ReimportPixelArt()
        {
            int importedCount = ReimportPixelArtAssets();
            Debug.Log($"Han River RPG: reimported {importedCount} pixel-art texture(s).");
        }

        internal static int ReimportPixelArtAssets()
        {
            // Pick up PNG files copied in by an artist before querying the AssetDatabase. This
            // also makes the HUD refresh button deterministic when a whole catalog arrives at once.
            AssetDatabase.Refresh(
                ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            string[] textureGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { ArtRoot });
            var paths = new List<string>(textureGuids.Length);
            for (int i = 0; i < textureGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(textureGuids[i]);
                if (!path.StartsWith(SourceRoot))
                {
                    paths.Add(path);
                }
            }

            paths.Sort(StringComparer.Ordinal);
            for (int i = 0; i < paths.Count; i++)
            {
                AssetDatabase.ImportAsset(
                    paths[i],
                    ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            }

            return paths.Count;
        }

        private static bool TryGetAtlasGrid(string path, out int columns, out int rows)
        {
            string normalizedPath = path.Replace('\\', '/');
            if (string.Equals(normalizedPath, StreetPropsPath, StringComparison.OrdinalIgnoreCase) ||
                (normalizedPath.StartsWith(ObjectCatalogRoot, StringComparison.OrdinalIgnoreCase) &&
                 normalizedPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) ||
                (normalizedPath.StartsWith(ThemePropsRoot, StringComparison.OrdinalIgnoreCase) &&
                 normalizedPath.EndsWith("_Props.png", StringComparison.OrdinalIgnoreCase)))
            {
                columns = 4;
                rows = 3;
                return true;
            }

            if (string.Equals(normalizedPath, RoadBlocksPath, StringComparison.OrdinalIgnoreCase) ||
                (normalizedPath.StartsWith(ThemeBlocksRoot, StringComparison.OrdinalIgnoreCase) &&
                 normalizedPath.EndsWith("_Blocks.png", StringComparison.OrdinalIgnoreCase)))
            {
                columns = 4;
                rows = 4;
                return true;
            }

            columns = 1;
            rows = 1;
            return false;
        }

        private static void ConfigureFixedGridAtlas(TextureImporter importer, int columns, int rows)
        {
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.GetSourceTextureWidthAndHeight(out int width, out int height);
            if (width <= 0 || height <= 0)
            {
                return;
            }

            string atlasName = Path.GetFileNameWithoutExtension(importer.assetPath);
            var sprites = new SpriteMetaData[columns * rows];
            int index = 0;

            // Partition by proportional boundaries instead of integer cell division. Generated
            // atlases can be one or two pixels wider than an exact grid; this keeps every pixel
            // while preserving a deterministic, top-left to bottom-right ordering.
            for (int row = 0; row < rows; row++)
            {
                int top = height - Mathf.RoundToInt((float)row * height / rows);
                int bottom = height - Mathf.RoundToInt((float)(row + 1) * height / rows);
                for (int column = 0; column < columns; column++)
                {
                    int left = Mathf.RoundToInt((float)column * width / columns);
                    int right = Mathf.RoundToInt((float)(column + 1) * width / columns);
                    sprites[index] = new SpriteMetaData
                    {
                        name = $"{atlasName}_{index + 1:00}",
                        rect = new Rect(left, bottom, right - left, top - bottom),
                        alignment = (int)SpriteAlignment.Center,
                        pivot = new Vector2(0.5f, 0.5f),
                        border = Vector4.zero
                    };
                    index++;
                }
            }

#pragma warning disable 618
            importer.spritesheet = sprites;
#pragma warning restore 618
        }
    }
}

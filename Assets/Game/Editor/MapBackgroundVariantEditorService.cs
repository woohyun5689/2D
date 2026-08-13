using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace HanRiverRPG.Editor
{
    /// <summary>
    /// Builds and manages the editable background alternatives stored below the scene's stable
    /// background renderer. Existing variants are deliberately treated as authored scene data:
    /// this service only supplies missing objects and components and never reapplies defaults to
    /// an existing layer.
    /// </summary>
    internal static class MapBackgroundVariantEditorService
    {
        internal const string VariantContainerName = "Background Variants - Edit Here";
        internal const string LegacyFarLayerName = "Parallax Far";
        internal const string LegacyMidLayerName = "Parallax Mid";
        internal const string LegacyNearLayerName = "Parallax Near";

        // Keep the names available to editor callers that already use the old terminology.
        internal const string ParallaxFarObjectName = LegacyFarLayerName;
        internal const string ParallaxMidObjectName = LegacyMidLayerName;
        internal const string ParallaxNearObjectName = LegacyNearLayerName;

        private const string ParallaxArtFolder = "Assets/Game/Art/Parallax";
        private const string SingleBackgroundPath =
            "Assets/Game/Art/Environment/KoreanSpringTown.png";
        private const string SingleBackgroundKey =
            "Assets/Game/Art/Environment/KoreanSpringTown";
        private const string SingleLayerName = "Background";

        internal sealed class AssetSet
        {
            internal string Key;
            internal string DisplayName;
            internal string ThemeName;
            internal bool IsSingleLayer;
            internal Sprite Far;
            internal Sprite Mid;
            internal Sprite Near;

            internal bool IsComplete =>
                Far != null && (IsSingleLayer || (Mid != null && Near != null));
        }

        internal static List<AssetSet> ScanAssetSets()
        {
            var setsByKey = new Dictionary<string, AssetSet>(StringComparer.OrdinalIgnoreCase);
            string[] textureGuids = AssetDatabase.FindAssets(
                "t:Texture2D",
                new[] { ParallaxArtFolder });

            for (int index = 0; index < textureGuids.Length; index++)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(textureGuids[index])
                    .Replace('\\', '/');
                if (!assetPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                    !TryParseParallaxPath(
                        assetPath,
                        out string key,
                        out string themeName,
                        out string layerName))
                {
                    continue;
                }

                if (!setsByKey.TryGetValue(key, out AssetSet set))
                {
                    set = new AssetSet
                    {
                        Key = key,
                        DisplayName = HumanizeName(themeName),
                        ThemeName = themeName,
                        IsSingleLayer = false
                    };
                    setsByKey.Add(key, set);
                }

                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                if (string.Equals(layerName, "Far", StringComparison.OrdinalIgnoreCase))
                {
                    set.Far = sprite;
                }
                else if (string.Equals(layerName, "Mid", StringComparison.OrdinalIgnoreCase))
                {
                    set.Mid = sprite;
                }
                else
                {
                    set.Near = sprite;
                }
            }

            var result = new List<AssetSet>(setsByKey.Values);
            result.Sort((left, right) =>
            {
                int nameComparison = string.Compare(
                    left.DisplayName,
                    right.DisplayName,
                    StringComparison.OrdinalIgnoreCase);
                return nameComparison != 0
                    ? nameComparison
                    : string.Compare(left.Key, right.Key, StringComparison.OrdinalIgnoreCase);
            });

            result.Add(new AssetSet
            {
                Key = SingleBackgroundKey,
                DisplayName = "Korean Spring Town",
                ThemeName = "KoreanSpringTown",
                IsSingleLayer = true,
                Far = AssetDatabase.LoadAssetAtPath<Sprite>(SingleBackgroundPath)
            });
            return result;
        }

        internal static List<MapBackgroundVariant2D> EnsureAllVariants(
            SpriteRenderer stableBackgroundRenderer,
            Camera camera,
            bool registerUndo)
        {
            if (stableBackgroundRenderer == null)
            {
                return new List<MapBackgroundVariant2D>();
            }

            List<AssetSet> assetSets = ScanAssetSets();
            Transform stableTransform = stableBackgroundRenderer.transform;
            Transform legacyFar = FindDirectChild(stableTransform, LegacyFarLayerName);
            Transform legacyMid = FindDirectChild(stableTransform, LegacyMidLayerName);
            Transform legacyNear = FindDirectChild(stableTransform, LegacyNearLayerName);
            AssetSet migratedSet = FindMatchingLegacySet(
                assetSets,
                legacyFar,
                legacyMid,
                legacyNear);

            Transform container = EnsureChild(
                stableTransform,
                VariantContainerName,
                registerUndo,
                false);
            List<MapBackgroundVariant2D> variantsBefore = FindVariants(stableBackgroundRenderer);
            MapBackgroundVariant2D previouslyActive = FindFirstActive(variantsBefore);
            var variantsByKey = new Dictionary<string, MapBackgroundVariant2D>(
                StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < variantsBefore.Count; index++)
            {
                MapBackgroundVariant2D existing = variantsBefore[index];
                if (existing != null &&
                    !string.IsNullOrWhiteSpace(existing.Key) &&
                    !variantsByKey.ContainsKey(existing.Key))
                {
                    variantsByKey.Add(existing.Key, existing);
                }
            }

            MapBackgroundVariant2D migratedVariant = null;
            for (int index = 0; index < assetSets.Count; index++)
            {
                AssetSet set = assetSets[index];
                if (!set.IsComplete)
                {
                    continue;
                }

                bool createdRoot = false;
                if (!variantsByKey.TryGetValue(set.Key, out MapBackgroundVariant2D variant) ||
                    variant == null)
                {
                    variant = EnsureVariantRoot(container, set, registerUndo, out createdRoot);
                    variantsByKey[set.Key] = variant;
                }

                SpriteRenderer migratedFar = null;
                SpriteRenderer migratedMid = null;
                SpriteRenderer migratedNear = null;
                if (migratedSet != null &&
                    string.Equals(migratedSet.Key, set.Key, StringComparison.OrdinalIgnoreCase))
                {
                    migratedFar = MigrateLegacyLayer(legacyFar, variant.transform, registerUndo);
                    migratedMid = MigrateLegacyLayer(legacyMid, variant.transform, registerUndo);
                    migratedNear = MigrateLegacyLayer(legacyNear, variant.transform, registerUndo);
                    migratedVariant = variant;
                }

                EnsureVariantContents(
                    variant,
                    set,
                    camera,
                    registerUndo,
                    createdRoot,
                    migratedFar,
                    migratedMid,
                    migratedNear);
            }

            List<MapBackgroundVariant2D> variants = FindVariants(stableBackgroundRenderer);
            MapBackgroundVariant2D stableSpriteMatch = FindVariantMatchingSprite(
                variants,
                stableBackgroundRenderer.sprite);
            bool preserveCustomStableBackground =
                stableBackgroundRenderer.enabled &&
                stableBackgroundRenderer.sprite != null &&
                stableSpriteMatch == null;

            if (preserveCustomStableBackground)
            {
                // An enabled stable renderer can contain a scene-specific image imported by the
                // designer. Preparing the built-in catalog must not silently replace that image.
                // Deactivate stale variant roots, but otherwise leave the stable renderer exactly
                // as authored so the user can opt into a catalog variant later.
                DeactivateAllVariants(variants, registerUndo);
            }
            else
            {
                MapBackgroundVariant2D selected = IsUsableVariant(previouslyActive, variants)
                    ? previouslyActive
                    : migratedVariant;
                if (selected == null)
                {
                    selected = stableSpriteMatch;
                }

                if (selected == null)
                {
                    selected = FindSpringVillageVariant(variants);
                }

                if (selected == null && variants.Count > 0)
                {
                    selected = variants[0];
                }

                if (selected != null)
                {
                    ActivateVariant(stableBackgroundRenderer, selected, registerUndo);
                }
            }

            MarkSceneDirty(stableBackgroundRenderer.gameObject.scene);
            return variants;
        }

        internal static List<MapBackgroundVariant2D> FindVariants(
            SpriteRenderer stableBackgroundRenderer)
        {
            var result = new List<MapBackgroundVariant2D>();
            if (stableBackgroundRenderer == null)
            {
                return result;
            }

            Transform container = FindDirectChild(
                stableBackgroundRenderer.transform,
                VariantContainerName);
            if (container == null)
            {
                return result;
            }

            MapBackgroundVariant2D[] found =
                container.GetComponentsInChildren<MapBackgroundVariant2D>(true);
            for (int index = 0; index < found.Length; index++)
            {
                if (found[index] != null)
                {
                    result.Add(found[index]);
                }
            }

            return result;
        }

        internal static MapBackgroundVariant2D FindActiveVariant(
            SpriteRenderer stableBackgroundRenderer)
        {
            return FindFirstActive(FindVariants(stableBackgroundRenderer));
        }

        internal static MapBackgroundVariant2D FindVariantByKey(
            SpriteRenderer stableBackgroundRenderer,
            string key)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return null;
            }

            string normalizedKey = key.Trim().Replace('\\', '/');
            List<MapBackgroundVariant2D> variants = FindVariants(stableBackgroundRenderer);
            for (int index = 0; index < variants.Count; index++)
            {
                if (string.Equals(
                        variants[index].Key,
                        normalizedKey,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return variants[index];
                }
            }

            return null;
        }

        internal static void ActivateVariant(
            SpriteRenderer stableBackgroundRenderer,
            MapBackgroundVariant2D activeVariant,
            bool registerUndo)
        {
            if (stableBackgroundRenderer == null || activeVariant == null)
            {
                return;
            }

            List<MapBackgroundVariant2D> variants = FindVariants(stableBackgroundRenderer);
            bool belongsToBackground = false;
            for (int index = 0; index < variants.Count; index++)
            {
                if (variants[index] == activeVariant)
                {
                    belongsToBackground = true;
                    break;
                }
            }

            if (!belongsToBackground)
            {
                return;
            }

            for (int index = 0; index < variants.Count; index++)
            {
                MapBackgroundVariant2D variant = variants[index];
                bool shouldBeVisible = variant == activeVariant;
                if (variant.gameObject.activeSelf != shouldBeVisible)
                {
                    RecordObject(variant.gameObject, "Activate Map Background Variant", registerUndo);
                    variant.SetVisible(shouldBeVisible);
                    EditorUtility.SetDirty(variant.gameObject);
                }
            }

            Sprite activeFarSprite = activeVariant.Far != null
                ? activeVariant.Far.sprite
                : null;
            if (stableBackgroundRenderer.sprite != activeFarSprite ||
                stableBackgroundRenderer.enabled)
            {
                RecordObject(
                    stableBackgroundRenderer,
                    "Activate Map Background Variant",
                    registerUndo);
                stableBackgroundRenderer.sprite = activeFarSprite;
                stableBackgroundRenderer.enabled = false;
                EditorUtility.SetDirty(stableBackgroundRenderer);
            }

            RemoveColliders(stableBackgroundRenderer.gameObject, registerUndo);
            for (int variantIndex = 0; variantIndex < variants.Count; variantIndex++)
            {
                List<SpriteRenderer> renderers = GetRenderers(variants[variantIndex]);
                for (int rendererIndex = 0; rendererIndex < renderers.Count; rendererIndex++)
                {
                    RemoveColliders(renderers[rendererIndex].gameObject, registerUndo);
                }
            }

            MarkSceneDirty(stableBackgroundRenderer.gameObject.scene);
            SceneView.RepaintAll();
        }

        internal static List<SpriteRenderer> GetRenderers(MapBackgroundVariant2D variant)
        {
            var result = new List<SpriteRenderer>(3);
            if (variant == null)
            {
                return result;
            }

            AddUnique(result, variant.Far);
            AddUnique(result, variant.Mid);
            AddUnique(result, variant.Near);
            return result;
        }

        private static void EnsureVariantContents(
            MapBackgroundVariant2D variant,
            AssetSet set,
            Camera camera,
            bool registerUndo,
            bool createdRoot,
            SpriteRenderer migratedFar,
            SpriteRenderer migratedMid,
            SpriteRenderer migratedNear)
        {
            SpriteRenderer far = migratedFar ?? variant.Far;
            SpriteRenderer mid = migratedMid ?? variant.Mid;
            SpriteRenderer near = migratedNear ?? variant.Near;

            if (set.IsSingleLayer)
            {
                far = EnsureLayer(
                    variant.transform,
                    far,
                    SingleLayerName,
                    set.Far,
                    camera,
                    -100,
                    0f,
                    0f,
                    2f,
                    false,
                    registerUndo);
                mid = null;
                near = null;
            }
            else
            {
                far = EnsureLayer(
                    variant.transform,
                    far,
                    LegacyFarLayerName,
                    set.Far,
                    camera,
                    -100,
                    0.05f,
                    0.02f,
                    2f,
                    true,
                    registerUndo);
                mid = EnsureLayer(
                    variant.transform,
                    mid,
                    LegacyMidLayerName,
                    set.Mid,
                    camera,
                    -90,
                    0.18f,
                    0.06f,
                    1f,
                    true,
                    registerUndo);
                near = EnsureLayer(
                    variant.transform,
                    near,
                    LegacyNearLayerName,
                    set.Near,
                    camera,
                    -80,
                    0.35f,
                    0.12f,
                    0f,
                    true,
                    registerUndo);
            }

            bool needsConfiguration =
                !string.Equals(variant.Key, set.Key, StringComparison.Ordinal) ||
                !string.Equals(variant.DisplayName, set.DisplayName, StringComparison.Ordinal) ||
                variant.IsSingleLayer != set.IsSingleLayer ||
                variant.Far != far ||
                variant.Mid != mid ||
                variant.Near != near;
            if (needsConfiguration)
            {
                RecordObject(variant, "Configure Map Background Variant", registerUndo);
                variant.Configure(
                    set.Key,
                    set.DisplayName,
                    set.IsSingleLayer,
                    far,
                    mid,
                    near);
                EditorUtility.SetDirty(variant);
            }

            if (createdRoot)
            {
                variant.gameObject.SetActive(false);
            }
        }

        private static MapBackgroundVariant2D EnsureVariantRoot(
            Transform container,
            AssetSet set,
            bool registerUndo,
            out bool created)
        {
            created = false;
            Transform namedChild = FindDirectChild(container, set.ThemeName);
            GameObject root;
            if (namedChild != null)
            {
                root = namedChild.gameObject;
            }
            else
            {
                root = new GameObject(set.ThemeName);
                created = true;
                RegisterCreatedObject(root, "Create Map Background Variant", registerUndo);
                SetParent(root.transform, container, registerUndo, "Parent Map Background Variant");
                root.transform.localPosition = Vector3.zero;
                root.transform.localRotation = Quaternion.identity;
                root.transform.localScale = Vector3.one;
                root.SetActive(false);
            }

            MapBackgroundVariant2D variant = root.GetComponent<MapBackgroundVariant2D>();
            if (variant == null)
            {
                variant = AddComponent<MapBackgroundVariant2D>(root, registerUndo);
            }

            return variant;
        }

        private static SpriteRenderer EnsureLayer(
            Transform variantRoot,
            SpriteRenderer existingRenderer,
            string layerName,
            Sprite defaultSprite,
            Camera camera,
            int sortingOrder,
            float horizontalFactor,
            float verticalFactor,
            float zPosition,
            bool needsParallax,
            bool registerUndo)
        {
            Transform layer = existingRenderer != null
                ? existingRenderer.transform
                : FindDirectChild(variantRoot, layerName);
            bool createdLayer = layer == null;
            if (createdLayer)
            {
                layer = EnsureChild(variantRoot, layerName, registerUndo, true);
            }

            SpriteRenderer renderer = existingRenderer != null
                ? existingRenderer
                : layer.GetComponent<SpriteRenderer>();
            bool createdRenderer = renderer == null;
            if (createdRenderer)
            {
                renderer = AddComponent<SpriteRenderer>(layer.gameObject, registerUndo);
            }

            if (createdLayer || createdRenderer)
            {
                RecordObject(layer, "Configure Map Background Layer", registerUndo);
                RecordObject(renderer, "Configure Map Background Layer", registerUndo);
                Vector3 cameraPosition = camera != null ? camera.transform.position : Vector3.zero;
                layer.position = new Vector3(cameraPosition.x, cameraPosition.y, zPosition);
                layer.localRotation = Quaternion.identity;
                renderer.sprite = defaultSprite;
                renderer.color = Color.white;
                renderer.sortingOrder = sortingOrder;
                renderer.enabled = true;
                FitNewRendererToCamera(renderer, camera);
                EditorUtility.SetDirty(renderer);
            }

            if (needsParallax)
            {
                ParallaxLayer2D motion = layer.GetComponent<ParallaxLayer2D>();
                if (motion == null)
                {
                    motion = AddComponent<ParallaxLayer2D>(layer.gameObject, registerUndo);
                    motion.Configure(
                        camera != null ? camera.transform : null,
                        horizontalFactor,
                        verticalFactor);
                    EditorUtility.SetDirty(motion);
                }
            }

            RemoveColliders(layer.gameObject, registerUndo);
            return renderer;
        }

        private static void FitNewRendererToCamera(SpriteRenderer renderer, Camera camera)
        {
            if (renderer == null || renderer.sprite == null || camera == null)
            {
                return;
            }

            Vector2 spriteSize = renderer.sprite.bounds.size;
            float targetHeight = camera.orthographicSize * 2f;
            float aspect = camera.aspect;
            if (aspect <= 0f || float.IsNaN(aspect) || float.IsInfinity(aspect))
            {
                aspect = 16f / 9f;
            }

            float targetWidth = targetHeight * aspect;
            float scale = Mathf.Max(
                targetWidth / Mathf.Max(0.01f, spriteSize.x),
                targetHeight / Mathf.Max(0.01f, spriteSize.y));
            renderer.transform.localScale = Vector3.one * scale;
        }

        private static AssetSet FindMatchingLegacySet(
            List<AssetSet> sets,
            Transform farLayer,
            Transform midLayer,
            Transform nearLayer)
        {
            SpriteRenderer far = farLayer != null ? farLayer.GetComponent<SpriteRenderer>() : null;
            SpriteRenderer mid = midLayer != null ? midLayer.GetComponent<SpriteRenderer>() : null;
            SpriteRenderer near = nearLayer != null ? nearLayer.GetComponent<SpriteRenderer>() : null;
            if (far == null || mid == null || near == null)
            {
                return null;
            }

            for (int index = 0; index < sets.Count; index++)
            {
                AssetSet set = sets[index];
                if (!set.IsSingleLayer &&
                    set.Far == far.sprite &&
                    set.Mid == mid.sprite &&
                    set.Near == near.sprite)
                {
                    return set;
                }
            }

            return null;
        }

        private static SpriteRenderer MigrateLegacyLayer(
            Transform legacyLayer,
            Transform variantRoot,
            bool registerUndo)
        {
            if (legacyLayer == null)
            {
                return null;
            }

            SetParent(
                legacyLayer,
                variantRoot,
                registerUndo,
                "Move Existing Parallax Layer Into Variant");
            return legacyLayer.GetComponent<SpriteRenderer>();
        }

        private static MapBackgroundVariant2D FindVariantMatchingSprite(
            List<MapBackgroundVariant2D> variants,
            Sprite sprite)
        {
            if (sprite == null)
            {
                return null;
            }

            for (int index = 0; index < variants.Count; index++)
            {
                SpriteRenderer far = variants[index].Far;
                if (far != null && far.sprite == sprite)
                {
                    return variants[index];
                }
            }

            return null;
        }

        private static MapBackgroundVariant2D FindSpringVillageVariant(
            List<MapBackgroundVariant2D> variants)
        {
            for (int index = 0; index < variants.Count; index++)
            {
                MapBackgroundVariant2D variant = variants[index];
                if (string.Equals(
                        GetLastPathSegment(variant.Key),
                        "SpringVillage",
                        StringComparison.OrdinalIgnoreCase))
                {
                    return variant;
                }
            }

            return null;
        }

        private static MapBackgroundVariant2D FindFirstActive(
            List<MapBackgroundVariant2D> variants)
        {
            for (int index = 0; index < variants.Count; index++)
            {
                if (variants[index] != null && variants[index].gameObject.activeSelf)
                {
                    return variants[index];
                }
            }

            return null;
        }

        private static void DeactivateAllVariants(
            List<MapBackgroundVariant2D> variants,
            bool registerUndo)
        {
            for (int index = 0; index < variants.Count; index++)
            {
                MapBackgroundVariant2D variant = variants[index];
                if (variant == null || !variant.gameObject.activeSelf)
                {
                    continue;
                }

                RecordObject(
                    variant.gameObject,
                    "Preserve Custom Map Background",
                    registerUndo);
                variant.SetVisible(false);
                EditorUtility.SetDirty(variant.gameObject);
            }
        }

        private static bool IsUsableVariant(
            MapBackgroundVariant2D candidate,
            List<MapBackgroundVariant2D> variants)
        {
            if (candidate == null)
            {
                return false;
            }

            for (int index = 0; index < variants.Count; index++)
            {
                if (variants[index] == candidate)
                {
                    return true;
                }
            }

            return false;
        }

        private static Transform EnsureChild(
            Transform parent,
            string childName,
            bool registerUndo,
            bool setWorldPosition)
        {
            Transform child = FindDirectChild(parent, childName);
            if (child != null)
            {
                return child;
            }

            GameObject childObject = new GameObject(childName);
            RegisterCreatedObject(childObject, "Create Map Background Container", registerUndo);
            SetParent(
                childObject.transform,
                parent,
                registerUndo,
                "Parent Map Background Object");
            if (!setWorldPosition)
            {
                childObject.transform.localPosition = Vector3.zero;
                childObject.transform.localRotation = Quaternion.identity;
                childObject.transform.localScale = Vector3.one;
            }

            return childObject.transform;
        }

        private static Transform FindDirectChild(Transform parent, string childName)
        {
            if (parent == null)
            {
                return null;
            }

            for (int index = 0; index < parent.childCount; index++)
            {
                Transform child = parent.GetChild(index);
                if (string.Equals(child.name, childName, StringComparison.Ordinal))
                {
                    return child;
                }
            }

            return null;
        }

        private static bool TryParseParallaxPath(
            string assetPath,
            out string setKey,
            out string setName,
            out string layerName)
        {
            string fileName = Path.GetFileNameWithoutExtension(assetPath);
            string[] suffixes = { "_Far", "_Mid", "_Near" };
            for (int index = 0; index < suffixes.Length; index++)
            {
                string suffix = suffixes[index];
                if (!fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                setName = fileName.Substring(0, fileName.Length - suffix.Length);
                layerName = suffix.Substring(1);
                string directory = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
                setKey = string.IsNullOrEmpty(directory)
                    ? setName
                    : directory + "/" + setName;
                return true;
            }

            setKey = string.Empty;
            setName = string.Empty;
            layerName = string.Empty;
            return false;
        }

        private static string HumanizeName(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var characters = new List<char>(value.Length + 8);
            for (int index = 0; index < value.Length; index++)
            {
                char current = value[index];
                if ((current == '_' || current == '-') &&
                    characters.Count > 0 &&
                    characters[characters.Count - 1] != ' ')
                {
                    characters.Add(' ');
                    continue;
                }

                if (index > 0 &&
                    char.IsUpper(current) &&
                    value[index - 1] != '_' &&
                    value[index - 1] != '-' &&
                    !char.IsUpper(value[index - 1]) &&
                    characters[characters.Count - 1] != ' ')
                {
                    characters.Add(' ');
                }

                characters.Add(current);
            }

            return new string(characters.ToArray()).Trim();
        }

        private static string GetLastPathSegment(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            string normalized = path.Trim().Replace('\\', '/').TrimEnd('/');
            int slash = normalized.LastIndexOf('/');
            return slash >= 0 ? normalized.Substring(slash + 1) : normalized;
        }

        private static void AddUnique(List<SpriteRenderer> renderers, SpriteRenderer renderer)
        {
            if (renderer != null && !renderers.Contains(renderer))
            {
                renderers.Add(renderer);
            }
        }

        private static void RemoveColliders(GameObject target, bool registerUndo)
        {
            if (target == null)
            {
                return;
            }

            Collider2D[] colliders = target.GetComponents<Collider2D>();
            for (int index = 0; index < colliders.Length; index++)
            {
                if (registerUndo)
                {
                    Undo.DestroyObjectImmediate(colliders[index]);
                }
                else
                {
                    Object.DestroyImmediate(colliders[index]);
                }
            }
        }

        private static T AddComponent<T>(GameObject target, bool registerUndo)
            where T : Component
        {
            return registerUndo
                ? Undo.AddComponent<T>(target)
                : target.AddComponent<T>();
        }

        private static void RegisterCreatedObject(
            Object target,
            string undoName,
            bool registerUndo)
        {
            if (registerUndo)
            {
                Undo.RegisterCreatedObjectUndo(target, undoName);
            }
        }

        private static void RecordObject(Object target, string undoName, bool registerUndo)
        {
            if (registerUndo && target != null)
            {
                Undo.RecordObject(target, undoName);
            }
        }

        private static void SetParent(
            Transform child,
            Transform parent,
            bool registerUndo,
            string undoName)
        {
            if (registerUndo)
            {
                Undo.SetTransformParent(child, parent, undoName);
            }
            else
            {
                child.SetParent(parent, true);
            }
        }

        private static void MarkSceneDirty(Scene scene)
        {
            if (scene.IsValid() && scene.isLoaded)
            {
                EditorSceneManager.MarkSceneDirty(scene);
            }
        }
    }
}

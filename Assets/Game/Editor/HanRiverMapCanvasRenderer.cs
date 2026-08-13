using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace HanRiverRPG.Editor
{
    /// <summary>
    /// Renders the loaded 2D scene into an IMGUI rectangle without borrowing or changing a
    /// scene camera. The private camera and render texture are editor-only, hidden, and never
    /// saved with the scene.
    /// </summary>
    internal sealed class HanRiverMapCanvasRenderer : IDisposable
    {
        private readonly struct RendererVisibilityState
        {
            internal RendererVisibilityState(Renderer renderer)
            {
                Renderer = renderer;
                ForceRenderingOff = renderer.forceRenderingOff;
            }

            internal Renderer Renderer { get; }
            internal bool ForceRenderingOff { get; }
        }

        private const string CameraName = "Han River Map Canvas Camera";
        private const string TextureName = "Han River Map Canvas Texture";
        private const int DepthBufferBits = 24;
        private const int MinimumTextureDimension = 32;
        private const int MaximumTextureDimension = 4096;
        private const float DefaultOrthographicSize = 5f;
        private const float MinimumOrthographicSize = 0.1f;
        private const float MaximumOrthographicSize = 500f;
        private const float DefaultCameraZ = -10f;
        private const float ZoomStep = 1.12f;

        private GameObject cameraObject;
        private Camera renderCamera;
        private RenderTexture renderTexture;
        private Camera resolvedSourceCamera;
        private Rect guiRect;
        private Vector2 viewCenter;
        private float orthographicSize = DefaultOrthographicSize;
        private float cameraZ = DefaultCameraZ;
        private int textureWidth;
        private int textureHeight;
        private int sceneHandle = -1;
        private bool viewInitialized;
        private bool disposed;

        internal Rect GUIRect => guiRect;

        internal Vector2 ViewCenter
        {
            get => viewCenter;
            set => viewCenter = value;
        }

        internal float OrthographicSize
        {
            get => orthographicSize;
            set => orthographicSize = Mathf.Clamp(value, MinimumOrthographicSize, MaximumOrthographicSize);
        }

        internal float WorldUnitsPerPoint =>
            HasUsableRect(guiRect) ? (orthographicSize * 2f) / guiRect.height : 0f;

        internal RenderTexture Texture => renderTexture;

        internal bool ContainsGUIPoint(Vector2 guiPoint) =>
            HasUsableRect(guiRect) && guiRect.Contains(guiPoint);

        /// <summary>
        /// Renders <paramref name="scene"/> into <paramref name="destination"/>. Call this from
        /// EditorWindow.OnGUI. A supplied source camera contributes only visual settings and the
        /// initial view; it is never modified.
        /// </summary>
        internal void Render(Rect destination, Scene scene, Camera source = null)
        {
            ThrowIfDisposed();
            guiRect = destination;

            if (!HasUsableRect(destination) || !scene.IsValid() || !scene.isLoaded)
            {
                DrawEmptyCanvas(destination);
                return;
            }

            HandleSceneChange(scene);
            Camera effectiveSource = source != null && source != renderCamera
                ? source
                : ResolveSourceCamera(scene);

            if (!viewInitialized)
            {
                InitializeView(effectiveSource);
            }

            EnsureCamera();
            EnsureRenderTexture(destination);
            ConfigureCamera(effectiveSource, destination);

            Event currentEvent = Event.current;
            if (currentEvent != null && currentEvent.type != EventType.Repaint)
            {
                return;
            }

            List<RendererVisibilityState> hiddenRenderers =
                HideRenderersOutsideScene(scene);
            RenderTexture previousActive = RenderTexture.active;
            try
            {
                renderCamera.targetTexture = renderTexture;
                renderCamera.Render();
            }
            finally
            {
                RestoreRendererVisibility(hiddenRenderers);
                RenderTexture.active = previousActive;
            }

            if (currentEvent != null)
            {
                GUI.DrawTexture(destination, renderTexture, ScaleMode.StretchToFill, false);
            }
        }

        private static List<RendererVisibilityState> HideRenderersOutsideScene(Scene targetScene)
        {
            var states = new List<RendererVisibilityState>();
            for (int sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
            {
                Scene candidate = SceneManager.GetSceneAt(sceneIndex);
                if (!candidate.IsValid() ||
                    !candidate.isLoaded ||
                    candidate.handle == targetScene.handle)
                {
                    continue;
                }

                GameObject[] roots = candidate.GetRootGameObjects();
                for (int rootIndex = 0; rootIndex < roots.Length; rootIndex++)
                {
                    Renderer[] renderers = roots[rootIndex].GetComponentsInChildren<Renderer>(true);
                    for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
                    {
                        Renderer renderer = renderers[rendererIndex];
                        if (renderer == null)
                        {
                            continue;
                        }

                        states.Add(new RendererVisibilityState(renderer));
                        renderer.forceRenderingOff = true;
                    }
                }
            }

            return states;
        }

        private static void RestoreRendererVisibility(List<RendererVisibilityState> states)
        {
            for (int index = states.Count - 1; index >= 0; index--)
            {
                RendererVisibilityState state = states[index];
                if (state.Renderer != null)
                {
                    state.Renderer.forceRenderingOff = state.ForceRenderingOff;
                }
            }
        }

        /// <summary>
        /// Moves the map as if the user dragged it by <paramref name="guiDelta"/> GUI points.
        /// Positive X drags the map right; positive Y drags it down.
        /// </summary>
        internal void Pan(Vector2 guiDelta)
        {
            if (!HasUsableRect(guiRect))
            {
                return;
            }

            float unitsPerPoint = WorldUnitsPerPoint;
            viewCenter += new Vector2(-guiDelta.x * unitsPerPoint, guiDelta.y * unitsPerPoint);
        }

        /// <summary>
        /// Applies an IMGUI scroll-wheel delta while keeping the world point beneath the cursor
        /// stationary. Positive delta zooms out and negative delta zooms in.
        /// </summary>
        internal void ZoomAt(Vector2 guiPoint, float scrollDelta)
        {
            if (!HasUsableRect(guiRect) || Mathf.Approximately(scrollDelta, 0f))
            {
                return;
            }

            Vector3 anchorBeforeZoom = GUIToWorld(guiPoint);
            float zoomFactor = Mathf.Pow(ZoomStep, scrollDelta);
            orthographicSize = Mathf.Clamp(
                orthographicSize * zoomFactor,
                MinimumOrthographicSize,
                MaximumOrthographicSize);
            Vector3 anchorAfterZoom = GUIToWorld(guiPoint);
            viewCenter += (Vector2)(anchorBeforeZoom - anchorAfterZoom);
        }

        /// <summary>Converts an EditorWindow GUI point to the map's XY plane.</summary>
        internal Vector3 GUIToWorld(Vector2 guiPoint, float worldZ = 0f)
        {
            if (!HasUsableRect(guiRect))
            {
                return new Vector3(viewCenter.x, viewCenter.y, worldZ);
            }

            float worldHeight = orthographicSize * 2f;
            float worldWidth = worldHeight * (guiRect.width / guiRect.height);
            float normalizedX = (guiPoint.x - guiRect.x) / guiRect.width;
            float normalizedY = (guiPoint.y - guiRect.y) / guiRect.height;

            return new Vector3(
                viewCenter.x + (normalizedX - 0.5f) * worldWidth,
                viewCenter.y + (0.5f - normalizedY) * worldHeight,
                worldZ);
        }

        /// <summary>Converts a world point on the map's XY plane to EditorWindow GUI space.</summary>
        internal Vector2 WorldToGUI(Vector3 worldPoint)
        {
            if (!HasUsableRect(guiRect))
            {
                return guiRect.center;
            }

            float worldHeight = orthographicSize * 2f;
            float worldWidth = worldHeight * (guiRect.width / guiRect.height);
            float normalizedX = (worldPoint.x - viewCenter.x) / worldWidth + 0.5f;
            float normalizedY = 0.5f - (worldPoint.y - viewCenter.y) / worldHeight;

            return new Vector2(
                guiRect.x + normalizedX * guiRect.width,
                guiRect.y + normalizedY * guiRect.height);
        }

        internal void SetView(Vector2 center, float size)
        {
            viewCenter = center;
            OrthographicSize = size;
            viewInitialized = true;
        }

        internal void ResetView(Camera source = null)
        {
            viewInitialized = false;
            InitializeView(source);
        }

        /// <summary>Frames world bounds inside the current canvas while retaining some padding.</summary>
        internal void FrameBounds(Bounds bounds, float padding = 1.1f)
        {
            float aspect = HasUsableRect(guiRect) ? guiRect.width / guiRect.height : 1f;
            float verticalHalfSize = Mathf.Max(bounds.extents.y, bounds.extents.x / Mathf.Max(aspect, 0.001f));
            viewCenter = new Vector2(bounds.center.x, bounds.center.y);
            orthographicSize = Mathf.Clamp(
                Mathf.Max(MinimumOrthographicSize, verticalHalfSize * Mathf.Max(1f, padding)),
                MinimumOrthographicSize,
                MaximumOrthographicSize);
            viewInitialized = true;
        }

        internal void InvalidateSourceCamera()
        {
            resolvedSourceCamera = null;
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            ReleaseRenderTexture();

            if (cameraObject != null)
            {
                Object.DestroyImmediate(cameraObject);
            }

            cameraObject = null;
            renderCamera = null;
            resolvedSourceCamera = null;
            sceneHandle = -1;
        }

        private void HandleSceneChange(Scene scene)
        {
            if (sceneHandle == scene.handle)
            {
                return;
            }

            sceneHandle = scene.handle;
            resolvedSourceCamera = null;
            viewInitialized = false;
        }

        private void InitializeView(Camera source)
        {
            if (source != null)
            {
                Vector3 sourcePosition = source.transform.position;
                viewCenter = new Vector2(sourcePosition.x, sourcePosition.y);
                cameraZ = sourcePosition.z;
                orthographicSize = source.orthographic
                    ? Mathf.Clamp(source.orthographicSize, MinimumOrthographicSize, MaximumOrthographicSize)
                    : DefaultOrthographicSize;
            }
            else
            {
                viewCenter = Vector2.zero;
                cameraZ = DefaultCameraZ;
                orthographicSize = DefaultOrthographicSize;
            }

            viewInitialized = true;
        }

        private Camera ResolveSourceCamera(Scene scene)
        {
            if (resolvedSourceCamera != null && resolvedSourceCamera.gameObject.scene == scene)
            {
                return resolvedSourceCamera;
            }

            resolvedSourceCamera = null;
            Camera firstCamera = null;
            Camera firstEnabledCamera = null;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int rootIndex = 0; rootIndex < roots.Length; rootIndex++)
            {
                Camera[] cameras = roots[rootIndex].GetComponentsInChildren<Camera>(true);
                for (int cameraIndex = 0; cameraIndex < cameras.Length; cameraIndex++)
                {
                    Camera candidate = cameras[cameraIndex];
                    if (candidate == null || candidate == renderCamera)
                    {
                        continue;
                    }

                    firstCamera ??= candidate;
                    if (candidate.enabled && candidate.gameObject.activeInHierarchy)
                    {
                        firstEnabledCamera ??= candidate;
                        if (candidate.CompareTag("MainCamera"))
                        {
                            resolvedSourceCamera = candidate;
                            return resolvedSourceCamera;
                        }
                    }
                }
            }

            resolvedSourceCamera = firstEnabledCamera != null ? firstEnabledCamera : firstCamera;
            return resolvedSourceCamera;
        }

        private void EnsureCamera()
        {
            if (renderCamera != null)
            {
                return;
            }

            cameraObject = EditorUtility.CreateGameObjectWithHideFlags(
                CameraName,
                HideFlags.HideAndDontSave | HideFlags.NotEditable,
                typeof(Camera));
            renderCamera = cameraObject.GetComponent<Camera>();
            renderCamera.enabled = false;
            renderCamera.orthographic = true;
            renderCamera.allowHDR = false;
            renderCamera.allowMSAA = false;
            renderCamera.allowDynamicResolution = false;
            renderCamera.useOcclusionCulling = false;
            renderCamera.stereoTargetEye = StereoTargetEyeMask.None;
        }

        private void ConfigureCamera(Camera source, Rect destination)
        {
            renderCamera.clearFlags = CameraClearFlags.SolidColor;
            renderCamera.backgroundColor = new Color(0.055f, 0.065f, 0.08f, 1f);
            renderCamera.cullingMask = source != null ? source.cullingMask : ~0;
            renderCamera.renderingPath = source != null ? source.renderingPath : RenderingPath.UsePlayerSettings;
            renderCamera.transparencySortMode = source != null
                ? source.transparencySortMode
                : TransparencySortMode.Default;
            renderCamera.transparencySortAxis = source != null
                ? source.transparencySortAxis
                : Vector3.up;
            renderCamera.nearClipPlane = source != null ? Mathf.Max(0.01f, source.nearClipPlane) : 0.01f;
            renderCamera.farClipPlane = source != null
                ? Mathf.Max(renderCamera.nearClipPlane + 1f, source.farClipPlane)
                : 2000f;
            renderCamera.orthographic = true;
            renderCamera.orthographicSize = orthographicSize;
            renderCamera.aspect = destination.width / destination.height;
            renderCamera.rect = new Rect(0f, 0f, 1f, 1f);
            renderCamera.transform.SetPositionAndRotation(
                new Vector3(viewCenter.x, viewCenter.y, cameraZ),
                Quaternion.identity);
        }

        private void EnsureRenderTexture(Rect destination)
        {
            float pointsToPixels = Mathf.Max(1f, EditorGUIUtility.pixelsPerPoint);
            float maximumScale = Mathf.Min(
                MaximumTextureDimension / Mathf.Max(1f, destination.width),
                MaximumTextureDimension / Mathf.Max(1f, destination.height));
            float renderScale = Mathf.Min(pointsToPixels, maximumScale);
            int requestedWidth = Mathf.Clamp(
                Mathf.CeilToInt(destination.width * renderScale),
                MinimumTextureDimension,
                MaximumTextureDimension);
            int requestedHeight = Mathf.Clamp(
                Mathf.CeilToInt(destination.height * renderScale),
                MinimumTextureDimension,
                MaximumTextureDimension);

            if (renderTexture != null && renderTexture.IsCreated() &&
                requestedWidth == textureWidth && requestedHeight == textureHeight)
            {
                return;
            }

            ReleaseRenderTexture();
            textureWidth = requestedWidth;
            textureHeight = requestedHeight;
            renderTexture = new RenderTexture(
                textureWidth,
                textureHeight,
                DepthBufferBits,
                RenderTextureFormat.ARGB32,
                RenderTextureReadWrite.Default)
            {
                name = TextureName,
                hideFlags = HideFlags.HideAndDontSave,
                antiAliasing = 1,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                useMipMap = false,
                autoGenerateMips = false
            };
            renderTexture.Create();
        }

        private void ReleaseRenderTexture()
        {
            if (renderCamera != null && renderCamera.targetTexture == renderTexture)
            {
                renderCamera.targetTexture = null;
            }

            if (renderTexture != null)
            {
                if (renderTexture.IsCreated())
                {
                    renderTexture.Release();
                }

                Object.DestroyImmediate(renderTexture);
            }

            renderTexture = null;
            textureWidth = 0;
            textureHeight = 0;
        }

        private static void DrawEmptyCanvas(Rect destination)
        {
            Event currentEvent = Event.current;
            if (currentEvent != null && currentEvent.type == EventType.Repaint && HasUsableRect(destination))
            {
                EditorGUI.DrawRect(destination, new Color(0.10f, 0.11f, 0.13f, 1f));
            }
        }

        private static bool HasUsableRect(Rect rect) =>
            rect.width >= 1f && rect.height >= 1f &&
            !float.IsNaN(rect.width) && !float.IsNaN(rect.height);

        private void ThrowIfDisposed()
        {
            if (disposed)
            {
                throw new ObjectDisposedException(nameof(HanRiverMapCanvasRenderer));
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace LifeVerse.Unity.UI
{
    /// <summary>A model shown turning in a small picture, in a corner of the world far from everything (its own camera and light, nothing of the island in the frame).</summary>
    public sealed class ModelPreview : IDisposable
    {
        public readonly Image Image = new Image(); public RenderTexture Texture { get; private set; }
        private readonly GameObject _stage; private GameObject _model; private int _generation;
        public const float StageY = -3600f;
        public bool Loaded { get; private set; }
        public string Problem { get; private set; } = "";

        /// <param name="aside">Where its stage goes, sideways (metres): two previews open at once must not share a corner.</param>
        public ModelPreview(int width, int height, float aside = 0f)
        {
            Image.style.width = width; Image.style.height = height; Image.style.borderTopLeftRadius = Image.style.borderTopRightRadius = Image.style.borderBottomLeftRadius = Image.style.borderBottomRightRadius = 12; Image.style.backgroundColor = new Color(.1f, .15f, .18f);
            Texture = new RenderTexture(width * 2, height * 2, 24, RenderTextureFormat.ARGB32) { name = "Model preview" }; Image.image = Texture;
            _stage = new GameObject("Model preview stage"); _stage.transform.position = new Vector3(aside, StageY, 0);
            var cam = new GameObject("Camera"); cam.transform.SetParent(_stage.transform, false); cam.transform.localPosition = new Vector3(0f, .25f, -3.2f); cam.transform.localRotation = Quaternion.Euler(5f, 0f, 0f);
            var camera = cam.AddComponent<Camera>(); camera.targetTexture = Texture; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.1f, .15f, .18f); camera.fieldOfView = 35f; camera.nearClipPlane = .1f; camera.farClipPlane = 30f; var data = cam.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
            // neither the sky of the island (HDRP does not read the clear flags of the camera) nor its fog belong in the little picture
            data.clearColorMode = UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData.ClearColorMode.Color; data.backgroundColorHDR = new Color(.1f, .15f, .18f, 1f);
            data.customRenderingSettings = true; data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)UnityEngine.Rendering.HighDefinition.FrameSettingsField.AtmosphericScattering] = true;
            data.renderingPathCustomFrameSettings.SetEnabled(UnityEngine.Rendering.HighDefinition.FrameSettingsField.AtmosphericScattering, false);
            var lightObject = new GameObject("Key light"); lightObject.transform.SetParent(_stage.transform, false); lightObject.transform.rotation = Quaternion.Euler(35f, 150f, 0f); var light = lightObject.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 3.5f;
            var hd = lightObject.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalLightData>(); hd.SetIntensity(30000f, UnityEngine.Rendering.LightUnit.Lux);
            Image.schedule.Execute(() => { if (_model != null) _model.transform.Rotate(0f, 40f * Time.unscaledDeltaTime * .03f * 30f, 0f, Space.World); }).Every(30);
        }

        /// <summary>Shows a GLB (the bytes the platform would get), scaled to fit the picture.</summary>
        public async Task Show(byte[] glb)
        {
            var generation = ++_generation; Clear(); Loaded = false; Problem = "";
            try
            {
                var gltf = new GLTFast.GltfImport(); var ok = await gltf.LoadGltfBinary(glb, new Uri("file:///preview.glb")); if (generation != _generation) return; if (!ok) { Problem = "Não foi possível desenhar o modelo."; return; }
                var holder = new GameObject("Model"); holder.transform.SetParent(_stage.transform, false); var content = new GameObject("Content"); content.transform.SetParent(holder.transform, false);
                if (!await gltf.InstantiateMainSceneAsync(content.transform) || generation != _generation) { UnityEngine.Object.Destroy(holder); return; }
                var renderers = content.GetComponentsInChildren<Renderer>(true); if (renderers.Length == 0) { UnityEngine.Object.Destroy(holder); Problem = "O modelo não tem nada para desenhar."; return; }
                var bounds = renderers[0].bounds; foreach (var r in renderers) bounds.Encapsulate(r.bounds); var longest = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z)); var factor = longest > 1e-5f ? 1.7f / longest : 1f;
                holder.transform.localScale = Vector3.one * factor; holder.transform.localPosition = -(bounds.center - _stage.transform.position) * factor; _model = holder; Loaded = true;
            }
            catch (Exception exception) when (!(exception is OutOfMemoryException)) { Problem = "Não foi possível desenhar o modelo: " + exception.Message; }
        }

        private void Clear() { if (_model != null) UnityEngine.Object.Destroy(_model); _model = null; }

        public void Dispose() { _generation++; if (_stage != null) UnityEngine.Object.Destroy(_stage); if (Texture != null) { Texture.Release(); UnityEngine.Object.Destroy(Texture); } }
    }
}

using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using UnityEngine.Experimental.Rendering;

namespace Minakuchi.Sky
{
    public sealed class CloudVolumeFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader cloudShader;
        [SerializeField] private TextAsset cloudNoiseData;
        private Texture3D noise;
        private Texture3D bakedVolume;
        private TextAsset bakedSource;
        private Texture2D distantImage;
        private Material material;
        private CloudPass pass;

        public override void Create()
        {
            CoreUtils.Destroy(material);
            CoreUtils.Destroy(noise);
            CoreUtils.Destroy(bakedVolume);
            bakedSource = null;
            bakedVolume = null;
            noise = null;
            CoreUtils.Destroy(distantImage);
            if (cloudShader) material = CoreUtils.CreateEngineMaterial(cloudShader);
            distantImage = null;
            pass = new CloudPass { renderPassEvent = RenderPassEvent.BeforeRenderingTransparents };
            pass.ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        private void CreateVolumeNoise()
        {
            if (cloudNoiseData && cloudNoiseData.bytes.Length == 64 * 64 * 64 * 4)
            {
                noise = new Texture3D(64, 64, 64, TextureFormat.RGBA32, false)
                {
                    name = "立体雲の形状ノイズ", wrapMode = TextureWrapMode.Repeat,
                    filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave
                };
                noise.SetPixelData(cloudNoiseData.bytes, 0);
                noise.Apply(false, true);
            }
        }

        private void BindBakedVolume(TextAsset source)
        {
            if (source != bakedSource)
            {
                CoreUtils.Destroy(bakedVolume);
                bakedVolume = null;
                bakedSource = source;
                if (source)
                {
                    var data = source.bytes;
                    if (data.Length == 128 * 32 * 128 * 4 && SystemInfo.maxTexture3DSize >= 128)
                    {
                        bakedVolume = new Texture3D(128, 32, 128, TextureFormat.RGBA32, false)
                        {
                            name = "立体雲の形と3方向の影", filterMode = FilterMode.Bilinear,
                            wrapMode = TextureWrapMode.Repeat, hideFlags = HideFlags.HideAndDontSave
                        };
                        bakedVolume.wrapModeV = TextureWrapMode.Clamp;
                        bakedVolume.SetPixelData(data, 0);
                        bakedVolume.Apply(false, true);
                    }
                    else Debug.LogWarning("雲のベイクデータを使えないため、従来の立体雲に戻します。", source);
                }
            }
            CoreUtils.SetKeyword(material, "_BAKED_VOLUME_CLOUDS", bakedVolume != null);
            if (bakedVolume) material.SetTexture("_BakedCloudVolume", bakedVolume);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var camera = renderingData.cameraData;
            if (camera.cameraType == CameraType.Preview || camera.cameraType == CameraType.Reflection
                || camera.renderType == CameraRenderType.Overlay) return;
            // 雲を描くのは、プレイ用（MainCamera）と演出用（CinematicCamera）のカメラだけ。
            // ミニマップ・プレイヤー状態UIのサブカメラ（Untagged）には描かない（2026-11-17 川又）。
            if (camera.cameraType == CameraType.Game
                && !camera.camera.CompareTag("MainCamera")
                && !camera.camera.CompareTag("CinematicCamera")) return;
            var controller = SkyTransitionController.Active;
            if (!material || !controller || !controller.PrepareCloudVolume(material)) return;
            float weight = controller.LayeredCloudWeight(camera.camera.transform.position.y);
            if (weight < 1f)
            {
                pass.fastVolume = controller.FastVolumeClouds;
                BindBakedVolume(controller.BakedCloudData);
                CoreUtils.SetKeyword(material, "_FAST_VOLUME_CLOUDS", pass.fastVolume);
                if (!noise) CreateVolumeNoise();
                if (noise) material.SetTexture("_CloudNoise", noise);
                else weight = 1f;
            }
            if (weight > 0f)
            {
                if (!distantImage) distantImage = DistantCloudImage.Create(256);
                material.SetTexture("_DistantCloudImage", distantImage);
            }
            material.SetFloat("_LayeredWeight", weight);
            pass.layered = weight >= 1f;
            pass.material = material;
            renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(bakedVolume);
            CoreUtils.Destroy(material);
            CoreUtils.Destroy(noise);
            CoreUtils.Destroy(distantImage);
        }

        private sealed class CloudPass : ScriptableRenderPass
        {
            public Material material;
            public bool layered;
            public bool fastVolume;
            private sealed class PassData { public Material material; public Vector4 texelSize; }
            private static readonly int BufferId = Shader.PropertyToID("_CloudVolumeBuffer");
            private static readonly int TexelId = Shader.PropertyToID("_CloudVolumeBuffer_TexelSize");

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frameData)
            {
                var resources = frameData.Get<UniversalResourceData>();
                if (!resources.cameraDepthTexture.IsValid()) return;
                if (layered)
                {
                    using var builder = graph.AddRasterRenderPass<PassData>("軽量雲（画像3層と通過時の霧）", out var data);
                    data.material = material;
                    builder.UseTexture(resources.cameraDepthTexture, AccessFlags.Read);
                    builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                    builder.SetRenderFunc((PassData d, RasterGraphContext context) =>
                        context.cmd.DrawProcedural(Matrix4x4.identity, d.material, 2, MeshTopology.Triangles, 3, 1));
                    return;
                }
                var camera = frameData.Get<UniversalCameraData>();
                int divisor = fastVolume ? 3 : 2;
                int width = Mathf.Max(1, (camera.cameraTargetDescriptor.width + divisor - 1) / divisor);
                int height = Mathf.Max(1, (camera.cameraTargetDescriptor.height + divisor - 1) / divisor);
                var desc = new TextureDesc(width, height, xrReady: camera.xr.enabled)
                {
                    name = "雲の散乱光と透過率", colorFormat = GraphicsFormat.R16G16B16A16_SFloat,
                    clearBuffer = false, filterMode = FilterMode.Point
                };
                var volume = graph.CreateTexture(desc);
                using (var builder = graph.AddRasterRenderPass<PassData>("立体雲と自己遮光", out var data))
                {
                    data.material = material;
                    builder.UseTexture(resources.cameraDepthTexture, AccessFlags.Read);
                    builder.SetRenderAttachment(volume, 0, AccessFlags.Write);
                    builder.SetGlobalTextureAfterPass(volume, BufferId);
                    builder.SetRenderFunc((PassData d, RasterGraphContext context) =>
                        context.cmd.DrawProcedural(Matrix4x4.identity, d.material, 0, MeshTopology.Triangles, 3, 1));
                }
                using (var builder = graph.AddRasterRenderPass<PassData>("雲の段差除去と奥行き合成", out var data))
                {
                    data.material = material;
                    data.texelSize = new Vector4(1f / width, 1f / height, width, height);
                    builder.UseTexture(volume, AccessFlags.Read);
                    builder.UseTexture(resources.cameraDepthTexture, AccessFlags.Read);
                    builder.SetRenderAttachment(resources.activeColorTexture, 0, AccessFlags.ReadWrite);
                    builder.SetRenderFunc((PassData d, RasterGraphContext context) =>
                    {
                        var properties = new MaterialPropertyBlock();
                        properties.SetVector(TexelId, d.texelSize);
                        context.cmd.DrawProcedural(Matrix4x4.identity, d.material, 1, MeshTopology.Triangles, 3, 1, properties);
                    });
                }
            }
        }
    }
}

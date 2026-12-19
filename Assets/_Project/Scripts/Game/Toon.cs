using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace VampireSpawn.Game
{
    // Toon trial #205: a screen outline on every base game camera, banded light in SeeThroughLit (props, and unit twins made at spawn).
    // Injected from code so the URP renderer asset stays untouched.
    public static class Toon
    {
        [Flags] public enum Mode { Off = 0, Outline = 1, Shade = 2, Both = 3 }

        static readonly int ShadeId = Shader.PropertyToID("_ToonShade");
        static Mode? current;
        static OutlinePass pass;

        // Units read it when they spawn, so changing Shade needs the stage reopened.
        public static Mode Current
        {
            get => current ??= (Mode)PlayerPrefs.GetInt("toonMode", (int)Mode.Both);
            set { current = value; PlayerPrefs.SetInt("toonMode", (int)value); }
        }

        public static bool Shade => (Current & Mode.Shade) != 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.beginCameraRendering += Begin;
        }

        static void Begin(ScriptableRenderContext _, Camera cam)
        {
            Shader.SetGlobalFloat(ShadeId, Shade ? 1f : 0f);
            if ((Current & Mode.Outline) == 0 || cam.cameraType != CameraType.Game) return;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data.renderType != CameraRenderType.Base) return;
            if (pass == null)
            {
                var shader = Resources.Load<Shader>("Shaders/ToonOutline");
                if (shader == null) return;
                pass = new OutlinePass(CoreUtils.CreateEngineMaterial(shader));
            }
            data.scriptableRenderer.EnqueuePass(pass);
        }

        sealed class OutlinePass : ScriptableRenderPass
        {
            sealed class Data { public TextureHandle source; public Material material; }

            readonly Material material;

            public OutlinePass(Material material)
            {
                this.material = material;
                // Before transparents, so tile marks, outlines and VFX draw over the lines.
                renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
                requiresIntermediateTexture = true;
                ConfigureInput(ScriptableRenderPassInput.Depth | ScriptableRenderPassInput.Normal);
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var res = frame.Get<UniversalResourceData>();
                if (res.isActiveTargetBackBuffer) return;
                var source = res.activeColorTexture;
                var desc = graph.GetTextureDesc(source);
                desc.name = "_ToonOutlineColor";
                desc.clearBuffer = false;
                var target = graph.CreateTexture(desc);
                using (var builder = graph.AddRasterRenderPass<Data>("Toon Outline", out var data))
                {
                    data.source = source;
                    data.material = material;
                    builder.UseTexture(source);
                    if (res.cameraDepthTexture.IsValid()) builder.UseTexture(res.cameraDepthTexture);
                    if (res.cameraNormalsTexture.IsValid()) builder.UseTexture(res.cameraNormalsTexture);
                    builder.UseAllGlobalTextures(true);
                    builder.SetRenderAttachment(target, 0);
                    builder.SetRenderFunc((Data d, RasterGraphContext ctx) => Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1f, 1f, 0f, 0f), d.material, 0));
                }
                res.cameraColor = target;
            }
        }
    }
}

using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Assets.Scripts.Core.Highlight
{
    /// <summary>
    /// Pixelovy svitici obrys kolem rendereru s bitem HighlightManager.RenderingLayerBit.
    /// 1) renderery do masky bez depth testu (obrys prosvita pres popredi),
    /// 2) fullscreen: pixely do vzdalenosti Thickness od masky dostanou HDR barvu.
    /// Vkladat Before Post Process, at obrys rozzari bloom.
    /// </summary>
    public class HighlightOutlinePass : CustomPass
    {
        [ColorUsage(false)] public Color OutlineColor = new(1f, 0.85f, 0.4f);
        [Tooltip("Nasobi barvu; nad 1 obrys rozzari bloom")]
        [Min(0)] public float Intensity = 4f;
        [Tooltip("Tloustka obrysu v pixelech")]
        [Range(0.5f, 8f)] public float Thickness = 2f;
        public Shader MaskShader;
        public Shader OutlineShader;

        private Material maskMaterial;
        private Material outlineMaterial;
        private RTHandle mask;

        private static readonly int maskId = Shader.PropertyToID("_HighlightMask");
        private static readonly int colorId = Shader.PropertyToID("_HighlightColor");
        private static readonly int thicknessId = Shader.PropertyToID("_HighlightThickness");

        protected override void Setup(ScriptableRenderContext renderContext, CommandBuffer cmd)
        {
            if (!MaskShader)
                MaskShader = Shader.Find("Hidden/Highlight/Mask");
            if (!OutlineShader)
                OutlineShader = Shader.Find("Hidden/Highlight/Outline");
            maskMaterial = CoreUtils.CreateEngineMaterial(MaskShader);
            outlineMaterial = CoreUtils.CreateEngineMaterial(OutlineShader);
            mask = RTHandles.Alloc(Vector2.one, TextureXR.slices, dimension: TextureXR.dimension,
                colorFormat: GraphicsFormat.R8_UNorm, useDynamicScale: true, name: "HighlightMask");
        }

        protected override void Execute(CustomPassContext ctx)
        {
            var game = Game.Instance;
            if (!game || game.Highlights == null || !game.Highlights.HasAny)
                return;

            CoreUtils.SetRenderTarget(ctx.cmd, mask, ClearFlag.Color, Color.clear);
            CustomPassUtils.DrawRenderers(ctx, ~0, overrideMaterial: maskMaterial,
                renderingLayerMask: HighlightManager.RenderingLayerBit);

            ctx.propertyBlock.SetTexture(maskId, mask);
            // SetVector, ne SetColor: ta by prevadela sRGB->linear az po vynasobeni intenzitou
            ctx.propertyBlock.SetVector(colorId, OutlineColor.linear * Intensity);
            ctx.propertyBlock.SetFloat(thicknessId, Thickness);
            CoreUtils.SetRenderTarget(ctx.cmd, ctx.cameraColorBuffer, ClearFlag.None);
            CoreUtils.DrawFullScreen(ctx.cmd, outlineMaterial, ctx.propertyBlock, shaderPassId: 0);
        }

        protected override void Cleanup()
        {
            CoreUtils.Destroy(maskMaterial);
            CoreUtils.Destroy(outlineMaterial);
            mask?.Release();
        }
    }
}

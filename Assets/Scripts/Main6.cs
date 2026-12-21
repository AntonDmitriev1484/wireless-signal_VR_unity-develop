/*
 *  Main6: variant of Main (see MainVariant.cs). Starts as Main5 - Main4's animated heatmap plus
 *  Main3's growing rays - but the Rays and Heatmap buttons choose which visualization to
 *  highlight by changing opacity instead of turning things on and off.
 *
 *    - Rays button:    RaysOpaque. True: filtered-path particles (and their growing rays) at
 *                      opacity 1, in either render mode; full paths as in Main5. False: alpha
 *                      capped at FADED_RAY_ALPHA. Applies to filtered paths only.
 *    - Full button:    (from Main2) full paths at 1 or 0.05, independent of the Rays button.
 *    - Heatmap button: HeatmapOpaque. True: every receiver spot is uploaded fully opaque. False:
 *                      uploaded with alpha FADED_HEATMAP_ALPHA.
 *
 *  The two are independent. The heatmap is always on: it is drawn as soon as Main6 is selected,
 *  with M_Heatmap_Transparent, whose base is completely see-through - only the uploaded receiver
 *  spots have any colour. Unlike Main4 there is no -120 dBm starting value: a receiver stays
 *  transparent until its first path arrives during the animation, and Restart clears it again.
 */

using UnityEngine;

public class Main6 : Main5
{
    public override string Name => "Main6";
    public override string Description => "Main5; Rays/Heatmap buttons toggle opacity";

    public const float FADED_RAY_ALPHA = 0.1f;
    public const float FADED_HEATMAP_ALPHA = 0.5f;
    private const string HEATMAP_MATERIAL = "M_Heatmap_Transparent";   // in Assets/Resources

    public bool RaysOpaque { get; private set; } = true;
    public bool HeatmapOpaque { get; private set; } = true;

    private Material heatmapMaterial;

    // Unreached receivers have no colour at all (transparent), rather than Main4's -120 dBm.
    protected override float UnreachedPower_dBm => float.NaN;

    public override float GetParticleAlpha(Main main, RayPathSet_v2 path, float powerFraction,
        Main.ParticleRenderMode mode)
    {
        float alpha = base.GetParticleAlpha(main, path, powerFraction, mode);

        // Full paths are governed by the Full button alone (Main2).
        if (main.IsFullPath(path)) return alpha;

        // Highlighted: filtered paths fully opaque, whatever the power (no opacity ramp).
        if (RaysOpaque) return 1f;
        return Mathf.Min(alpha, FADED_RAY_ALPHA);
    }

    public override void OnUpdate(Main main)
    {
        // Always on, from the moment Main6 is selected (and after anything clears it).
        if (!main.HeatmapShown) main.ShowHeatmap();
        base.OnUpdate(main);
    }

    public override Material GetHeatmapMaterial(Main main)
    {
        if (heatmapMaterial == null)
        {
            heatmapMaterial = Resources.Load<Material>(HEATMAP_MATERIAL);
            if (heatmapMaterial == null)
                Debug.LogWarning($"Main6: Resources/{HEATMAP_MATERIAL} not found, using M_Heatmap.");
        }
        return heatmapMaterial;
    }

    public override float GetHeatmapAlpha(Main main) => HeatmapOpaque ? 1f : FADED_HEATMAP_ALPHA;

    public override bool IsRaysActive(Main main) => RaysOpaque;
    public override bool IsHeatmapActive(Main main) => HeatmapOpaque;

    public override bool OnToggleRays(Main main)
    {
        RaysOpaque = !RaysOpaque;
        // Particles (and the growing rays, which take the particles' colours) update even while
        // paused or finished.
        main.RefreshParticleAppearance();
        Debug.Log($"Main6: RaysOpaque = {RaysOpaque}");
        return true;
    }

    public override bool OnToggleHeatmap(Main main)
    {
        HeatmapOpaque = !HeatmapOpaque;
        if (main.HeatmapShown) main.RedrawHeatmap();
        else main.ShowHeatmap();
        Debug.Log($"Main6: HeatmapOpaque = {HeatmapOpaque}");
        return true;
    }

    public override void OnDeactivated(Main main)
    {
        base.OnDeactivated(main);
        // Main6 forced the heatmap on; leave the next variant with it off, as the others start.
        main.ClearHeatmap();
    }
}

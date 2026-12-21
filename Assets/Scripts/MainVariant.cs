/*
 *  Behaviour variants of Main, selected one at a time from the Design Menu (R).
 *
 *  A variant is not a separate component: Main stays the single MonoBehaviour that the scene's
 *  buttons and the task managers are wired to, and asks its current variant (Main.CurrentVariant)
 *  at the points where variants differ. Switching variant applies immediately, without restarting
 *  the animation or the session.
 *
 *  MainVariant itself is Main's own behaviour, listed as "Main". To add a variant, subclass it in
 *  its own file (Main2.cs, Main3.cs, ...), override what differs, and add it to Main.Variants.
 */

using UnityEngine;

public class MainVariant
{
    // Shown in the Design Menu's variant checklist.
    public virtual string Name => "Main";
    public virtual string Description => "one opacity scale for all paths";

    // Opacity (0..1) of the moving particle on `path`.
    //   powerFraction: where the particle's current power sits on the loaded paths' power scale -
    //                  1 = strongest starting power, 0 = weakest received power - or -1 when the
    //                  path has no per-point powers (old CSV layout).
    //   mode:          Opacity - power is shown by opacity; Color - power is shown by palette colour.
    public virtual float GetParticleAlpha(Main main, RayPathSet_v2 path, float powerFraction,
        Main.ParticleRenderMode mode)
    {
        if (mode == Main.ParticleRenderMode.Color) return 1f;
        return powerFraction < 0f ? 1f : powerFraction;
    }

    // Called every frame by Main.Update, after the particles have moved (or not, while paused),
    // for the selected variant only. For variants that draw extra things alongside the animation.
    public virtual void OnUpdate(Main main) { }

    // Called when the Design Menu switches away from this variant: remove anything it drew.
    public virtual void OnDeactivated(Main main) { }

    // Receiver position -> power (dBm) to draw on the heatmap, or null for the static heatmap
    // (each receiver's final RSS_dBm). Asked whenever the heatmap is (re)built.
    public virtual System.Collections.Generic.Dictionary<Vector3, float> GetHeatmapPowers(Main main) => null;

    // Called when the rays are restarted (Restart button or T), before they reset.
    public virtual void OnRestart(Main main) { }

    // Material for the heatmap slab, or null for Main's own (mat_heatmap). Asked whenever the
    // heatmap is (re)built.
    public virtual Material GetHeatmapMaterial(Main main) => null;

    // Alpha given to every heatmap colour uploaded to the slab. Only visible with a material that
    // honours per-point alpha (M_Heatmap_Transparent); M_Heatmap is opaque.
    public virtual float GetHeatmapAlpha(Main main) => 1f;

    // The Rays / Heatmap buttons. Return true to take the press over; false keeps Main's default
    // (drawing or clearing the static rays / the heatmap).
    public virtual bool OnToggleRays(Main main) => false;
    public virtual bool OnToggleHeatmap(Main main) => false;

    // The Full button (added to the main menu at runtime, shown only for variants that have it):
    // highlights the full path set.
    public virtual bool HasFullToggle => false;
    public virtual void OnToggleFull(Main main) { }

    // Whether each visualization is currently "on", for highlighting its menu button yellow.
    // Default: the static rays / heatmap are drawn; no Full toggle.
    public virtual bool IsRaysActive(Main main) => main.RaysShown;
    public virtual bool IsHeatmapActive(Main main) => main.HeatmapShown;
    public virtual bool IsFullActive(Main main) => false;
}

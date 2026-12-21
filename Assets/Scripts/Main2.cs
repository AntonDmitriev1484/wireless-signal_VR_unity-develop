/*
 *  Main2: variant of Main (see MainVariant.cs) that draws the demo's full and filtered path sets
 *  at separate opacities, so the filtered paths stand out against the faint full set.
 *
 *    Opacity mode - two opacity ranges over the same power scale:
 *      full paths:      0.05 (strongest) -> 0 (weakest)
 *      filtered paths:  1   (strongest) -> 0 (weakest)
 *    Color mode - the same palette colour scale for both sets, at fixed opacities:
 *      full paths:      0.05
 *      filtered paths:  1
 *
 *  The Full button (FullOpaque) raises the full paths' opacity from 0.05 to 1; pressing it again
 *  puts them back at 0.05. Main3-Main6 inherit it.
 *
 *  "Full" means loaded from Main's csvFile_Demo_full; every other path (filtered, lessons) is
 *  treated as filtered.
 */

public class Main2 : MainVariant
{
    public const float FULL_PATHS_MAX_OPACITY = 0.05f;
    public const float FILTERED_PATHS_MAX_OPACITY = 1f;
    public const float FULL_PATHS_HIGHLIGHTED_OPACITY = 1f;

    // Full button: true = full paths highlighted (opacity 1), false = faint (0.05).
    public bool FullOpaque { get; private set; }
    protected float FullPathsMaxOpacity => FullOpaque ? FULL_PATHS_HIGHLIGHTED_OPACITY : FULL_PATHS_MAX_OPACITY;

    public override string Name => "Main2";
    public override string Description => "full paths at 0.05, filtered at 1";

    public override float GetParticleAlpha(Main main, RayPathSet_v2 path, float powerFraction,
        Main.ParticleRenderMode mode)
    {
        float maxOpacity = main.IsFullPath(path) ? FullPathsMaxOpacity : FILTERED_PATHS_MAX_OPACITY;

        if (mode == Main.ParticleRenderMode.Color) return maxOpacity;
        return powerFraction < 0f ? maxOpacity : maxOpacity * powerFraction;
    }

    public override bool HasFullToggle => true;
    public override bool IsFullActive(Main main) => FullOpaque;

    public override void OnToggleFull(Main main)
    {
        FullOpaque = !FullOpaque;
        main.RefreshParticleAppearance();   // applies while paused or finished too
        UnityEngine.Debug.Log($"{Name}: FullOpaque = {FullOpaque}");
    }
}

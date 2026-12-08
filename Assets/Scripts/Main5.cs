/*
 *  Main5: variant of Main (see MainVariant.cs) that combines Main4 and Main3.
 *    - Main4: particle opacities as Main2, and the heatmap animated by path arrival
 *      (starts at -120 dBm on play, each receiver updates as its paths arrive, stays after
 *      completion, Restart resets it).
 *    - Main3: a growing ray behind every filtered-path particle.
 *
 *  C# allows one base class, so Main5 extends Main4 and runs its own Main3 instance for the
 *  rays, forwarding the per-frame, restart and deactivate hooks to it. Particle alpha and
 *  heatmap powers come from Main4 (and through it, Main2).
 */

using UnityEngine;

public class Main5 : Main4
{
    public override string Name => "Main5";
    public override string Description => "Main4 animated heatmap + Main3 growing rays";

    private readonly Main3 rays = new Main3();

    public override void OnUpdate(Main main)
    {
        base.OnUpdate(main);
        rays.OnUpdate(main);
    }

    public override void OnRestart(Main main)
    {
        base.OnRestart(main);
        rays.OnRestart(main);
    }

    public override void OnDeactivated(Main main)
    {
        base.OnDeactivated(main);
        rays.OnDeactivated(main);
    }
}

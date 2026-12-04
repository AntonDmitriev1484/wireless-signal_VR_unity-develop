/*
 *  Main3: variant of Main (see MainVariant.cs). Same particle opacities as Main2 - full paths
 *  faint (0.05), filtered paths at 1 - plus a growing ray behind every filtered-path particle.
 *
 *  Each filtered path gets a line that starts at the router and grows along the path behind its
 *  particle: through every interaction point the particle has passed, up to where it is now.
 *    - While the particle travels, the whole line takes the particle's current colour and
 *      opacity, so it changes at each reflection exactly as the particle does.
 *    - Once the particle reaches the receiver, the line takes the colour/opacity of the path's
 *      final (received) power and stays drawn.
 *  Lines are rebuilt from the animation every frame, so Restart (or T) shrinks them back to the
 *  router, a dataset reload replaces them, and switching to another variant removes them.
 *
 *  "Filtered" = any path not loaded from Main's csvFile_Demo_full (see Main.IsFullPath).
 */

using System.Collections.Generic;
using UnityEngine;

public class Main3 : Main2
{
    public override string Name => "Main3";
    public override string Description => "Main2 + growing rays on filtered paths";

    private GameObject lineGroup;
    private LineRenderer[] lines;          // per ray index; null for full paths
    private int builtForVersion = -1;
    private int builtForCount = -1;
    private Material lineMaterial;
    private readonly List<Vector3> points = new List<Vector3>();

    public override void OnUpdate(Main main)
    {
        if (builtForVersion != main.DataSetVersion || builtForCount != main.RayCount)
            Rebuild(main);

        if (lines == null) return;

        for (int i = 0; i < lines.Length; i++)
        {
            LineRenderer line = lines[i];
            if (line == null) continue;

            RayPathSet_v2 path = main.GetRayPath(i);
            List<Vector3> positions = path.PathPositions;
            bool complete = main.IsRayComplete(i);

            // Router -> every point already passed -> the particle (or the receiver, once arrived).
            points.Clear();
            if (complete)
            {
                points.AddRange(positions);
            }
            else
            {
                int passed = Mathf.Clamp(path.PathPositionsIdx, 0, positions.Count - 1);
                for (int k = 0; k <= passed; k++) points.Add(positions[k]);
                points.Add(main.GetParticlePosition(i));
            }

            line.positionCount = points.Count;
            for (int k = 0; k < points.Count; k++) line.SetPosition(k, points[k]);

            Color color = complete ? main.GetRayFinalColor(i) : main.GetParticleColor(i);
            line.startColor = color;
            line.endColor = color;
        }
    }

    public override void OnDeactivated(Main main) => DestroyLines();

    private void Rebuild(Main main)
    {
        DestroyLines();
        builtForVersion = main.DataSetVersion;
        builtForCount = main.RayCount;

        int count = main.RayCount;
        if (count == 0) return;

        // Sprites/Default: unlit and uses the vertex colour's alpha - the same shader the static
        // ray lines use.
        if (lineMaterial == null) lineMaterial = new Material(Shader.Find("Sprites/Default"));

        lineGroup = new GameObject("Main3_GrowingRays");
        lines = new LineRenderer[count];

        for (int i = 0; i < count; i++)
        {
            if (main.IsFullPath(main.GetRayPath(i))) continue;

            GameObject obj = new GameObject($"GrowingRay_{i}");
            obj.transform.SetParent(lineGroup.transform, false);

            LineRenderer line = obj.AddComponent<LineRenderer>();
            line.sharedMaterial = lineMaterial;
            line.useWorldSpace = true;
            line.startWidth = main.RayLineWidth;
            line.endWidth = main.RayLineWidth;
            line.numCapVertices = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 0;
            lines[i] = line;
        }
    }

    private void DestroyLines()
    {
        if (lineGroup != null) Object.Destroy(lineGroup);
        lineGroup = null;
        lines = null;
        builtForVersion = -1;
        builtForCount = -1;
    }
}

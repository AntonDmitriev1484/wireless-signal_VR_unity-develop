/*
 *  Main4: variant of Main (see MainVariant.cs). Same particle opacities as Main2 - full paths
 *  faint (0.05), filtered paths at 1 - plus an animated heatmap.
 *
 *  The heatmap CSV lists, per receiver (Rx_Number), the paths reaching it from shortest to
 *  longest, each with RSS_dBm_path_arrival: the receiver's RSS once that path has arrived. (The
 *  last one equals RSS_dBm, which the other variants draw as a static heatmap.)
 *
 *    - Every path's arrival time = its length (sum of its segments) / the particle speed, the
 *      same speed the moving rays use, so the heatmap and the rays share one clock.
 *    - At time 0 every receiver is at UnreachedPower_dBm: START_POWER_DBM (-120 dBm) here;
 *      Main6 uses NaN, which Main draws fully transparent.
 *    - When a path's arrival time has elapsed, its receiver takes that path's
 *      RSS_dBm_path_arrival, and its heatmap cell is recoloured.
 *    - A receiver's paths are applied in the order listed, and a path never arrives before the
 *      one listed ahead of it. Paths of equal length (ties, up to float noise) therefore still
 *      apply in the listed order, and each receiver always ends on its final RSS_dBm.
 *
 *  Several transmitters (Main.CombineHeatmapByMax, e.g. the interference step): every node's
 *  heatmap paths are merged. The listed-order rule applies per node and receiver, and a receiver
 *  takes the max of its current power and each arriving RSS_dBm_path_arrival, so the nodes do not
 *  overwrite one another.
 *
 *  The clock runs only while the rays play (it stops while paused). The heatmap appears when
 *  Play is first pressed, stays up after the animation completes, and Restart (or T) puts every
 *  receiver back to -120 dBm. Loading another dataset starts over.
 */

using System.Collections.Generic;
using UnityEngine;

public class Main4 : Main2
{
    public const float START_POWER_DBM = -120f;

    // Power of a receiver no path has reached yet. NaN = no colour (transparent heatmap cell).
    protected virtual float UnreachedPower_dBm => START_POWER_DBM;

    public override string Name => "Main4";
    public override string Description => "Main2 + heatmap animated by path arrival";

    private struct Arrival
    {
        public float time;      // seconds of animation after Play
        public Vector3 rx;      // receiver (path end) position: the heatmap cell
        public float power;     // RSS_dBm_path_arrival
        public int order;       // position in the CSV, to keep equal times in listed order
    }

    private List<Arrival> arrivals;                 // all paths, by arrival time
    private Dictionary<Vector3, float> powers;      // receiver -> current power
    private int nextArrival;
    private float elapsed;                          // animation time while playing
    private bool started;                           // Play pressed since the last reset
    private bool dirty;                             // powers changed since the last upload
    private int builtForVersion = -1;
    private bool combineByMax;                      // several transmitters share the heatmap

    public override void OnUpdate(Main main)
    {
        EnsureBuilt(main);
        if (arrivals == null) return;

        if (!main.RaysPaused)
        {
            // First Play since a reset: the heatmap appears with the particle animation.
            if (!started)
            {
                started = true;
                if (!main.HeatmapShown) main.ShowHeatmap();
            }
            elapsed += Time.deltaTime;
        }

        while (nextArrival < arrivals.Count && arrivals[nextArrival].time <= elapsed)
        {
            Arrival a = arrivals[nextArrival++];
            float current = powers[a.rx];
            powers[a.rx] = combineByMax && !float.IsNaN(current) && current != UnreachedPower_dBm
                ? Mathf.Max(current, a.power)
                : a.power;
            dirty = true;
        }

        if (dirty && main.HeatmapShown)
        {
            main.UpdateHeatmapPowers(powers);
            dirty = false;
        }
    }

    // The heatmap is (re)built from the current animated values, not the static RSS_dBm.
    public override Dictionary<Vector3, float> GetHeatmapPowers(Main main)
    {
        EnsureBuilt(main);
        if (powers == null) return null;
        dirty = false;
        return new Dictionary<Vector3, float>(powers);
    }

    public override void OnRestart(Main main)
    {
        ResetToStart();
        if (main.HeatmapShown) main.UpdateHeatmapPowers(powers);   // stays visible, at -120 dBm
        dirty = false;
    }

    public override void OnDeactivated(Main main)
    {
        // Main redraws a visible heatmap as the next variant shows it; just drop our state.
        arrivals = null;
        powers = null;
        builtForVersion = -1;
    }

    // ------------------------------------------------------------------

    private void EnsureBuilt(Main main)
    {
        if (builtForVersion == main.DataSetVersion) return;
        builtForVersion = main.DataSetVersion;
        Build(main);
    }

    private void Build(Main main)
    {
        IReadOnlyList<RayPathSet_v2> paths = main.HeatmapPaths;
        float speed = main.PropagationSpeed;
        combineByMax = main.CombineHeatmapByMax;

        arrivals = new List<Arrival>(paths.Count);
        powers = new Dictionary<Vector3, float>();
        // Per transmitter (heatmap file) and receiver: each node's paths keep their own order.
        Dictionary<(string, Vector3), float> lastTimeAtRx = new Dictionary<(string, Vector3), float>();

        for (int p = 0; p < paths.Count; p++)
        {
            RayPathSet_v2 path = paths[p];
            List<Vector3> points = path.PathPositions;
            if (points.Count == 0) continue;

            Vector3 rx = points[points.Count - 1];

            float length = 0f;
            for (int k = 0; k + 1 < points.Count; k++) length += Vector3.Distance(points[k], points[k + 1]);

            float time = speed > 0f ? length / speed : 0f;

            // Never before the path listed ahead of it for the same receiver.
            if (lastTimeAtRx.TryGetValue((path.SourceFile, rx), out float previous)) time = Mathf.Max(time, previous);
            lastTimeAtRx[(path.SourceFile, rx)] = time;

            float power = float.IsNaN(path.ArrivalPower_dBm) ? path.TotalPowerNum : path.ArrivalPower_dBm;

            arrivals.Add(new Arrival { time = time, rx = rx, power = power, order = p });
            powers[rx] = UnreachedPower_dBm;
        }

        // By time; equal times keep the CSV order.
        arrivals.Sort((a, b) => a.time != b.time ? a.time.CompareTo(b.time) : a.order.CompareTo(b.order));

        if (arrivals.Count == 0)
        {
            arrivals = null;
            powers = null;
        }

        ResetToStart();
    }

    private void ResetToStart()
    {
        elapsed = 0f;
        nextArrival = 0;
        started = false;
        dirty = true;

        if (powers == null) return;
        List<Vector3> keys = new List<Vector3>(powers.Keys);
        foreach (Vector3 rx in keys) powers[rx] = UnreachedPower_dBm;
    }
}

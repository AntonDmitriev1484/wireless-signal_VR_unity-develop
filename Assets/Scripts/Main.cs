/*
 *  Main: draws the loaded data. Holds no game state - Game decides what is shown and when, and
 *  DataLoader decides what is loaded; Main rebuilds its visuals whenever DataLoader loads.
 *
 *  What it draws:
 *    - Particles: one per loaded path, moving from the transmitter along the path at RaySpeed.
 *      Their colour (Color mode) or opacity (Opacity mode) follows the path's power.
 *    - Message text: riding each particle, and building up above the receiver as paths arrive.
 *    - Heatmap: a slab under the receivers, coloured as each path reaches its cell.
 *    - Growing rays: a line behind every filtered-path particle.
 *    - Tx / Rx markers, static ray lines with highlights, a direct line, and live intersection marks.
 *
 *  The three visualization buttons change opacity rather than hiding things:
 *    - Full  (FullOpaque):    full paths at opacity 1, else FULL_PATHS_FADED_ALPHA.
 *    - Paths (RaysOpaque):    filtered paths (and their growing rays) at 1, else at most
 *                             FADED_RAY_ALPHA.
 *    - Map   (HeatmapOpaque): heatmap cells at 1, else FADED_HEATMAP_ALPHA. The heatmap is always
 *                             on; a cell stays transparent until its first path arrives.
 *  Only one is on at a time (a radio group): pressing a button makes its layer opaque and fades
 *  the other two; pressing the one that is already on leaves it on. At start Full is on.
 */

using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

[RequireComponent(typeof(DataLoader))]
public class Main : MonoBehaviour
{
    // ---- Scene references (Inspector) ------------------------------------------------------------
    [SerializeField, Tooltip("Particle System to show rays move on paths")]
    private ParticleSystem particleSystem1;
    [SerializeField, Tooltip("Particle System to show rays intersection marks on pass")]
    private ParticleSystem particleSystem3;

    [SerializeField] private GameObject TxObj;       // transmitter prefab
    [SerializeField] private GameObject AntennaObj;  // receiver prefab (TV antenna)
    [SerializeField] private GameObject PhoneObj;    // receiver / transmitter prefab (phone)

    // The phone comes out of a shared FBX, so it needs the asset pack's palette material applied
    // and is small next to the antenna marker.
    [SerializeField, Tooltip("Material applied to the phone (ToonTastic ColorPalette_128_URP).")]
    private Material phoneMaterial;
    private const float PHONE_SCALE = 2f;

    [SerializeField] private float RaySpeed;
    [SerializeField] private float raySize;   // particle size (e.g. 0.08)

    [SerializeField] private ColorHelper colorHelper;
    [SerializeField, Tooltip("Opaque heatmap material, used if Resources/M_Heatmap_Transparent is missing")]
    private Material mat_heatmap;

    [SerializeField, Tooltip("How moving rays are drawn at start; toggled from the Design Menu")]
    private ParticleRenderMode particleRenderMode = ParticleRenderMode.Color;

    public Color32 viz_color = Color.red;

    // ---- Data ------------------------------------------------------------------------------------
    private DataLoader data;
    private List<RayPathSet_v2> loadedRaysPath => data.LoadedRaysPath;

    // ---- Events ----------------------------------------------------------------------------------
    // Play/Pause or Restart was pressed (buttons, or Game's T key). Raised before acting.
    public event Action TransportPressed;
    // Raised once when every ray of the current dataset has reached its receiver.
    public event Action OnAllRaysCompleted;

    // ==============================================================================================
    // Lifecycle
    // ==============================================================================================

    private void Awake()
    {
        data = GetComponent<DataLoader>();
        data.DataLoaded += OnDataLoaded;

        RxObj = AntennaObj;

        // Live intersection marks start hidden; the Design Menu turns them on.
        DisableMarksOnPass();
    }

    private void OnDestroy()
    {
        if (data != null) data.DataLoaded -= OnDataLoaded;
    }

    private void Update()
    {
        UpdateParticles();

        // The heatmap is always on (and comes back after anything clears it).
        if (!HeatmapShown) ShowHeatmap();
        UpdateHeatmapAnimation();
        UpdateGrowingRays();
    }

    // Everything that depends on the loaded paths is rebuilt; whatever static rays / heatmap were
    // up stay up, redrawn for the new data. Loading never starts playback.
    private void OnDataLoaded()
    {
        bool heatmapWasShown = heatmap_obj != null;
        bool raysWereShown = ray_objects != null;

        ClearPathLine_MultiPaths();
        highlightedRayPaths.Clear();   // indices point into the outgoing dataset's path list
        ClearDirectLine();
        ClearHeatmap();
        ClearMessageAnchors();         // endpoints belong to the outgoing dataset

        // The colour scale's floor is fixed once, from the demo's filtered set, whatever is
        // loaded first - so every dataset shares one scale.
        if (!lowestRayPowerSet)
        {
            List<RayPathSet_v2> reference = DataLoader.ReadPathFile(data.DemoCsvFile);
            if (reference.Count == 0) reference = loadedRaysPath;
            if (reference.Count > 0)
            {
                LowestPowerValRays_dBm = GetLowestPowerVal_dBm(reference);
                lowestRayPowerSet = true;
            }
        }

        MarkStartPoint_Tx();
        MarkEndPoints_Rx();

        InitializePathDistances();
        InitializeParticles();
        InitTotalNumOfIntersectionMarks();
        InitializeMarksOnPass();
        completed_particles = new bool[particles.Length];
        allRaysCompletedFired = false;

        RefreshParticleAppearance();

        if (heatmapWasShown) MakeHeatmap();
        if (raysWereShown) MarkPathLine_MultiPaths();

        isRayMovementPaused = true;
        if (particleSystem1 != null) particleSystem1.Pause();
    }

    // ==============================================================================================
    // Visualization highlights (Full / Paths / Map buttons)
    // ==============================================================================================

    public const float FULL_PATHS_FADED_ALPHA = 0.05f;
    public const float FADED_RAY_ALPHA = 0.1f;
    public const float FADED_HEATMAP_ALPHA = 0.5f;

    public enum Visualization { Full, Paths, Map }

    // The one layer drawn opaque; the other two are faded.
    public Visualization SelectedVisualization { get; private set; } = Visualization.Full;

    public bool FullOpaque => SelectedVisualization == Visualization.Full;
    public bool RaysOpaque => SelectedVisualization == Visualization.Paths;
    public bool HeatmapOpaque => SelectedVisualization == Visualization.Map;

    // Make one layer opaque and fade the others. Applies while paused or finished too.
    public void SelectVisualization(Visualization visualization)
    {
        if (visualization == SelectedVisualization) return;

        bool heatmapChanged = visualization == Visualization.Map || SelectedVisualization == Visualization.Map;
        SelectedVisualization = visualization;

        RefreshParticleAppearance();
        if (heatmapChanged)
        {
            if (HeatmapShown) RedrawHeatmap();
            else ShowHeatmap();
        }
    }

    // The menu buttons call these by name (GameUI.FindMenuButtons finds the buttons by them), so
    // they keep their old Toggle names although they now select.

    // Full button.
    public void ToggleFullHighlight() => SelectVisualization(Visualization.Full);

    // Paths button. A live temporary animation (Task2) takes the press over.
    public void ToggleRays()
    {
        if (MoveTempParticles.ToggleRaysAll()) return;
        SelectVisualization(Visualization.Paths);
    }

    // Map button.
    public void ToggleHeatmap() => SelectVisualization(Visualization.Map);

    // ==============================================================================================
    // Particles: setup and movement
    // ==============================================================================================

    private ParticleSystem.Particle[] particles;
    private float[] startTime;                          // start time of each particle's segment
    private float[] rayPathSegmentProgressTimeOnPause;  // segment progress saved on pause
    private bool[] completed_particles;
    private bool allRaysCompletedFired;
    private bool isRayMovementPaused = true;

    public bool RaysPaused => isRayMovementPaused;

    // True when something is animating right now - the temporary animations if any are alive,
    // otherwise the main one (mirrors the delegation in RayPlayPause).
    public bool IsAnyAnimationPlaying =>
        MoveTempParticles.AnyActive ? MoveTempParticles.AnyPlaying : !isRayMovementPaused;

    public bool AllRaysCompleted()
    {
        if (completed_particles == null || completed_particles.Length == 0) return false;
        foreach (bool done in completed_particles) if (!done) return false;
        return true;
    }

    private void InitializeParticles()
    {
        if (particleSystem1 == null)
        {
            Debug.LogError("ParticleSystem component is missing. Please assign a Particle System in the Inspector.");
            particles = new ParticleSystem.Particle[0];
            return;
        }

        var partSysMain = particleSystem1.main;
        partSysMain.startSize = 0;

        int numRays = loadedRaysPath.Count;

        if (numRays <= 0)
        {
            Debug.LogWarning("No rays loaded from the CSV data.");
            // Empty (not null, and not the previous dataset's) so Play/Pause, Restart and
            // UpdateParticles all see a dataset with nothing to move.
            particles = new ParticleSystem.Particle[0];
            startTime = new float[0];
            rayPathSegmentProgressTimeOnPause = new float[0];
            DestroyParticleTexts();
            particle_text_objs = new GameObject[0];
            particleSystem1.Clear();
            return;
        }

        particles = new ParticleSystem.Particle[numRays];

        partSysMain.maxParticles = numRays;
        particleSystem1.Emit(numRays);
        particleSystem1.GetParticles(particles);

        startTime = new float[numRays];
        rayPathSegmentProgressTimeOnPause = new float[numRays];

        particleSystem1.Clear();

        // Paused so no internal emission simulation moves the particles on its own.
        particleSystem1.Pause();

        InitializeParticlePositions();
    }

    // Every particle back at its transmitter, with its starting appearance and a hidden label.
    private void InitializeParticlePositions()
    {
        DestroyParticleTexts();
        particle_text_objs = new GameObject[particles.Length];

        for (int i = 0; i < particles.Length; i++)
        {
            ParticleSystem.Particle particle = particles[i];
            List<Vector3> pathPositions = loadedRaysPath[i].PathPositions;

            if (pathPositions.Count > 0)
            {
                particle.position = pathPositions[0];
                ApplyPowerAppearance(ref particle, i, 0f);
                particle.startSize = raySize;
                particle.remainingLifetime = float.MaxValue;
                startTime[i] = Time.time;
            }
            else
            {
                Debug.LogWarning($"No path positions available for particle {i}.");
            }

            particles[i] = particle;
            particle_text_objs[i] = MakeMessageParticleText(particle, i);
        }

        particleSystem1.SetParticles(particles, particles.Length);
    }

    // Play/Pause button. Temporary animations take the transport controls over while any are alive.
    public void RayPlayPause()
    {
        TransportPressed?.Invoke();

        if (MoveTempParticles.TogglePlayPauseAll()) return;

        if (particles == null)
        {
            Debug.LogWarning("RayPlayPause: no dataset loaded.");
            return;
        }

        isRayMovementPaused = !isRayMovementPaused;

        if (isRayMovementPaused)
        {
            particleSystem1.Pause();

            if (rayPathSegmentProgressTimeOnPause == null || rayPathSegmentProgressTimeOnPause.Length != particles.Length)
                rayPathSegmentProgressTimeOnPause = new float[particles.Length];

            // Save how far each particle is into its current segment.
            float currentTime = Time.time;
            for (int i = 0; i < particles.Length; i++)
                rayPathSegmentProgressTimeOnPause[i] = currentTime - startTime[i];

            Debug.Log("Ray movement PAUSED");
        }
        else
        {
            bool allRaysAtStart = true;
            foreach (RayPathSet_v2 rayPath in loadedRaysPath)
            {
                if (rayPath.PathPositionsIdx > 0) { allRaysAtStart = false; break; }
            }

            float currentTime = Time.time;
            for (int i = 0; i < startTime.Length; i++)
            {
                // After a restart start fresh; otherwise resume where each particle paused.
                bool haveProgress = !allRaysAtStart && i < rayPathSegmentProgressTimeOnPause.Length;
                startTime[i] = haveProgress ? currentTime - rayPathSegmentProgressTimeOnPause[i] : currentTime;
                if (allRaysAtStart && i < rayPathSegmentProgressTimeOnPause.Length)
                    rayPathSegmentProgressTimeOnPause[i] = 0f;
            }

            Debug.Log("Ray movement PLAYING");
        }
    }

    // Restart button: every ray back at its transmitter, keeping play/pause as it was.
    public void Restart()
    {
        TransportPressed?.Invoke();

        ResetHeatmapAnimation();

        if (MoveTempParticles.RestartAll()) return;
        if (particles == null) return;

        clearMessageVisuals();

        foreach (RayPathSet_v2 rayPath in loadedRaysPath) rayPath.PathPositionsIdx = 0;
        allRaysCompletedFired = false;

        if (pathDistanceTraveled != null)
            for (int i = 0; i < pathDistanceTraveled.Length; i++) pathDistanceTraveled[i] = 0f;

        InitializeParticlePositions();

        for (int i = 0; i < startTime.Length; i++) startTime[i] = Time.time;

        particleSystem1.Clear();
        Debug.Log("Rays reset to initial positions");
    }

    // Moves every particle along its path at RaySpeed, updating its appearance, its label, the
    // live marks, and delivering its message when it arrives.
    private void UpdateParticles()
    {
        if (isRayMovementPaused || particles == null) return;

        for (int i = 0; i < particles.Length; i++)
        {
            ParticleSystem.Particle particle = particles[i];
            RayPathSet_v2 rayPath = loadedRaysPath[i];
            List<Vector3> pathPositions = rayPath.PathPositions;

            bool particleReachedEnd = false;

            if (pathPositions != null && pathPositions.Count > 1 && rayPath.PathPositionsIdx < pathPositions.Count - 1)
            {
                Vector3 segmentStart = pathPositions[rayPath.PathPositionsIdx];
                Vector3 segmentEnd = pathPositions[rayPath.PathPositionsIdx + 1];

                float timeSinceSegmentStart = Time.time - startTime[i];
                float segmentDistance = Vector3.Distance(segmentStart, segmentEnd);
                // Zero-length segments (or no speed) are crossed instantly.
                float segmentDuration = (RaySpeed <= 0 || segmentDistance < Mathf.Epsilon) ? 0f : segmentDistance / RaySpeed;
                float segment_t = segmentDuration > 0 ? Mathf.Clamp01(timeSinceSegmentStart / segmentDuration) : 1f;

                particle.position = Vector3.Lerp(segmentStart, segmentEnd, segment_t);
                UpdateParticleText(i, particle.position, pathPositions, particle.startColor);

                pathDistanceTraveled[i] = pathPointDistances[i][rayPath.PathPositionsIdx] + segmentDistance * segment_t;
                ApplyPowerAppearance(ref particle, i, pathDistanceTraveled[i]);

                if (segment_t >= 1.0f)
                {
                    // Snap to the segment end so segment boundaries are exact.
                    particle.position = segmentEnd;
                    UpdateParticleText(i, particle.position, pathPositions, particle.startColor);

                    // Live mark at every interaction point (not the start or the end).
                    if (isShowIntersectionMarksOnPass && rayPath.PathPositionsIdx < pathPositions.Count - 2)
                        AddIntersectionMarkOnPass(segmentEnd);

                    rayPath.PathPositionsIdx++;

                    if (rayPath.PathPositionsIdx < pathPositions.Count - 1)
                        startTime[i] = Time.time;   // the next segment starts timing from now
                    else
                        particleReachedEnd = true;
                }
            }
            else if (pathPositions != null && pathPositions.Count > 0)
            {
                particle.position = pathPositions[pathPositions.Count - 1];
                particleReachedEnd = true;
            }

            if (!particleReachedEnd)
            {
                UpdateParticleText(i, particle.position, pathPositions, particle.startColor);
            }
            else
            {
                particle.startSize = 0f;
                particle.remainingLifetime = 0f;

                // Deliver the message once.
                if (!completed_particles[i] && pathPositions != null && pathPositions.Count > 0 && CarriesMessage(i))
                {
                    AddMessageToEndpoint(
                        MessageFor(i),
                        pathPositions[pathPositions.Count - 1],
                        i < pathTotalLengths.Length ? pathTotalLengths[i] : 0f);
                }
                completed_particles[i] = true;

                if (i < particle_text_objs.Length && particle_text_objs[i] != null)
                {
                    Destroy(particle_text_objs[i]);
                    particle_text_objs[i] = null;
                }
            }

            particles[i] = particle;
        }

        if (particles.Length > 0)
        {
            particleSystem1.SetParticles(particles, particles.Length);

            if (isShowIntersectionMarksOnPass)
                particleSystem3.SetParticles(intersectionMarksParticlesOnPass, currentMarkIdxOnPass + 1);
        }

        if (!allRaysCompletedFired && AllRaysCompleted())
        {
            allRaysCompletedFired = true;
            OnAllRaysCompleted?.Invoke();
        }
    }

    // ---- Moving rays visibility (Task2 hides the main animation behind its own) ------------------

    public void ShowAllMovingRays() => SetRendererVisible(particleSystem1, true);
    public void HideAllMovingRays() => SetRendererVisible(particleSystem1, false);

    private static void SetRendererVisible(ParticleSystem partSys, bool visible)
    {
        if (partSys == null) return;
        Renderer renderer = partSys.GetComponent<Renderer>();
        if (renderer != null) renderer.enabled = visible;
        else Debug.LogWarning($"Could not find Renderer component on ParticleSystem {partSys.name}");
    }

    // ---- Temporary animations ----------------------------------------------------------------------

    // A temporary animation over the given paths, reusing this particle system's settings, ray
    // speed and size. While any are alive they take over Play/Pause, Restart and Paths.
    public MoveTempParticles SpawnTempParticles(List<RayPathSet_v2> paths, Color32 color) =>
        MoveTempParticles.Create(paths, particleSystem1, color, RaySpeed, raySize);

    // ==============================================================================================
    // Power, colour and opacity
    // ==============================================================================================

    // How the moving rays show power:
    //   Opacity: viz_color; opacity steps down with power.
    //   Color:   fully opaque; colour steps through the palette, red = strong -> blue = weak.
    public enum ParticleRenderMode { Opacity, Color }
    public ParticleRenderMode CurrentParticleRenderMode => particleRenderMode;

    public void ToggleParticleRenderMode() =>
        SetParticleRenderMode(particleRenderMode == ParticleRenderMode.Opacity
            ? ParticleRenderMode.Color
            : ParticleRenderMode.Opacity);

    public void SetParticleRenderMode(ParticleRenderMode mode)
    {
        particleRenderMode = mode;
        RefreshParticleAppearance();
    }

    // Constants for the colour palette: index COLOR_IDX_MAX (red) = strongest.
    private const int COLOR_IDX_MAX = 220;
    private const int COLOR_IDX_MIN = 0;

    // Old CSV layout only (no per-point powers): power falls linearly from POWER_MAX_dBm to the
    // path's PowerNum, on a scale down to the lowest PowerNum of the first dataset loaded.
    private const float POWER_MAX_dBm = 20.0f;
    private float LowestPowerValRays_dBm;
    private bool lowestRayPowerSet;

    // Receiver powers (heatmap, delivered text): Rx_POWER_MAX_dBm (red) to Rx_POWER_MIN_dBm (blue).
    private const float Rx_POWER_MAX_dBm = -40.0f;
    private const float Rx_POWER_MIN_dBm = -100f;

    // Free-space loss between interaction points, in dB per world unit of travel.
    private const float FSPL_RATE_dB_PER_UNIT = 2f;

    private float[] pathTotalLengths;      // total length of each path
    private float[] pathDistanceTraveled;  // distance each particle has travelled
    // pathPointDistances[i][k]: distance along path i to its point k.
    private float[][] pathPointDistances;

    // Power scale of the loaded dataset (new CSV layout): highest starting power -> 1, lowest
    // received power -> 0. Old-layout datasets have no scale.
    private float powerScaleMax_dBm;
    private float powerScaleMin_dBm;
    private bool hasPowerScale;

    private void InitializePathDistances()
    {
        int count = loadedRaysPath.Count;
        pathTotalLengths = new float[count];
        pathDistanceTraveled = new float[count];
        pathPointDistances = new float[count][];

        for (int i = 0; i < count; i++)
        {
            List<Vector3> positions = loadedRaysPath[i].PathPositions;
            pathPointDistances[i] = new float[positions.Count];

            float totalLength = 0f;
            for (int j = 0; j < positions.Count - 1; j++)
            {
                totalLength += Vector3.Distance(positions[j], positions[j + 1]);
                pathPointDistances[i][j + 1] = totalLength;
            }
            pathTotalLengths[i] = totalLength;
        }

        hasPowerScale = false;
        powerScaleMax_dBm = float.MinValue;
        powerScaleMin_dBm = float.MaxValue;

        foreach (RayPathSet_v2 rayPath in loadedRaysPath)
        {
            List<float> powers = rayPath.PathPowers_dBm;
            if (powers == null || powers.Count == 0) continue;
            powerScaleMax_dBm = Mathf.Max(powerScaleMax_dBm, powers[0]);
            powerScaleMin_dBm = Mathf.Min(powerScaleMin_dBm, powers[powers.Count - 1]);
            hasPowerScale = true;
        }
    }

    // Position of ray i on the power scale (1 = strongest start, 0 = weakest received) after it
    // has travelled distanceTraveled, or -1 when the ray has no per-point powers. On the segment
    // from point k to k+1 the ray leaves at power k and loses FSPL_RATE per unit, stepping to
    // power k+1 on arrival (the rest is the interaction loss). If that rate would end below
    // power k+1, the segment instead ramps linearly from power k to power k+1.
    private float GetPowerFraction(int i, float distanceTraveled)
    {
        if (!hasPowerScale || pathPointDistances == null || i >= pathPointDistances.Length) return -1f;

        List<float> powers = loadedRaysPath[i].PathPowers_dBm;
        float[] pointDistances = pathPointDistances[i];
        if (powers == null || powers.Count == 0 || pointDistances.Length != powers.Count) return -1f;

        int k = 0;
        while (k + 1 < pointDistances.Length && distanceTraveled >= pointDistances[k + 1]) k++;

        float power = powers[k];
        if (k + 1 < powers.Count)
        {
            float startPower = powers[k];
            float endPower = powers[k + 1];
            float segmentLength = pointDistances[k + 1] - pointDistances[k];
            float traveled = Mathf.Max(0f, distanceTraveled - pointDistances[k]);

            if (startPower - FSPL_RATE_dB_PER_UNIT * segmentLength < endPower)
                power = segmentLength > 1e-4f
                    ? Mathf.Lerp(startPower, endPower, Mathf.Clamp01(traveled / segmentLength))
                    : endPower;
            else
                power = startPower - FSPL_RATE_dB_PER_UNIT * traveled;
        }

        float range = powerScaleMax_dBm - powerScaleMin_dBm;
        if (range <= Mathf.Epsilon) return 1f;
        return Mathf.Clamp01((power - powerScaleMin_dBm) / range);
    }

    // Re-applies colour/opacity to every particle where it stands, e.g. after a toggle while the
    // animation is paused or finished.
    public void RefreshParticleAppearance()
    {
        if (particleSystem1 == null || particles == null || particles.Length == 0) return;

        for (int i = 0; i < particles.Length; i++)
        {
            float distance = (pathDistanceTraveled != null && i < pathDistanceTraveled.Length) ? pathDistanceTraveled[i] : 0f;
            ApplyPowerAppearance(ref particles[i], i, distance);
        }
        particleSystem1.SetParticles(particles, particles.Length);
    }

    // Colour (mode) and opacity (path set and highlight buttons) of particle i at distanceTraveled.
    private void ApplyPowerAppearance(ref ParticleSystem.Particle particle, int i, float distanceTraveled)
    {
        Color color =
            particleRenderMode == ParticleRenderMode.Color && colorHelper != null
                ? colorHelper.GetPaletteColor(GetRayColorIndex(i, distanceTraveled))
                : (Color)viz_color;

        RayPathSet_v2 path = i < loadedRaysPath.Count ? loadedRaysPath[i] : null;
        color.a = Mathf.Clamp01(ParticleAlpha(path, GetPowerFraction(i, distanceTraveled)));

        particle.startColor = color;
    }

    // Full paths: up to 1 (Full on) or FULL_PATHS_FADED_ALPHA. Filtered paths: 1 with Paths on,
    // otherwise at most FADED_RAY_ALPHA. In Opacity mode the alpha also scales with power.
    private float ParticleAlpha(RayPathSet_v2 path, float powerFraction)
    {
        bool full = data.IsFullPath(path);
        float maxOpacity = full ? (FullOpaque ? 1f : FULL_PATHS_FADED_ALPHA) : 1f;

        float alpha = particleRenderMode == ParticleRenderMode.Color || powerFraction < 0f
            ? maxOpacity
            : maxOpacity * powerFraction;

        if (full) return alpha;
        return RaysOpaque ? 1f : Mathf.Min(alpha, FADED_RAY_ALPHA);
    }

    // Palette index for ray i (Color mode), from the power scale; old-layout datasets fall back to
    // a continuous fade along the path.
    private int GetRayColorIndex(int i, float distanceTraveled)
    {
        float fraction = GetPowerFraction(i, distanceTraveled);
        if (fraction >= 0f)
            return Mathf.Clamp(Mathf.RoundToInt(fraction * (COLOR_IDX_MAX - COLOR_IDX_MIN) + COLOR_IDX_MIN),
                               COLOR_IDX_MIN, COLOR_IDX_MAX);

        if (pathTotalLengths == null || i >= pathTotalLengths.Length || i >= loadedRaysPath.Count)
            return COLOR_IDX_MAX;

        return GetColorIndexFromPower_dBm(GetPowerValOfRay_dBm(i, distanceTraveled));
    }

    // Old layout: power falls linearly from POWER_MAX_dBm at the start to PowerNum at the end.
    private float GetPowerValOfRay_dBm(int rayIndex, float distanceTraveled)
    {
        float totalDistance = pathTotalLengths[rayIndex];
        if (totalDistance <= 0) return POWER_MAX_dBm;

        float minPowerVal = loadedRaysPath[rayIndex].PowerNum;
        return POWER_MAX_dBm - (distanceTraveled / totalDistance) * (POWER_MAX_dBm - minPowerVal);
    }

    private static float GetLowestPowerVal_dBm(List<RayPathSet_v2> paths)
    {
        float lowest = paths[0].PowerNum;
        foreach (RayPathSet_v2 rayPath in paths)
            if (rayPath.PowerNum < lowest) lowest = rayPath.PowerNum;
        return lowest;
    }

    private int GetColorIndexFromPower_dBm(float powerVal_dBm)
    {
        float normalized = (powerVal_dBm - LowestPowerValRays_dBm) / (POWER_MAX_dBm - LowestPowerValRays_dBm);
        return Mathf.Clamp(Mathf.RoundToInt(normalized * (COLOR_IDX_MAX - COLOR_IDX_MIN) + COLOR_IDX_MIN),
                           COLOR_IDX_MIN, COLOR_IDX_MAX);
    }

    private int GetColorIndexFromRx_dBm(float powerVal_dBm)
    {
        float normalized = (powerVal_dBm - Rx_POWER_MIN_dBm) / (Rx_POWER_MAX_dBm - Rx_POWER_MIN_dBm);
        return Mathf.Clamp(Mathf.RoundToInt(normalized * (COLOR_IDX_MAX - COLOR_IDX_MIN) + COLOR_IDX_MIN),
                           COLOR_IDX_MIN, COLOR_IDX_MAX);
    }

    // ==============================================================================================
    // Message text (riding the particles, and building up above the receiver)
    // ==============================================================================================

    private string message;
    private float message_fontsize;
    private float changeAlpha;
    private float changeSize;
    private GameObject[] particle_text_objs = new GameObject[0];
    private readonly Vector3 particle_text_translation = new Vector3(0f, 0.1f, 0f);
    private readonly Vector3 endpoint_text_translation = new Vector3(0f, 0.5f, 0f);

    // Reference distance for the arrival weighting in AddMessageToEndpoint.
    private const float MESSAGE_DISTANCE_REF = 15f;

    // Only filtered paths carry and deliver the message; full paths get no label.
    public bool MessageOnFilteredPathsOnly { get; set; }

    // Two transmitters' messages at one receiver: stacked (true) or overlapping (false).
    public bool StackEndpointMessages { get; set; } = true;
    private const float MESSAGE_STACK_SPACING = 0.35f;

    // Design Menu "Animate text color": message text riding a particle takes the particle's colour.
    public bool AnimateTextColor { get; private set; }
    public void ToggleAnimateTextColor()
    {
        AnimateTextColor = !AnimateTextColor;
        if (!AnimateTextColor) ResetMessageTextColors();
    }

    public void SetMessage(string message, float message_fontsize = 1f, float changeAlpha = 0.05f, float changeSize = 0.05f)
    {
        this.message = message;
        this.message_fontsize = message_fontsize;
        this.changeAlpha = changeAlpha;
        this.changeSize = changeSize;

        // Label the particles straight away, so a state that waits for Play is still captioned.
        RebuildParticleTexts();
    }

    // The message path i carries: its transmitter's own (multi-transmitter sources), else SetMessage's.
    private string MessageFor(int i)
    {
        if (data.HasSourceMessages && i < loadedRaysPath.Count)
        {
            string own = data.SourceMessage(loadedRaysPath[i]);
            if (own != null) return own;
        }
        return message;
    }

    private bool AnyMessage => !string.IsNullOrEmpty(message) || data.HasSourceMessages;

    private bool CarriesMessage(int i) =>
        !string.IsNullOrEmpty(MessageFor(i)) &&
        (!MessageOnFilteredPathsOnly || (i < loadedRaysPath.Count && !data.IsFullPath(loadedRaysPath[i])));

    private void DestroyParticleTexts()
    {
        foreach (GameObject obj in particle_text_objs)
            if (obj != null) Destroy(obj);
    }

    // (Re)create the label on each particle not yet arrived. Hidden until its particle leaves the
    // transmitter, so labels never stack up on the emitter before playback.
    private void RebuildParticleTexts()
    {
        if (particles == null) return;

        DestroyParticleTexts();
        particle_text_objs = new GameObject[particles.Length];

        if (!AnyMessage) return;

        for (int i = 0; i < particles.Length; i++)
        {
            if (completed_particles != null && i < completed_particles.Length && completed_particles[i]) continue;
            particle_text_objs[i] = MakeMessageParticleText(particles[i], i);
        }
    }

    private GameObject MakeMessageParticleText(ParticleSystem.Particle particle, int idx)
    {
        if (!CarriesMessage(idx)) return null;

        GameObject textObject = new GameObject($"ParticleMessage_{idx}");
        textObject.AddComponent<FaceCamera>();
        textObject.transform.position = particle.position;

        TextMeshPro text = textObject.AddComponent<TextMeshPro>();
        text.text = MessageFor(idx);
        text.fontSize = message_fontsize;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.white;

        textObject.SetActive(false);
        return textObject;
    }

    // Keep a particle's label with it, revealing it once the particle has left its start point.
    private void UpdateParticleText(int i, Vector3 particlePos, List<Vector3> pathPositions, Color particleColor)
    {
        if (i >= particle_text_objs.Length) return;

        GameObject textObj = particle_text_objs[i];
        if (textObj == null) return;

        textObj.transform.position = particlePos + particle_text_translation;

        if (AnimateTextColor) SetRgb(textObj.GetComponent<TextMeshPro>(), particleColor);

        if (!textObj.activeSelf && pathPositions != null && pathPositions.Count > 0 &&
            (particlePos - pathPositions[0]).sqrMagnitude > 0.0001f)
            textObj.SetActive(true);
    }

    // Recolour text, keeping its own alpha (that encodes how much of the message has arrived).
    private static void SetRgb(TextMeshPro text, Color rgb)
    {
        if (text == null) return;
        text.color = new Color(rgb.r, rgb.g, rgb.b, text.color.a);
    }

    private void ResetMessageTextColors()
    {
        foreach (GameObject obj in particle_text_objs)
            if (obj != null) SetRgb(obj.GetComponent<TextMeshPro>(), Color.white);

        foreach (GameObject anchor in messageAnchors.Values)
            if (anchor != null) SetRgb(anchor.GetComponentInChildren<TextMeshPro>(), Color.white);
    }

    // Restart: no particle has arrived, nothing delivered, no labels in mid-air.
    private void clearMessageVisuals()
    {
        completed_particles = new bool[particles.Length];
        ClearMessageAnchors();
        DestroyParticleTexts();
        particle_text_objs = new GameObject[particles.Length];
    }

    // Delivered text, keyed by endpoint and message (two transmitters each get their own text).
    private readonly Dictionary<(Vector3, string), GameObject> messageAnchors = new Dictionary<(Vector3, string), GameObject>();
    private readonly Dictionary<Vector3, int> messagesAtEndpoint = new Dictionary<Vector3, int>();
    private GameObject messageAnchorGrp;

    // Build the message up at a path's endpoint: it starts transparent, and each arrival adds
    // opacity and size by its weight, max(MESSAGE_DISTANCE_REF - pathDistance, 1), so shorter
    // paths make it readable faster. Anchored in world space, not under the Rx prefab (whose
    // hierarchy scale would squash and mirror it).
    private void AddMessageToEndpoint(string message, Vector3 endpoint, float pathDistance)
    {
        if (string.IsNullOrEmpty(message)) return;

        float weight = Mathf.Max(MESSAGE_DISTANCE_REF - pathDistance, 1f);

        if (messageAnchorGrp == null) messageAnchorGrp = new GameObject("Message_Anchors_Group");

        if (!messageAnchors.TryGetValue((endpoint, message), out GameObject anchor) || anchor == null)
        {
            messagesAtEndpoint.TryGetValue(endpoint, out int stackIdx);
            messagesAtEndpoint[endpoint] = stackIdx + 1;

            anchor = new GameObject("MessageAnchor");
            anchor.transform.SetParent(messageAnchorGrp.transform, false);
            float stackOffset = StackEndpointMessages ? MESSAGE_STACK_SPACING * stackIdx : 0f;
            anchor.transform.position = endpoint + endpoint_text_translation + Vector3.up * stackOffset;
            messageAnchors[(endpoint, message)] = anchor;
        }

        TextMeshPro existing = anchor.GetComponentInChildren<TextMeshPro>();

        if (existing == null || existing.text != message)
        {
            GameObject textObject = new GameObject("MessageText");
            textObject.transform.SetParent(anchor.transform, false);
            textObject.AddComponent<FaceCamera>();

            existing = textObject.AddComponent<TextMeshPro>();
            existing.text = message;
            existing.fontSize = message_fontsize;
            existing.alignment = TextAlignmentOptions.Center;
            existing.color = new Color(1f, 1f, 1f, 0f);
        }

        Color color = existing.color;
        color.a = Mathf.Clamp01(color.a + weight * changeAlpha);
        existing.color = color;

        // A non-positive font size stops TextMeshPro rendering entirely.
        existing.fontSize = Mathf.Max(existing.fontSize + weight * changeSize, 0.01f);
    }

    // Destroy every message on screen - on particles and delivered, here and in any temporary
    // animation - before a state changes, so an interrupted run leaves nothing in mid-air. Labels
    // are rebuilt hidden on the current particles; arrived particles do not deliver again.
    public void ClearAllMessageText()
    {
        RebuildParticleTexts();
        ClearMessageAnchors();
        MoveTempParticles.ClearAllMessageText();
    }

    private void ClearMessageAnchors()
    {
        foreach (GameObject anchor in messageAnchors.Values)
            if (anchor != null) Destroy(anchor);

        messageAnchors.Clear();
        messagesAtEndpoint.Clear();
    }

    // ==============================================================================================
    // Tx / Rx markers
    // ==============================================================================================

    public enum ReceiverModel { Antenna, Phone }
    public enum TransmitterModel { Default, Phone }

    private GameObject RxObj;   // receiver prefab, from SetReceiverModel
    private ReceiverModel currentReceiverModel = ReceiverModel.Antenna;
    private TransmitterModel currentTransmitterModel = TransmitterModel.Default;

    private GameObject TxObjGrp, RxObjGrp;
    private GameObject tx_obj;   // first transmitter marker, for highlighting
    private GameObject rx_obj;   // last receiver marker created, for highlighting
    // Rx_Number -> its marker, to address one receiver of a multi-receiver dataset.
    private readonly Dictionary<int, GameObject> rxMarkersByNum = new Dictionary<int, GameObject>();

    // World position of particle `index`, an index into the loaded paths. With
    // DataLoader.SetDemoPaths(full: true, ...) the demo's full paths come first, so index n is the
    // particle of demo_full's path n. False if there is no such particle.
    public bool TryGetParticlePosition(int index, out Vector3 position)
    {
        position = default;
        if (particles == null || particleSystem1 == null || index < 0 || index >= particles.Length) return false;

        Vector3 p = particles[index].position;
        position = particleSystem1.main.simulationSpace == ParticleSystemSimulationSpace.World
            ? p
            : particleSystem1.transform.TransformPoint(p);
        return true;
    }

    public GameObject TxMarker => tx_obj;
    public GameObject RxMarker => rx_obj;
    public GameObject RxMarkerFor(int rxNum) => rxMarkersByNum.TryGetValue(rxNum, out GameObject go) ? go : null;

    // Set these BEFORE loading: the markers are built during the load.
    public void SetReceiverModel(ReceiverModel model)
    {
        GameObject prefab = model == ReceiverModel.Phone ? PhoneObj : AntennaObj;
        if (prefab == null)
        {
            Debug.LogError($"Main: {model} receiver prefab is not assigned in the Inspector.");
            return;
        }
        RxObj = prefab;
        currentReceiverModel = model;
    }

    public void SetTransmitterModel(TransmitterModel model) => currentTransmitterModel = model;

    private static GameObject ResetGroup(GameObject group, string name)
    {
        if (group == null) return new GameObject(name);
        foreach (Transform child in group.transform) Destroy(child.gameObject);
        return group;
    }

    // One marker per distinct transmitter position (one per node with multi-transmitter sources).
    private void MarkStartPoint_Tx()
    {
        if (TxObj == null)
        {
            Debug.LogError("TxObj is not assigned in the Inspector! Cannot mark start point.");
            return;
        }

        List<RayPathSet_v2> markerPaths = data.MarkerPaths;
        if (markerPaths.Count == 0 || markerPaths[0].PathPositions.Count == 0) return;

        TxObjGrp = ResetGroup(TxObjGrp, "Tx_Objects_Group");
        tx_obj = null;

        HashSet<Vector3> placed = new HashSet<Vector3>();
        foreach (RayPathSet_v2 path in markerPaths)
        {
            if (path.PathPositions.Count == 0) continue;
            Vector3 startPosition = path.PathPositions[0];
            if (!placed.Add(startPosition)) continue;

            bool phone = currentTransmitterModel == TransmitterModel.Phone && PhoneObj != null;
            GameObject startMark = Instantiate(phone ? PhoneObj : TxObj, startPosition, Quaternion.identity, TxObjGrp.transform);
            startMark.name = placed.Count == 1 ? "Tx_Obj" : $"Tx_Obj_{placed.Count}";

            if (phone) StylePhoneMarker(startMark);
            else if (startMark.GetComponent<Renderer>() != null)
                startMark.GetComponent<Renderer>().material.SetFloat("_Surface", 0);   // keep it opaque

            if (tx_obj == null) tx_obj = startMark;
        }
    }

    // One receiver marker per distinct path end.
    private void MarkEndPoints_Rx()
    {
        if (RxObj == null)
        {
            Debug.LogError("RxObj is not assigned in the Inspector! Cannot mark end points.");
            return;
        }

        List<RayPathSet_v2> rxPaths = data.MarkerPaths;
        if (rxPaths.Count == 0)
        {
            Debug.LogWarning("No ray paths available to mark end points.");
            return;
        }

        RxObjGrp = ResetGroup(RxObjGrp, "Rx_Objects_Group");
        rxMarkersByNum.Clear();

        if (data.SkipRxMarkers)
        {
            rx_obj = null;
            Debug.Log($"Skipping Rx markers for dataset '{data.CurrentDataSetName}'.");
            return;
        }

        Dictionary<Vector3, GameObject> markedPositions = new Dictionary<Vector3, GameObject>();

        foreach (RayPathSet_v2 rayPath in rxPaths)
        {
            if (rayPath.PathPositions.Count == 0) continue;
            Vector3 endPosition = rayPath.PathPositions[rayPath.PathPositions.Count - 1];

            if (markedPositions.TryGetValue(endPosition, out GameObject existing))
            {
                rxMarkersByNum[rayPath.RxNum] = existing;
                continue;
            }

            GameObject endMarker = Instantiate(RxObj, endPosition, Quaternion.identity, RxObjGrp.transform);
            endMarker.name = $"Rx_Obj_{rayPath.RxNum}";
            if (currentReceiverModel == ReceiverModel.Phone) StylePhoneMarker(endMarker);

            rx_obj = endMarker;
            rxMarkersByNum[rayPath.RxNum] = endMarker;
            markedPositions[endPosition] = endMarker;
        }
    }

    // Scale and material for a spawned phone, used as a receiver or as a transmitter.
    private void StylePhoneMarker(GameObject marker)
    {
        marker.transform.localScale *= PHONE_SCALE;

        if (phoneMaterial == null)
        {
            Debug.LogWarning("Main: phoneMaterial is not assigned; the phone will render with whatever material the FBX imported.");
            return;
        }

        // The model is one object out of a multi-mesh FBX, so the renderers may sit on children.
        foreach (Renderer renderer in marker.GetComponentsInChildren<Renderer>(true))
        {
            // Never shrink the array to zero - a renderer with no materials draws nothing.
            Material[] mats = new Material[Mathf.Max(renderer.sharedMaterials.Length, 1)];
            for (int i = 0; i < mats.Length; i++) mats[i] = phoneMaterial;
            renderer.sharedMaterials = mats;
        }
    }

    // ==============================================================================================
    // Heatmap
    // ==============================================================================================
    // A slab under the receivers. Each heatmap path carries RSS_dBm_path_arrival: its receiver's
    // RSS once that path (and the ones listed before it) has arrived. While the rays play, every
    // path arrives at length / RaySpeed and its cell takes that power - so the heatmap and the rays
    // share one clock. Cells start transparent (NaN), Restart clears them, a load starts over.
    // With several transmitters (DataLoader.CombineHeatmapByMax) a cell keeps the max of its
    // current power and each arrival, and each transmitter's paths keep their own listed order.

    private const string HEATMAP_MATERIAL = "M_Heatmap_Transparent";   // in Assets/Resources

    private GameObject heatmap_obj;
    private Material transparentHeatmapMaterial;

    public bool HeatmapShown => heatmap_obj != null;

    private struct Arrival
    {
        public float time;      // seconds of animation after Play
        public Vector3 rx;      // the heatmap cell
        public float power;     // RSS_dBm_path_arrival
        public int order;       // position in the CSV, to keep equal times in listed order
    }

    private List<Arrival> arrivals;                 // all heatmap paths, by arrival time
    private Dictionary<Vector3, float> heatmapPowers;
    private int nextArrival;
    private float heatmapElapsed;
    private bool heatmapStarted;                    // Play pressed since the last reset
    private bool heatmapDirty;
    private bool combineHeatmapByMax;
    private int heatmapBuiltForVersion = -1;

    public void ShowHeatmap()
    {
        if (heatmap_obj == null) MakeHeatmap();
    }

    public void ClearHeatmap()
    {
        if (heatmap_obj == null) return;
        Destroy(heatmap_obj);
        heatmap_obj = null;
    }

    // Rebuilds a visible heatmap from scratch (material, powers and alpha asked again).
    public void RedrawHeatmap()
    {
        if (heatmap_obj == null) return;
        ClearHeatmap();
        MakeHeatmap();
    }

    private void MakeHeatmap()
    {
        Dictionary<Vector3, float> powers = AnimatedHeatmapPowers() ?? GetStaticHeatmapPowers();
        if (powers.Count == 0) return;

        float y = 0f;
        foreach (Vector3 pos in powers.Keys) { y = pos.y; break; }   // all cells share one height

        float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
        const float padding = 0.1f;
        const float thickness = 0.1f;

        Dictionary<Vector3, Color> colors = new Dictionary<Vector3, Color>();
        foreach (KeyValuePair<Vector3, float> kvp in powers)
        {
            Vector3 pos = kvp.Key;
            minX = Mathf.Min(minX, pos.x);
            maxX = Mathf.Max(maxX, pos.x);
            minZ = Mathf.Min(minZ, pos.z);
            maxZ = Mathf.Max(maxZ, pos.z);
            colors[pos] = HeatmapColor(kvp.Value);
        }

        heatmap_obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        heatmap_obj.name = "Heatmap";
        heatmap_obj.GetComponent<Collider>().enabled = false;
        heatmap_obj.transform.position = new Vector3((minX + maxX) * 0.5f, y, (minZ + maxZ) * 0.5f);
        heatmap_obj.transform.localScale = new Vector3(maxX - minX + 2 * padding, thickness, maxZ - minZ + 2 * padding);

        Material material = HeatmapMaterial();
        heatmap_obj.GetComponent<MeshRenderer>().material = material;

        HeatmapUpdater updater = heatmap_obj.AddComponent<HeatmapUpdater>();
        updater.material = material;
        updater.points = colors;
        updater.Upload();
    }

    private Material HeatmapMaterial()
    {
        if (transparentHeatmapMaterial == null)
        {
            transparentHeatmapMaterial = Resources.Load<Material>(HEATMAP_MATERIAL);
            if (transparentHeatmapMaterial == null)
                Debug.LogWarning($"Main: Resources/{HEATMAP_MATERIAL} not found, using mat_heatmap.");
        }
        return transparentHeatmapMaterial != null ? transparentHeatmapMaterial : mat_heatmap;
    }

    // Each cell's final RSS_dBm (the max over transmitters when there are several). Used only when
    // the heatmap paths give nothing to animate.
    private Dictionary<Vector3, float> GetStaticHeatmapPowers()
    {
        Dictionary<Vector3, float> powers = new Dictionary<Vector3, float>();
        foreach (RayPathSet_v2 rayPath in data.LoadedHeatmapPath)
        {
            if (rayPath.PathPositions.Count == 0) continue;
            Vector3 end = rayPath.PathPositions[rayPath.PathPositions.Count - 1];
            if (!powers.TryGetValue(end, out float current)) powers[end] = rayPath.TotalPowerNum;
            else if (data.CombineHeatmapByMax) powers[end] = Mathf.Max(current, rayPath.TotalPowerNum);
        }
        return powers;
    }

    // Colour for a cell's power on the receiver scale, with the Map button's alpha. NaN (no path
    // arrived yet) is fully transparent.
    private Color HeatmapColor(float power_dBm)
    {
        if (float.IsNaN(power_dBm)) return Color.clear;

        Color color = colorHelper.GetPaletteColor(GetColorIndexFromRx_dBm(power_dBm));
        color.a = HeatmapOpaque ? 1f : FADED_HEATMAP_ALPHA;
        return color;
    }

    // Recolours the visible heatmap in place (same cells, new powers).
    private void UploadHeatmapPowers(Dictionary<Vector3, float> powers)
    {
        if (heatmap_obj == null || powers == null) return;
        HeatmapUpdater updater = heatmap_obj.GetComponent<HeatmapUpdater>();
        if (updater == null) return;

        Dictionary<Vector3, Color> colors = new Dictionary<Vector3, Color>(powers.Count);
        foreach (KeyValuePair<Vector3, float> kvp in powers) colors[kvp.Key] = HeatmapColor(kvp.Value);
        updater.points = colors;
        updater.Upload();
    }

    // The current animated cell powers, or null when there is nothing to animate.
    private Dictionary<Vector3, float> AnimatedHeatmapPowers()
    {
        EnsureHeatmapAnimationBuilt();
        if (heatmapPowers == null) return null;
        heatmapDirty = false;
        return new Dictionary<Vector3, float>(heatmapPowers);
    }

    private void UpdateHeatmapAnimation()
    {
        EnsureHeatmapAnimationBuilt();
        if (arrivals == null) return;

        // The clock runs only while the rays play.
        if (!isRayMovementPaused)
        {
            if (!heatmapStarted)
            {
                heatmapStarted = true;
                ShowHeatmap();
            }
            heatmapElapsed += Time.deltaTime;
        }

        while (nextArrival < arrivals.Count && arrivals[nextArrival].time <= heatmapElapsed)
        {
            Arrival a = arrivals[nextArrival++];
            float current = heatmapPowers[a.rx];
            heatmapPowers[a.rx] = combineHeatmapByMax && !float.IsNaN(current) ? Mathf.Max(current, a.power) : a.power;
            heatmapDirty = true;
        }

        if (heatmapDirty && HeatmapShown)
        {
            UploadHeatmapPowers(heatmapPowers);
            heatmapDirty = false;
        }
    }

    // Restart: every cell back to no value, the clock back to 0.
    private void ResetHeatmapAnimation()
    {
        ResetHeatmapAnimationState();
        if (HeatmapShown) UploadHeatmapPowers(heatmapPowers);
        heatmapDirty = false;
    }

    private void EnsureHeatmapAnimationBuilt()
    {
        if (heatmapBuiltForVersion == data.DataSetVersion) return;
        heatmapBuiltForVersion = data.DataSetVersion;

        IReadOnlyList<RayPathSet_v2> paths = data.LoadedHeatmapPath;
        combineHeatmapByMax = data.CombineHeatmapByMax;

        arrivals = new List<Arrival>(paths.Count);
        heatmapPowers = new Dictionary<Vector3, float>();
        // A path never arrives before the one listed ahead of it for the same transmitter and
        // cell, so ties keep the listed order and each cell ends on its final RSS_dBm.
        Dictionary<(string, Vector3), float> lastTimeAtRx = new Dictionary<(string, Vector3), float>();

        for (int p = 0; p < paths.Count; p++)
        {
            RayPathSet_v2 path = paths[p];
            List<Vector3> points = path.PathPositions;
            if (points.Count == 0) continue;

            Vector3 rx = points[points.Count - 1];

            float length = 0f;
            for (int k = 0; k + 1 < points.Count; k++) length += Vector3.Distance(points[k], points[k + 1]);

            float time = RaySpeed > 0f ? length / RaySpeed : 0f;
            if (lastTimeAtRx.TryGetValue((path.SourceFile, rx), out float previous)) time = Mathf.Max(time, previous);
            lastTimeAtRx[(path.SourceFile, rx)] = time;

            float power = float.IsNaN(path.ArrivalPower_dBm) ? path.TotalPowerNum : path.ArrivalPower_dBm;

            arrivals.Add(new Arrival { time = time, rx = rx, power = power, order = p });
            heatmapPowers[rx] = float.NaN;
        }

        arrivals.Sort((a, b) => a.time != b.time ? a.time.CompareTo(b.time) : a.order.CompareTo(b.order));

        if (arrivals.Count == 0)
        {
            arrivals = null;
            heatmapPowers = null;
        }

        ResetHeatmapAnimationState();
    }

    private void ResetHeatmapAnimationState()
    {
        heatmapElapsed = 0f;
        nextArrival = 0;
        heatmapStarted = false;
        heatmapDirty = true;

        if (heatmapPowers == null) return;
        List<Vector3> keys = new List<Vector3>(heatmapPowers.Keys);
        foreach (Vector3 rx in keys) heatmapPowers[rx] = float.NaN;
    }

    // ==============================================================================================
    // Growing rays: a line behind every filtered-path particle
    // ==============================================================================================
    // Starts at the transmitter and grows through every point the particle has passed up to where
    // it is now, in the particle's current colour; once the particle arrives it takes the colour
    // of the path's received power and stays. Rebuilt every frame, so Restart shrinks it back.

    private const float RAY_WIDTH = 0.01f;

    private GameObject growingRayGroup;
    private LineRenderer[] growingRays;            // per ray index; null for full paths
    private int growingRaysBuiltForVersion = -1;
    private int growingRaysBuiltForCount = -1;
    private Material growingRayMaterial;
    private readonly List<Vector3> growingRayPoints = new List<Vector3>();

    private int RayCount => particles != null ? Mathf.Min(particles.Length, loadedRaysPath.Count) : 0;

    private void UpdateGrowingRays()
    {
        if (growingRaysBuiltForVersion != data.DataSetVersion || growingRaysBuiltForCount != RayCount)
            RebuildGrowingRays();

        if (growingRays == null) return;

        for (int i = 0; i < growingRays.Length; i++)
        {
            LineRenderer line = growingRays[i];
            if (line == null) continue;

            List<Vector3> positions = loadedRaysPath[i].PathPositions;
            bool complete = completed_particles != null && i < completed_particles.Length && completed_particles[i];

            growingRayPoints.Clear();
            if (complete)
            {
                growingRayPoints.AddRange(positions);
            }
            else
            {
                int passed = Mathf.Clamp(loadedRaysPath[i].PathPositionsIdx, 0, positions.Count - 1);
                for (int k = 0; k <= passed; k++) growingRayPoints.Add(positions[k]);
                growingRayPoints.Add(particles[i].position);
            }

            line.positionCount = growingRayPoints.Count;
            for (int k = 0; k < growingRayPoints.Count; k++) line.SetPosition(k, growingRayPoints[k]);

            Color color = complete ? RayFinalColor(i) : (Color)particles[i].startColor;
            line.startColor = color;
            line.endColor = color;
        }
    }

    // Colour (with opacity) of ray i at its received power.
    private Color RayFinalColor(int i)
    {
        ParticleSystem.Particle p = particles[i];
        ApplyPowerAppearance(ref p, i, i < pathTotalLengths.Length ? pathTotalLengths[i] : float.MaxValue);
        return p.startColor;
    }

    private void RebuildGrowingRays()
    {
        if (growingRayGroup != null) Destroy(growingRayGroup);
        growingRayGroup = null;
        growingRays = null;
        growingRaysBuiltForVersion = data.DataSetVersion;
        growingRaysBuiltForCount = RayCount;

        int count = RayCount;
        if (count == 0) return;

        // Sprites/Default: unlit and uses the vertex colour's alpha, like the static ray lines.
        if (growingRayMaterial == null) growingRayMaterial = new Material(Shader.Find("Sprites/Default"));

        growingRayGroup = new GameObject("GrowingRays");
        growingRays = new LineRenderer[count];

        for (int i = 0; i < count; i++)
        {
            if (data.IsFullPath(loadedRaysPath[i])) continue;

            GameObject obj = new GameObject($"GrowingRay_{i}");
            obj.transform.SetParent(growingRayGroup.transform, false);
            LineRenderer line = obj.AddComponent<LineRenderer>();
            line.sharedMaterial = growingRayMaterial;
            line.useWorldSpace = true;
            line.startWidth = RAY_WIDTH;
            line.endWidth = RAY_WIDTH;
            line.numCapVertices = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.positionCount = 0;
            growingRays[i] = line;
        }
    }

    // ==============================================================================================
    // Static ray lines, highlights and the direct line (Task1)
    // ==============================================================================================
    // A highlighted path is drawn RAY_HIGHLIGHT_WIDTH_SCALE times as thick, in RAY_HIGHLIGHT_COLOR.
    // The selection is kept as indices into the loaded paths, so it survives the lines being
    // rebuilt.

    public const float RAY_HIGHLIGHT_WIDTH_SCALE = 3f;
    public static readonly Color RAY_HIGHLIGHT_COLOR = Color.green;

    private LineRenderer[] ray_objects;
    private readonly HashSet<int> highlightedRayPaths = new HashSet<int>();
    private LineRenderer directLine;

    public bool RaysShown => ray_objects != null;
    public int HighlightedRayCount => highlightedRayPaths.Count;

    // Draw the static rays if they are not up.
    public void ShowMainRays()
    {
        if (ray_objects == null) MarkPathLine_MultiPaths();
    }

    public void HideMainRays() => ClearPathLine_MultiPaths();

    // Highlight the given paths (indices into the loaded paths), drawing the rays if needed.
    public void HighlightRays(IEnumerable<int> pathIndices)
    {
        highlightedRayPaths.Clear();

        if (pathIndices != null)
            foreach (int i in pathIndices)
                if (i >= 0 && i < loadedRaysPath.Count) highlightedRayPaths.Add(i);

        if (ray_objects == null) MarkPathLine_MultiPaths();
        else RestyleRayLines();
    }

    // Every path the predicate accepts, e.g. p => p.Total_Interactions_for_Path == 0.
    public void HighlightRays(Func<RayPathSet_v2, bool> match)
    {
        List<int> hits = new List<int>();
        for (int i = 0; i < loadedRaysPath.Count; i++)
            if (match(loadedRaysPath[i])) hits.Add(i);
        HighlightRays(hits);
    }

    public void ClearRayHighlights()
    {
        if (highlightedRayPaths.Count == 0) return;
        highlightedRayPaths.Clear();
        RestyleRayLines();
    }

    // A straight Tx -> Rx line in the highlight style: the route the signal cannot take.
    public void ShowDirectLine()
    {
        if (loadedRaysPath.Count == 0)
        {
            Debug.LogWarning("ShowDirectLine: no paths loaded, cannot tell where Tx and Rx are.");
            return;
        }

        // The first filtered path: a full path ends at one of the sample points, not the receiver.
        RayPathSet_v2 path = loadedRaysPath.Find(p => !data.IsFullPath(p)) ?? loadedRaysPath[0];
        List<Vector3> points = path.PathPositions;
        if (points.Count < 2) return;

        if (directLine == null)
        {
            directLine = new GameObject("DirectLine_LoS").AddComponent<LineRenderer>();
            directLine.material = new Material(Shader.Find("Sprites/Default"));
            directLine.useWorldSpace = true;
            directLine.numCapVertices = 3;
            directLine.numCornerVertices = 3;
        }

        StyleRayLine(directLine, true);
        directLine.positionCount = 2;
        directLine.SetPositions(new[] { points[0], points[points.Count - 1] });
    }

    public void ClearDirectLine()
    {
        if (directLine == null) return;
        Destroy(directLine.gameObject);
        directLine = null;
    }

    private void RestyleRayLines()
    {
        if (ray_objects == null) return;
        for (int i = 0; i < ray_objects.Length; i++)
            StyleRayLine(ray_objects[i], highlightedRayPaths.Contains(i));
    }

    private void StyleRayLine(LineRenderer lineRenderer, bool highlighted)
    {
        if (lineRenderer == null) return;

        float width = highlighted ? RAY_WIDTH * RAY_HIGHLIGHT_WIDTH_SCALE : RAY_WIDTH;
        lineRenderer.startWidth = width;
        lineRenderer.endWidth = width;

        Color color = highlighted ? RAY_HIGHLIGHT_COLOR : (Color)viz_color;
        lineRenderer.startColor = color;
        lineRenderer.endColor = color;
    }

    private void MarkPathLine_MultiPaths()
    {
        // Never draw on top of an existing set: it would be orphaned on screen.
        ClearPathLine_MultiPaths();

        ray_objects = new LineRenderer[loadedRaysPath.Count];

        for (int i = 0; i < loadedRaysPath.Count; i++)
        {
            RayPathSet_v2 rayPath = loadedRaysPath[i];

            // Lines for the filtered paths only: the full set's ~1300 paths to sample points
            // are drawn as particles, and as lines would bury the ones that matter.
            if (data.IsFullPath(rayPath)) continue;

            LineRenderer lineRenderer = new GameObject("PathLine_" + rayPath.RxNum).AddComponent<LineRenderer>();
            lineRenderer.material = new Material(Shader.Find("Sprites/Default"));
            StyleRayLine(lineRenderer, highlightedRayPaths.Contains(i));
            lineRenderer.useWorldSpace = true;
            lineRenderer.numCapVertices = 3;
            lineRenderer.numCornerVertices = 3;
            lineRenderer.positionCount = rayPath.PathPositions.Count;
            lineRenderer.SetPositions(rayPath.PathPositions.ToArray());
            ray_objects[i] = lineRenderer;
        }
    }

    // Destroy (not just empty) each line's GameObject, or every dataset swap leaves a set behind.
    private void ClearPathLine_MultiPaths()
    {
        if (ray_objects == null) return;

        foreach (LineRenderer r in ray_objects)
        {
            if (r == null) continue;
            r.positionCount = 0;        // Destroy is deferred to end of frame; hide it now
            Destroy(r.gameObject);
        }

        ray_objects = null;
    }

    // ==============================================================================================
    // Live intersection marks (a mark left at each interaction point a ray passes)
    // ==============================================================================================

    private int totalNumOfIntersectionMarks;
    private bool isShowIntersectionMarksOnPass;
    private ParticleSystem.Particle[] intersectionMarksParticlesOnPass;
    private int currentMarkIdxOnPass;

    public bool IntersectionMarksVisible => isShowIntersectionMarksOnPass;

    public void ToggleLiveMarksVisibility()
    {
        if (isShowIntersectionMarksOnPass) DisableMarksOnPass();
        else EnableMarksOnPass();
    }

    public void EnableMarksOnPass()
    {
        isShowIntersectionMarksOnPass = true;
        SetRendererVisible(particleSystem3, true);
    }

    public void DisableMarksOnPass()
    {
        isShowIntersectionMarksOnPass = false;
        SetRendererVisible(particleSystem3, false);
    }

    // Every interaction point (all points but the first and last of each path).
    private void InitTotalNumOfIntersectionMarks()
    {
        totalNumOfIntersectionMarks = 0;
        foreach (RayPathSet_v2 rayPath in loadedRaysPath)
            if (rayPath.PathPositions.Count > 2)
                totalNumOfIntersectionMarks += rayPath.PathPositions.Count - 2;
    }

    private void InitializeMarksOnPass()
    {
        if (particleSystem3 == null)
        {
            Debug.LogError("ParticleSystem3 is not assigned! Cannot mark path positions with particles.");
            return;
        }
        if (totalNumOfIntersectionMarks == 0) return;

        var partSysMain3 = particleSystem3.main;
        partSysMain3.maxParticles = totalNumOfIntersectionMarks;
        partSysMain3.startLifetime = float.MaxValue;
        partSysMain3.startColor = Color.green;

        // Pre-allocated, all invisible.
        intersectionMarksParticlesOnPass = new ParticleSystem.Particle[totalNumOfIntersectionMarks];
        for (int i = 0; i < totalNumOfIntersectionMarks; i++)
        {
            intersectionMarksParticlesOnPass[i].position = Vector3.zero;
            intersectionMarksParticlesOnPass[i].startSize = 0f;
            intersectionMarksParticlesOnPass[i].remainingLifetime = 0f;
        }

        currentMarkIdxOnPass = 0;
        particleSystem3.SetParticles(intersectionMarksParticlesOnPass, totalNumOfIntersectionMarks);
    }

    private void AddIntersectionMarkOnPass(Vector3 position)
    {
        if (particleSystem3 == null || intersectionMarksParticlesOnPass == null) return;

        if (currentMarkIdxOnPass >= totalNumOfIntersectionMarks)
        {
            Debug.LogError($"Intersection marks exceed the pre-computed total ({totalNumOfIntersectionMarks}).");
            return;
        }

        intersectionMarksParticlesOnPass[currentMarkIdxOnPass].position = position;
        intersectionMarksParticlesOnPass[currentMarkIdxOnPass].startColor = viz_color;
        intersectionMarksParticlesOnPass[currentMarkIdxOnPass].startSize = raySize * 0.8f;
        intersectionMarksParticlesOnPass[currentMarkIdxOnPass].remainingLifetime = float.MaxValue;
        currentMarkIdxOnPass++;
    }

    // Scene button: remove every live mark.
    public void ResetIntersectionMarksOnPass()
    {
        if (particleSystem3 == null || intersectionMarksParticlesOnPass == null) return;

        for (int i = 0; i < totalNumOfIntersectionMarks; i++)
        {
            intersectionMarksParticlesOnPass[i].startSize = 0f;
            intersectionMarksParticlesOnPass[i].remainingLifetime = 0f;
        }

        currentMarkIdxOnPass = 0;
        particleSystem3.SetParticles(intersectionMarksParticlesOnPass, totalNumOfIntersectionMarks);
    }
}

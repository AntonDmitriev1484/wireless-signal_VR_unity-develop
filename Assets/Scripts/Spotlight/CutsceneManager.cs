/*
 *  CutsceneManager: a cutscene authored as a list of steps in the Inspector. Steps play in list
 *  order (drag to reorder); each Next shows the next step. A step can:
 *
 *    - move the view    viewpoint: a CinemachineCamera placed in the scene (optional)
 *    - aim the view     focus: a Transform to look at, e.g. a CameraCue (optional). Where the
 *                       view aims:
 *                         focus set                         -> the focus
 *                         no focus, viewpoint + highlight   -> the centre of the highlighted objects
 *                         no focus, no highlight            -> the viewpoint's own rotation
 *                       (with no viewpoint, only a focus turns the view; a highlight alone does not)
 *    - transition       how the camera gets there: Cinemachine blend style + time
 *    - highlight        objects to spotlight (CameraCues or any GameObject), plus the runtime
 *                       Tx / Rx markers, which cannot be referenced from the scene
 *    - order            camera first then highlight, highlight first, or both together
 *    - text             shown in the Q&A panel by the task manager
 *    - behaviors        TaskManagerBehaviors the task manager switches on for the step, e.g.
 *                       NextAfterFull or PlayFullOnStart (see TaskManagerBehaviors.cs). Carried here, applied there.
 *
 *  At Begin the steps are laid out on one Timeline (built at runtime): a CinemachineTrack for the
 *  camera (bound to a CinemachineBrain on the player camera) and a SpotlightTrack for the
 *  highlight. ShowStep(i) plays step i's section and holds on its last frame (CutscenePlayer).
 *
 *  While a step moves the camera, the player is frozen (PlayerController off) and the brain
 *  drives the camera. Finish() plays the outro, then either blends back to where the player
 *  stood (ReturnToPlayer) or moves the player to the last view (StayAtLastView), and hands
 *  control back. A cutscene with no camera steps never touches the player.
 *
 *  Use: add this component to a GameObject in the scene and fill in Steps. A task manager calls
 *  Begin, ShowStep for each of its states, and Finish (see HighlightTestTaskManager, which plays
 *  cutscenes listed as Cutscene steps in a PlayManager).
 *
 *  Only one cutscene runs at a time: Begin cuts short any other cutscene still running (e.g. one
 *  still playing its outro), so two never fight over the camera.
 */

using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Timeline;

public enum CutsceneStepOrder { CameraThenHighlight, HighlightThenCamera, Together }

// Objects that only exist at runtime, so cannot be dragged into a step.
// Saved in the scene by number: add new members at the END.
//   FullPathParticleN: the particle of demo_full's path N, assuming the demo's full paths are loaded
//   (SetDemoPaths(full: true, ...)): an invisible ParticleFollower tracks it so the spotlight can.
public enum CutsceneRuntimeTarget { Transmitter, Receiver, FullPathParticle85, FullPathParticle570 }

[Serializable]
public class CutsceneStep
{
    [TextArea(2, 5)] public string text;

    [Header("Camera (optional)")]
    [Tooltip("Where the view moves to: a CinemachineCamera placed in the scene. Empty = stay where the previous step left the view.")]
    public CinemachineCamera viewpoint;

    [Tooltip("What the view aims at, e.g. a CameraCue. Empty = the centre of the highlighted objects if there are any, else the viewpoint's own rotation.")]
    public Transform focus;

    [Tooltip("How the camera moves to this step's view (used only when viewpoint or focus is set).")]
    public CinemachineBlendDefinition transition = new(CinemachineBlendDefinition.Styles.EaseInOut, 1.5f);

    [Header("Highlight (optional)")]
    [Tooltip("Objects to put a spotlight circle around: CameraCues or any GameObject.")]
    public List<GameObject> highlight = new();

    [Tooltip("Runtime objects to highlight as well (they are spawned when data loads).")]
    public List<CutsceneRuntimeTarget> highlightRuntime = new();

    [Tooltip("Whether the camera moves before the highlight appears, after it, or at the same time.")]
    public CutsceneStepOrder order = CutsceneStepOrder.CameraThenHighlight;

    [Header("Task manager (optional)")]
    [Tooltip("Behaviours the task manager switches on while this step is shown (see TaskManagerBehaviors.cs): e.g. NextAfterFull, PlayFullOnStart.")]
    public List<TaskManagerBehavior> behaviors = new();
}

public class CutsceneManager : MonoBehaviour
{
    public enum FinishMode
    {
        ReturnToPlayer,   // blend back to where the player was standing
        StayAtLastView,   // move the player to where the last camera step left the view
    }

    [Tooltip("Played in list order: one step per Next.")]
    public List<CutsceneStep> steps = new();

    [Tooltip("What happens to the view after the last step.")]
    public FinishMode onFinish = FinishMode.ReturnToPlayer;

    [Tooltip("Blend back to the player (ReturnToPlayer only).")]
    public CinemachineBlendDefinition finishTransition = new(CinemachineBlendDefinition.Styles.EaseInOut, 1f);

    private const double HIGHLIGHT_EASE = 0.5;   // spotlight fade in / out
    private const double MIN_SECTION = 0.1;
    private const int PLAYER_VIEW_PRIORITY = 1000;

    public int StepCount => steps.Count;
    public string TextFor(int step) => step >= 0 && step < steps.Count ? steps[step].text : "";
    public IReadOnlyList<TaskManagerBehavior> BehaviorsFor(int step) =>
        step >= 0 && step < steps.Count ? steps[step].behaviors : Array.Empty<TaskManagerBehavior>();
    public bool IsRunning => player != null;

    private static CutsceneManager active;

    // ---- Runtime ---------------------------------------------------------------------------------
    private CutscenePlayer player;
    private double[] sectionStart, sectionEnd;
    private double outroStart, outroEnd;

    private bool usesCamera;
    private Camera cam;
    private CinemachineBrain brain;
    private bool brainAdded;
    private PlayerController playerController;
    private Vector3 camLocalPosition;
    private Quaternion camLocalRotation;
    private readonly List<GameObject> runtimeObjects = new();

    // Build the timeline and take over the view if any step moves the camera.
    public void Begin(Camera camera, SpotlightOverlay overlay, Main main)
    {
        if (IsRunning) Abort();
        if (active != null && active != this) active.Abort();
        active = this;

        cam = camera;
        usesCamera = steps.Exists(s => s.viewpoint != null || s.focus != null);

        player = CutscenePlayer.Create($"{name}_Cutscene");

        CinemachineCamera playerView = usesCamera ? TakeOverCamera() : null;
        TimelineAsset timeline = BuildTimeline(overlay, main, playerView);

        player.Load(timeline);
    }

    public void ShowStep(int step)
    {
        if (!IsRunning || step < 0 || step >= steps.Count) return;
        player.PlayRange(sectionStart[step], sectionEnd[step]);
    }

    // Play the outro (highlight fades, camera returns or stays), then give control back.
    public void Finish()
    {
        if (!IsRunning) return;
        player.PlayRange(outroStart, outroEnd, Teardown);
    }

    // Stop at once, without the outro.
    public void Abort()
    {
        if (IsRunning) Teardown();
    }

    private void OnDisable() => Abort();

    // ==============================================================================================
    // Camera
    // ==============================================================================================

    // Freeze the player and let a CinemachineBrain drive the camera, starting from a camera
    // parked at the current view - so the first transition blends from where the player looks.
    private CinemachineCamera TakeOverCamera()
    {
        camLocalPosition = cam.transform.localPosition;
        camLocalRotation = cam.transform.localRotation;

        playerController = cam.GetComponentInParent<PlayerController>();
        if (playerController != null) playerController.enabled = false;

        CinemachineCamera playerView = NewRuntimeCamera("CutscenePlayerView", cam.transform.position, cam.transform.rotation);
        playerView.Priority = PLAYER_VIEW_PRIORITY;   // the brain's own pick, under the timeline's override

        brain = cam.GetComponent<CinemachineBrain>();
        brainAdded = brain == null;
        if (brainAdded) brain = cam.gameObject.AddComponent<CinemachineBrain>();
        brain.enabled = true;

        return playerView;
    }

    private CinemachineCamera NewRuntimeCamera(string cameraName, Vector3 position, Quaternion rotation)
    {
        GameObject go = new GameObject(cameraName);
        go.transform.SetPositionAndRotation(position, rotation);
        runtimeObjects.Add(go);

        CinemachineCamera vcam = go.AddComponent<CinemachineCamera>();
        vcam.Lens = LensSettings.FromCamera(cam);
        vcam.Priority = 0;
        return vcam;
    }

    // The camera a step cuts or blends to, or null when the step leaves the view alone.
    //   focus set:                    a runtime camera at the viewpoint (or the previous view)
    //                                 aiming at the focus;
    //   viewpoint + highlight:        a runtime camera at the viewpoint aiming at the centre of
    //                                 the highlighted objects (moving ones, i.e. particles, left
    //                                 out: with only those, the viewpoint keeps its rotation);
    //   viewpoint only:               the viewpoint itself, with its own rotation;
    //   nothing (or highlight only):  null, the view stays as it is.
    private CinemachineCamera ShotFor(CutsceneStep step, Transform previousView, List<GameObject> targets)
    {
        Transform lookAt = step.focus;
        if (lookAt == null && step.viewpoint != null && targets.Count > 0) lookAt = AimPointFor(targets);
        if (lookAt == null) return step.viewpoint;

        Transform from = step.viewpoint != null ? step.viewpoint.transform : previousView;
        CinemachineCamera aim = NewRuntimeCamera($"Cutscene_Focus_{lookAt.name}", from.position, from.rotation);
        if (step.viewpoint != null) aim.Lens = step.viewpoint.Lens;
        aim.LookAt = lookAt;
        aim.gameObject.AddComponent<CinemachineHardLookAt>();
        return aim;
    }

    // An empty at the centre of the targets' combined bounds (renderers, else colliders, else
    // their positions), for the camera to look at.
    private Transform AimPointFor(List<GameObject> targets)
    {
        Bounds all = default;
        bool any = false;
        foreach (GameObject go in targets)
        {
            if (go.TryGetComponent(out ParticleFollower _)) continue;   // moving: no fixed point to aim at

            Bounds b = ScreenProjection.TryGetWorldBounds(go, out Bounds wb) ? wb : new Bounds(go.transform.position, Vector3.zero);
            if (any) all.Encapsulate(b); else { all = b; any = true; }
        }

        if (!any) return null;

        GameObject point = new GameObject("Highlight");
        point.transform.position = all.center;
        runtimeObjects.Add(point);
        return point.transform;
    }

    // ==============================================================================================
    // Timeline
    // ==============================================================================================

    private TimelineAsset BuildTimeline(SpotlightOverlay overlay, Main main, CinemachineCamera playerView)
    {
        TimelineAsset timeline = ScriptableObject.CreateInstance<TimelineAsset>();
        CinemachineTrack cameraTrack = usesCamera ? timeline.CreateTrack<CinemachineTrack>(null, "Camera") : null;
        SpotlightTrack spotTrack = timeline.CreateTrack<SpotlightTrack>(null, "Spotlight");

        sectionStart = new double[steps.Count];
        sectionEnd = new double[steps.Count];

        double t = 0;
        TimelineClip prevCam = null, prevSpot = null;
        Transform previousView = playerView != null ? playerView.transform : null;

        for (int i = 0; i < steps.Count; i++)
        {
            CutsceneStep step = steps[i];
            List<GameObject> targets = TargetsFor(step, main);
            CinemachineCamera shot = usesCamera ? ShotFor(step, previousView, targets) : null;

            double T = shot != null ? step.transition.BlendTime : 0;
            double H = targets.Count > 0 ? HIGHLIGHT_EASE : 0;

            double camStart, spotStart, end;
            switch (step.order)
            {
                case CutsceneStepOrder.HighlightThenCamera: spotStart = t; camStart = t + H; end = t + H + T; break;
                case CutsceneStepOrder.Together: camStart = spotStart = t; end = t + Math.Max(T, H); break;
                default: camStart = t; spotStart = t + T; end = t + T + H; break;
            }
            sectionStart[i] = t;
            sectionEnd[i] = Math.Max(end, t + MIN_SECTION);

            // ---- camera: hold the previous shot until this one has blended in
            if (shot != null)
            {
                TimelineClip clip = cameraTrack.CreateClip<CinemachineShot>();
                clip.displayName = shot.name;
                clip.start = camStart;
                clip.duration = 1e4;   // trimmed when the next shot (or the outro) is known
                SetShotCamera((CinemachineShot)clip.asset, shot);

                if (prevCam != null)
                {
                    prevCam.duration = camStart + T - prevCam.start;
                    if (T > 0)
                    {
                        clip.blendInDuration = T;
                        prevCam.blendOutDuration = T;
                    }
                }
                else if (T > 0)
                {
                    clip.easeInDuration = T;   // from the player's view
                }
                clip.mixInCurve = step.transition.BlendCurve;

                prevCam = clip;
                previousView = shot.transform;
            }

            // ---- highlight
            TimelineClip spot = null;
            if (targets.Count > 0)
            {
                spot = spotTrack.CreateClip<SpotlightClip>();
                spot.displayName = $"Spotlight {i + 1}";
                spot.start = spotStart;
                spot.duration = 1e4;
                ((SpotlightClip)spot.asset).SetTargets(player.Director, targets);
            }

            if (prevSpot != null && spot != null && spotStart <= t)
            {
                // Highlight changes with the view standing still: cross-fade, so objects in both
                // keep their circle and the screen stays dimmed.
                prevSpot.duration = spotStart + H - prevSpot.start;
                prevSpot.blendOutDuration = H;
                spot.blendInDuration = H;
            }
            else
            {
                if (prevSpot != null) FadeOutAt(prevSpot, t);
                if (spot != null) spot.easeInDuration = H;
            }
            prevSpot = spot;

            t = sectionEnd[i];
        }

        // ---- outro
        outroStart = t;
        double Tf = prevCam != null && onFinish == FinishMode.ReturnToPlayer ? finishTransition.BlendTime : 0;
        outroEnd = t + Math.Max(MIN_SECTION, Math.Max(Tf, prevSpot != null ? HIGHLIGHT_EASE : 0));

        if (prevSpot != null) FadeOutAt(prevSpot, outroStart);
        if (prevCam != null)
        {
            if (onFinish == FinishMode.ReturnToPlayer)
            {
                prevCam.duration = outroStart + Tf - prevCam.start;
                if (Tf > 0)
                {
                    prevCam.easeOutDuration = Tf;
                    prevCam.mixOutCurve = Reversed(finishTransition.BlendCurve);
                }
            }
            else
            {
                prevCam.duration = outroEnd + 1 - prevCam.start;   // hold through the outro
            }
        }

        if (usesCamera) player.Director.SetGenericBinding(cameraTrack, brain);
        player.Director.SetGenericBinding(spotTrack, overlay);
        return timeline;
    }

    private static void FadeOutAt(TimelineClip clip, double time)
    {
        clip.duration = Math.Max(time + HIGHLIGHT_EASE - clip.start, HIGHLIGHT_EASE * 2);
        clip.easeOutDuration = HIGHLIGHT_EASE;
    }

    private List<GameObject> TargetsFor(CutsceneStep step, Main main)
    {
        List<GameObject> targets = new();
        foreach (GameObject go in step.highlight)
            if (go != null) targets.Add(go);

        foreach (CutsceneRuntimeTarget rt in step.highlightRuntime)
        {
            GameObject go = RuntimeTarget(rt, main);
            if (go != null && !targets.Contains(go)) targets.Add(go);
        }
        return targets;
    }

    private GameObject RuntimeTarget(CutsceneRuntimeTarget target, Main main)
    {
        switch (target)
        {
            case CutsceneRuntimeTarget.Transmitter: return main.TxMarker;
            case CutsceneRuntimeTarget.Receiver: return main.RxMarker;
            case CutsceneRuntimeTarget.FullPathParticle85: return ParticleTarget(85, main);
            case CutsceneRuntimeTarget.FullPathParticle570: return ParticleTarget(570, main);
            default: return null;
        }
    }

    // One follower per particle per cutscene, destroyed with the cutscene's other runtime objects.
    private readonly Dictionary<int, GameObject> particleTargets = new();

    private GameObject ParticleTarget(int particleIndex, Main main)
    {
        if (particleTargets.TryGetValue(particleIndex, out GameObject existing) && existing != null) return existing;

        if (!main.TryGetParticlePosition(particleIndex, out _))
            Debug.LogWarning($"{name}: there is no particle {particleIndex} (are the demo's full paths loaded?).");

        GameObject follower = ParticleFollower.Create(main, particleIndex).gameObject;
        runtimeObjects.Add(follower);
        particleTargets[particleIndex] = follower;
        return follower;
    }

    private void SetShotCamera(CinemachineShot shot, CinemachineCamera vcam)
    {
        PropertyName exposedName = new PropertyName(Guid.NewGuid().ToString());
        shot.VirtualCamera.exposedName = exposedName;
        player.Director.SetReferenceValue(exposedName, vcam);
    }

    // A 0 -> 1 blend curve as a 1 -> 0 fade-out curve, for Timeline's mix-out.
    private static AnimationCurve Reversed(AnimationCurve curve)
    {
        const int SAMPLES = 16;
        Keyframe[] keys = new Keyframe[SAMPLES + 1];
        for (int k = 0; k <= SAMPLES; k++)
        {
            float p = k / (float)SAMPLES;
            keys[k] = new Keyframe(p, 1f - curve.Evaluate(p));
        }
        return new AnimationCurve(keys);
    }

    // ==============================================================================================
    // Teardown
    // ==============================================================================================

    private void Teardown()
    {
        // Where the cutscene left the view, before the brain lets go of the camera.
        Vector3 viewPosition = cam != null ? cam.transform.position : Vector3.zero;
        Quaternion viewRotation = cam != null ? cam.transform.rotation : Quaternion.identity;

        if (player != null)
        {
            // Stop now rather than leave it to Destroy at the end of the frame: a cutscene begun
            // straight after must not have its spotlight cleared by this one's late shutdown.
            player.enabled = false;   // no more LateUpdate holds
            player.Director.Stop();   // releases the camera override and clears the spotlight
            Destroy(player.gameObject);
        }
        player = null;
        if (active == this) active = null;

        if (usesCamera)
        {
            // Disabled, never destroyed - also when this cutscene added it. Destroy is deferred to
            // the end of the frame, so a cutscene begun in the same frame (back-to-back cutscene
            // steps: Finish, then the next one's Begin aborts this) would find this brain, bind
            // its timeline to it, and lose it a moment later: its camera would never move.
            if (brain != null) brain.enabled = false;
            brain = null;

            if (cam != null)
            {
                cam.transform.localPosition = camLocalPosition;
                cam.transform.localRotation = camLocalRotation;
            }

            if (playerController != null)
            {
                if (onFinish == FinishMode.StayAtLastView) playerController.PlaceCamera(viewPosition, viewRotation);
                playerController.enabled = true;
            }
            playerController = null;
        }

        foreach (GameObject go in runtimeObjects)
            if (go != null) Destroy(go);
        runtimeObjects.Clear();
        particleTargets.Clear();
    }
}

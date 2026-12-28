/*
 *  Game: the study's gameplay layer. Owns everything that lasts the whole session:
 *
 *    - which task manager is active, and the hand-over between managers (Next / Back);
 *    - the participant UI (GameUI), the highlight rings (ObjectHighlighter) and the trial log;
 *    - the lesson props in the scene (T1 / T2 / T3 objects and their materials, the TV).
 *
 *  Task managers (Assets/Scripts/TaskManagers/) are given this Game and reach everything through
 *  it: Main (rendering), Data (DataLoader), UI (GameUI), Highlighter.
 *
 *  Manager chains (Next runs them left to right, Back right to left for the design study):
 *    design study (useDesignStudyManagers):
 *      HighlightTestTaskManager -> Design_DemoTaskManager -> Design_MaterialTaskManager
 *        -> Design_CommunicationTaskManager
 *        -> Design_InterferenceTaskManager
 *    tutorial (useDesignStudyManagers off):
 *      TutorialTaskManager -> Lesson1TaskManager
 *
 *  The old lesson managers (DemoTaskManager, Task1Manager, Task2Manager) are kept in
 *  TaskManagers/ but no longer run.
 */

using System.Collections.Generic;
using System.Linq;
using Unity.Cinemachine;
using UnityEngine;

[RequireComponent(typeof(Main), typeof(DataLoader))]
public class Game : MonoBehaviour
{
    // ---- Scene references (Inspector) ------------------------------------------------------------
    [Header("QA panel")]
    [SerializeField] private GameObject qTextObj;
    [SerializeField] private GameObject a1TextObj;
    [SerializeField] private GameObject a2TextObj;
    [SerializeField] private GameObject a3TextObj;
    [SerializeField] private GameObject a4TextObj;

    [Header("Lesson props")]
    [SerializeField] private GameObject T1obj1;
    [SerializeField] private GameObject T1obj2;
    [SerializeField] private GameObject T1obj3;
    [SerializeField] private GameObject T1obj4;
    [SerializeField] private GameObject T2obj1;
    [SerializeField] private GameObject T3obj1;
    [SerializeField] private GameObject T3obj2;
    [SerializeField] private GameObject T3obj3;
    [SerializeField] private GameObject tv_obj;

    [SerializeField] private Material mat_obj1;
    [SerializeField] private Material mat_obj2;
    [SerializeField] private Material mat_obj3;
    [SerializeField] private Material mat_obj4;
    [SerializeField] private Material mat_objNeutral;
    [SerializeField] private Material mat_objDisabled;

    [Header("Highlights")]
    [SerializeField] private Sprite highlightCircleSprite;

    [Header("Flow")]
    [SerializeField, Tooltip("Run the design-study managers instead of the tutorial")]
    private bool useDesignStudyManagers = true;

    // ---- What task managers use ------------------------------------------------------------------
    public Main Main { get; private set; }
    public DataLoader Data { get; private set; }
    public GameUI UI { get; private set; }
    public ObjectHighlighter Highlighter { get; private set; }
    public SpotlightOverlay Spotlight { get; private set; }   // dims the screen around highlighted objects
    public Camera PlayerCamera { get; private set; }

    public GameObject TvObject => tv_obj;
    public Material[] OptionMaterials => new[] { mat_obj1, mat_obj2, mat_obj3, mat_obj4 };

    // The task manager currently driving the QA panel.
    public ITaskManager CurrentTaskManager { get; private set; }

    // ==============================================================================================
    // Lifecycle
    // ==============================================================================================

    private void Awake()
    {
        Main = GetComponent<Main>();
        Data = GetComponent<DataLoader>();
        UI = new GameUI(this, Main, qTextObj, new[] { a1TextObj, a2TextObj, a3TextObj, a4TextObj });
    }

    private void Start()
    {
        // Start of the run, before anything can be logged against it.
        TrialLog.BeginSession();
        Main.OnAllRaysCompleted += TrialLog.AnimationCompleted;

        Camera playerCamera = FindPlayerCamera();
        if (playerCamera == null) return;
        PlayerCamera = playerCamera;

        // Cinemachine drives the camera only during cutscenes (CutsceneManager turns the brain
        // on). The editor adds a brain to the camera when a CinemachineCamera is created; left on,
        // it would take the view from the player as soon as the scene starts.
        if (playerCamera.TryGetComponent(out CinemachineBrain brain)) brain.enabled = false;

        Highlighter = new GameObject("ObjectHighlighter").AddComponent<ObjectHighlighter>();
        Highlighter.Initialize(playerCamera, highlightCircleSprite);

        Spotlight = new GameObject("SpotlightOverlay").AddComponent<SpotlightOverlay>();
        Spotlight.Initialize(playerCamera);

        // Researcher tools: Design Menu (R) and the clip recorder (F8).
        gameObject.AddComponent<DesignMenu>().Initialize(this, playerCamera);
        gameObject.AddComponent<DesignRecorder>().Initialize(Main, Data);

        UI.HideAnswerButtons();
        ResetLessonProps();

        UI.WireAnswerButtons(ButtonAnswer);
        UI.FindMenuButtons();     // must follow WireAnswerButtons - see that method's note

        // Wooden Shelf / Metal Cabinet stay hidden except in Design_MaterialTaskManager and Lesson 1's materials steps.
        DesignSceneObjects.Initialize();

        // State ids (red, top right) and the graph they refer to.
        Flow = BuildFlowGraph(useDesignStudyManagers);
        WriteFlowGraph();
        gameObject.AddComponent<StateIdDisplay>().Initialize(this);

        CurrentTaskManager = useDesignStudyManagers
            ? new HighlightTestTaskManager(this)
            : new TutorialTaskManager(this);
        CurrentTaskManager.DoState();
    }

    // Safety net for a run that ends early. Task2Manager writes the files when it reaches
    // Complete; a partial log is worth more than none. Writing twice replaces the same two files.
    private void OnApplicationQuit()
    {
        TrialLog.Write();
    }

    private void Update()
    {
        HandlePlayHotkey();
        UI.Update();

        // Sampled rather than hooked into the buttons: the heatmap and ray lines are also changed
        // by task managers and dataset swaps. TrialLog ignores an unchanged state.
        TrialLog.SetVizState("heatmap", Main.HeatmapShown);
        TrialLog.SetVizState("rays", Main.RaysShown);

        // Opening an animation run; closing it is left to OnAllRaysCompleted / the lessons.
        if (Main.IsAnyAnimationPlaying) TrialLog.AnimationStarted();
    }

    private static Camera FindPlayerCamera()
    {
        GameObject player = GameObject.Find("Player");
        if (player == null) { Debug.LogError("Player not found."); return null; }

        Transform cameraTransform = player.transform.Find("Camera");
        if (cameraTransform == null) { Debug.LogError("Camera not found under Player."); return null; }

        Camera camera = cameraTransform.GetComponent<Camera>();
        if (camera == null) Debug.LogError("No Camera component found on Player/Camera.");
        return camera;
    }

    // ==============================================================================================
    // QA panel buttons
    // ==============================================================================================

    // Wired to the answer buttons at runtime (GameUI.WireAnswerButtons).
    public void ButtonAnswer(int answer)
    {
        if (CurrentTaskManager == null) return;

        // Selecting an option reloads the dataset and restarts the animation - drop any text the
        // interrupted run left behind before the new state puts its own on screen.
        Main.ClearAllMessageText();

        CurrentTaskManager.OnAnswerSelected(answer);
    }

    // Wired to Next in PanelQA.
    public void ButtonNext()
    {
        if (CurrentTaskManager == null) return;

        // A state entered part-way through an animation starts from a clean screen.
        Main.ClearAllMessageText();

        CurrentTaskManager.Advance();

        // Hand over to the next manager when the current one finishes. The last manager of each
        // chain matches nothing and simply stays.
        if (CurrentTaskManager.IsComplete)
        {
            ITaskManager next = NextManager(CurrentTaskManager);
            if (next != null) CurrentTaskManager = next;
        }

        CurrentTaskManager.DoState();
    }

    // Wired to Back in PanelQA. Steps the current manager back one state. Lessons never rewind
    // into the previous manager; the design study (single-state managers) does.
    public void ButtonBack()
    {
        if (CurrentTaskManager == null) return;

        Main.ClearAllMessageText();

        // Stepping back cancels whatever the state being left was waiting on - the restored
        // state arms its own gate from DoState if it needs one.
        UI.ReleaseWaitPlay();
        UI.CancelWaitTimer();

        // Strip the outgoing state's decoration before restoring, so a restored state can set
        // its own ring or message from DoState.
        Highlighter?.ClearAllHighlights();
        Main.SetMessage("");

        if (CurrentTaskManager is DesignPlaceholderTaskManager design)
        {
            ITaskManager previous = PreviousDesignManager(design);
            if (previous != null)
            {
                design.Leave();   // undo what it set up (objects, labels, data files)
                CurrentTaskManager = previous;
            }
            CurrentTaskManager.DoState();
            return;
        }

        CurrentTaskManager.Back();
        CurrentTaskManager.DoState();
    }

    // ==============================================================================================
    // Jump to (Design Menu)
    // ==============================================================================================

    // The two chains, in Next order (NextManager must agree): what each manager is called, how to
    // start it, and how it describes its states for the flow graph.
    private sealed class ChainEntry
    {
        public string label;
        public System.Type type;
        public System.Func<Game, ITaskManager> create;
        public System.Func<List<FlowGraph.State>> describe;
    }

    private static ChainEntry Entry<T>(string label, System.Func<Game, ITaskManager> create,
        System.Func<List<FlowGraph.State>> describe) where T : ITaskManager =>
        new ChainEntry { label = label, type = typeof(T), create = create, describe = describe };

    private static readonly ChainEntry[] TUTORIAL_CHAIN =
    {
        Entry<TutorialTaskManager>("Tutorial", g => new TutorialTaskManager(g), TutorialTaskManager.DescribeStates),
        Entry<Lesson1TaskManager>("Lesson 1", g => new Lesson1TaskManager(g), Lesson1TaskManager.DescribeStates),
    };

    private static readonly ChainEntry[] DESIGN_CHAIN =
    {
        Entry<HighlightTestTaskManager>("Highlight Test", g => new HighlightTestTaskManager(g), HighlightTestTaskManager.DescribeStates),
        Entry<Design_DemoTaskManager>("Design: Demo", g => new Design_DemoTaskManager(g), DesignPlaceholderTaskManager.DescribeStates),
        Entry<Design_MaterialTaskManager>("Design: Material", g => new Design_MaterialTaskManager(g), DesignPlaceholderTaskManager.DescribeStates),
        Entry<Design_CommunicationTaskManager>("Design: Comm.", g => new Design_CommunicationTaskManager(g), DesignPlaceholderTaskManager.DescribeStates),
        Entry<Design_InterferenceTaskManager>("Design: Interference", g => new Design_InterferenceTaskManager(g), DesignPlaceholderTaskManager.DescribeStates),
    };

    // The managers the Design Menu can jump to, each started from its first state. Both chains;
    // Next carries on from there through that manager's chain.
    private static readonly ChainEntry[] JUMP_TARGETS = TUTORIAL_CHAIN.Concat(DESIGN_CHAIN).ToArray();

    // Every state of both chains, numbered: the running chain first, so its first state is 0.
    // Reads the PlayManagers in the open scene, so it also works in edit mode (FlowGraphMenu).
    public static FlowGraph BuildFlowGraph(bool designStudyFirst)
    {
        (string, IList<FlowGraph.Block>) Chain(string name, ChainEntry[] chain) =>
            (name, chain.Select(e => new FlowGraph.Block { type = e.type, label = e.label, states = e.describe() }).ToList());

        var tutorial = Chain("Tutorial chain (useDesignStudyManagers off)", TUTORIAL_CHAIN);
        var design = Chain("Design study chain (useDesignStudyManagers on)", DESIGN_CHAIN);
        return FlowGraph.Build(designStudyFirst ? new[] { design, tutorial } : new[] { tutorial, design });
    }

    public FlowGraph Flow { get; private set; }

    // The id of the state on screen (FlowGraph), or -1.
    public int CurrentStateId =>
        CurrentTaskManager == null || Flow == null ? -1 : Flow.IdOf(CurrentTaskManager.GetType(), CurrentTaskManager.CurrentState);

    // Trials/FlowGraph.txt beside the trial logs, rewritten each run.
    private void WriteFlowGraph()
    {
        try
        {
            string root = System.IO.Directory.GetParent(Application.dataPath)?.FullName;
            if (root == null) return;
            string dir = System.IO.Path.Combine(root, "Trials");
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "FlowGraph.txt"), Flow.ToString());
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"Game: could not write the flow graph: {e.Message}");
        }
    }

    public static int JumpTargetCount => JUMP_TARGETS.Length;
    public static string JumpTargetLabel(int i) => JUMP_TARGETS[i].label;

    // Replace the current manager with a fresh one of JUMP_TARGETS[i], at its start.
    public void JumpTo(int i)
    {
        if (i < 0 || i >= JUMP_TARGETS.Length) return;

        Main.ClearAllMessageText();
        UI.ReleaseWaitPlay();
        UI.CancelWaitTimer();
        Highlighter?.ClearAllHighlights();
        Main.SetMessage("");

        CurrentTaskManager?.Leave();
        UI.HideTextEntry();
        UI.HideAnswerButtons();
        Main.SelectVisualization(Main.Visualization.Full);   // as at the start of the session

        CurrentTaskManager = JUMP_TARGETS[i].create(this);
        CurrentTaskManager.DoState();
    }

    private ITaskManager NextManager(ITaskManager current)
    {
        switch (current)
        {
            case HighlightTestTaskManager _: return new Design_DemoTaskManager(this);
            case Design_DemoTaskManager _: return new Design_MaterialTaskManager(this);
            case Design_MaterialTaskManager _: return new Design_CommunicationTaskManager(this);
            case Design_CommunicationTaskManager _: return new Design_InterferenceTaskManager(this);

            case TutorialTaskManager _: return new Lesson1TaskManager(this);
            // Lesson1TaskManager is the last of the tutorial chain: it matches nothing and stays.
            default: return null;
        }
    }

    private ITaskManager PreviousDesignManager(ITaskManager current)
    {
        switch (current)
        {
            case Design_InterferenceTaskManager _: return new Design_CommunicationTaskManager(this);
            case Design_CommunicationTaskManager _: return new Design_MaterialTaskManager(this);
            case Design_MaterialTaskManager _: return new Design_DemoTaskManager(this);
            case Design_DemoTaskManager _: return new HighlightTestTaskManager(this, startAtEnd: true);
            default: return null;
        }
    }

    // ==============================================================================================
    // Keyboard
    // ==============================================================================================

    // T: play the rays. Pressing T again while they are still moving restarts them (and they keep
    // playing). Goes through Main.RayPlayPause / Restart, so it behaves exactly like the Play and
    // Restart buttons, including satisfying a WaitPlay gate.
    private void HandlePlayHotkey()
    {
        // Fully qualified: a `using UnityEngine.InputSystem` here would clash with UIElements types.
        UnityEngine.InputSystem.Keyboard keyboard = UnityEngine.InputSystem.Keyboard.current;
        if (keyboard == null || !keyboard.tKey.wasPressedThisFrame || GameUI.IsTyping) return;

        bool stillMoving;
        bool finished;
        if (MoveTempParticles.AnyActive)
        {
            List<MoveTempParticles> temps = MoveTempParticles.ActiveInstances();
            stillMoving = temps.Exists(t => t.IsPlaying && !t.IsComplete);
            finished = temps.TrueForAll(t => t.IsComplete);
        }
        else
        {
            finished = Main.AllRaysCompleted();
            stillMoving = !Main.RaysPaused && !finished;
        }

        if (stillMoving)
        {
            Main.Restart();   // keeps playing: Restart resumes whatever was playing
            return;
        }

        // Not moving: either paused part-way (resume) or finished (start over, then play).
        if (finished) Main.Restart();
        if (!Main.IsAnyAnimationPlaying) Main.RayPlayPause();
    }

    // ==============================================================================================
    // Highlights and lesson props
    // ==============================================================================================

    // Whether highlight rings are drawn (Design Menu toggle).
    public bool HighlightsVisible => Highlighter == null || Highlighter.ShowHighlights;
    public void ToggleHighlights()
    {
        if (Highlighter != null) Highlighter.ShowHighlights = !Highlighter.ShowHighlights;
    }

    // Lesson props start neutral (T1, incl. the TV) or disabled (T2, T3).
    private void ResetLessonProps()
    {
        SetMaterial(mat_objNeutral, T1obj1, T1obj2, T1obj3, T1obj4);
        SetMaterial(mat_objDisabled, T2obj1);
        SetMaterial(mat_objDisabled, T3obj1, T3obj2, T3obj3);
    }

    private static void SetMaterial(Material material, params GameObject[] objects)
    {
        foreach (GameObject obj in objects)
            if (obj != null && obj.TryGetComponent(out MeshRenderer renderer))
                renderer.material = material;
    }
}

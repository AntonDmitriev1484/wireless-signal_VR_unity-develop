/*
 *  Lesson1TaskManager: lesson 1, a mix of free-gameplay steps and cutscenes authored in the
 *  PlayManager on "Lesson1_Gameplay". Runs after TutorialTaskManager (useDesignStudyManagers off).
 *  How the steps run is shared with the other PlayManager-driven managers: see GameplayTaskManager.
 *
 *  Scene: TV antenna receiver, the demo's full + filtered paths, full first - so a cutscene's
 *  FullPathParticleN runtime highlight finds demo_full's path N.
 *
 *  Without Lesson1_Gameplay in the scene it runs a single FreeRoam step.
 *  When every step is done it shows a closing message and writes the trial log.
 *
 *  PhoneOptimization, LosCreation and ReflectionCreation are multiple-choice tasks with screens of
 *  their own (McqFlow, ported from Task1Manager's three tasks): each option A-D loads its dataset
 *  from Resources/<task>_data/. In phone_optimization the options move the phone (the receiver
 *  while it runs); in los_creation and reflection_creation they move a cabinet, the TV stays.
 *  Leaving one puts the scene back.
 *
 *  A step's Data may name one of these tasks (e.g. "los_creation"): it loads the room the task's
 *  question opens on - that option's dataset and cabinet - so a cutscene before the task shows it.
 *
 *  Adding a Play step: add a member to PlayStep (a [Tooltip] becomes its description in the
 *  Inspector), then give it a Question in Questions, a case in ShowPlay, or an McqTask and a
 *  case in PlayFlowFor.
 */

using System.Collections.Generic;
using UnityEngine;

public class Lesson1TaskManager : GameplayTaskManager<Lesson1TaskManager.PlayStep>
{
    public const string GAMEPLAY_OBJECT = "Lesson1_Gameplay";

    // ---- Play steps offered to the PlayManager dropdown ------------------------------------------
    public enum PlayStep
    {
        [Tooltip("Free movement. Next continues. Its text can be set below (empty = the built-in text).")]
        [EditableText]
        FreeRoam,

        [Tooltip("Free movement, with a text box in place of the answer buttons. Next unlocks once something is typed; the text is logged. Its prompt can be set below (empty = the built-in prompt).")]
        [EditableText]
        [TextEntry]
        FreeRoamTextEntry,

        [Tooltip("Multiple choice: which of four spots gives the phone the best signal? Each option (A-D) loads its own dataset from phone_optimization_data/. After Next: the right or wrong explanation; a wrong answer goes back to the question. Its question can be set below (empty = the built-in question).")]
        [EditableText]
        PhoneOptimization,

        [Tooltip("Multiple choice: where should the cabinet go so the TV keeps a strong signal? Each option (A-D) loads its own dataset and cabinet from los_creation_data/. After Next: the right or wrong explanation; the right one shows the paths. A wrong answer goes back to the question. Its question can be set below (empty = the built-in question).")]
        [EditableText]
        LosCreation,

        [Tooltip("Multiple choice: where should the metal cabinet go to reflect the signal to the TV? Opens with an intro screen. Each option (A-D) loads its own dataset and cabinet from reflection_creation_data/. After Next: the right or wrong explanation; the right one highlights the paths bouncing off the cabinet, then a screen on transmission through the wall. Its question can be set below (empty = the built-in question).")]
        [EditableText]
        ReflectionCreation,
    }

    // ---- Multiple-choice tasks (McqFlow) ---------------------------------------------------------
    // Answer key: B, as phone_optimization_data/metrics/summary.json's 'correct' field says - though
    // its measurements put D strongest (-34.3 dBm; B -43.6, A -52.5, C -53.0).
    // The explanation texts are placeholders.
    private static readonly McqTask PHONE_OPTIMIZATION = new McqTask
    {
        name = "phone_optimization",
        prompt = "You're using your phone. Which one of these locations will give you the highest signal strength?",
        correct = 'B',
        correctText = "[Placeholder] Correct! B gets the strongest signal.",
        wrongText =
        {
            { 'A', "[Placeholder] Not quite. A gets a weaker signal than the best spot. Try another location." },
            { 'D', "[Placeholder] Not quite. D gets a weaker signal than the best spot. Try another location." },
            { 'C', "[Placeholder] Not quite. C gets a weaker signal than the best spot. Try another location." },
        },
        dataFolder = "phone_optimization_data",
        filePrefix = "Router_downlink",
        receiver = Main.ReceiverModel.Phone,
        optionRx = 1,
    };

    // Answer key from los_creation_data/metrics/summary.json: A (-49.5 dBm, line of sight kept;
    // D -61.1, C -63.1, B -78.0). The explanation texts are placeholders.
    private static readonly McqTask LOS_CREATION = new McqTask
    {
        name = "los_creation",
        prompt = "The TV isn't getting a very strong signal - the furniture and walls are all impacting it. " +
                 "Where can you put this cabinet so that the TV gets the strongest signal?",
        correct = 'A',
        correctText = "[Placeholder] Correct! With the cabinet at A, nothing blocks the direct path from the router to the TV.",
        wrongText =
        {
            { 'B', "[Placeholder] Not quite. At B the cabinet blocks the direct path from the router to the TV. Try a spot that is out of that line." },
            { 'C', "[Placeholder] Not quite. At C the cabinet blocks the direct path from the router to the TV. Try a spot that is out of that line." },
            { 'D', "[Placeholder] Not quite. At D the cabinet blocks the direct path from the router to the TV. Try a spot that is out of that line." },
        },
        dataFolder = "los_creation_data",
        filePrefix = "Router_downlink",
        cabinets = true,
        showPathsOnCorrect = true,
    };

    // Answer key from reflection_creation_data/metrics/summary.json: B (-61.5 dBm, 6 paths off the
    // cabinet; C -72.2, D -72.6, A -73.8). Intro, question, correct and after texts are
    // Task1Manager's (check them against this layout); the wrong texts are placeholders.
    private static readonly McqTask REFLECTION_CREATION = new McqTask
    {
        name = "reflection_creation",
        intro = "Someone glued your router to the table in the other room, so now you're getting a bad signal again. " +
                "You can't move it back, but you might not need to in order to get a good signal.",
        prompt = "Some materials, like metal, can reflect signals! It seems like placing this metal cabinet somewhere can improve the signal strength at the TV. " +
                 "Can you place the cabinet so that the TV gets the best signal strength?",
        correct = 'B',
        correctText = GameUI.HighlightSubstrings(
            "Correct! The metal cabinet acts like a mirror: the signal from the router bounces off it, travels through the doorway and reaches the TV. " +
            "That reflected path is now the strongest one arriving at the TV, which is why the signal improves so much.",
            new List<string> { "reflected path" }),
        wrongText =
        {
            { 'A', "[Placeholder] Not quite. At A the cabinet does not reflect the router's signal toward the TV. Try to place it so the router 'mirrors' onto the TV." },
            { 'C', "[Placeholder] Not quite. At C the cabinet does not reflect the router's signal toward the TV. Try to place it so the router 'mirrors' onto the TV." },
            { 'D', "[Placeholder] Not quite. At D the cabinet does not reflect the router's signal toward the TV. Try to place it so the router 'mirrors' onto the TV." },
        },
        afterText = GameUI.HighlightSubstrings(
            "Some materials like walls, can let signal through, but absorb part of it, and weaken it substantially. " +
            "This wall absorbs a lot of the signal, and only has a single strong path that passes directly through it.",
            new List<string> { "single strong path", "directly" }),
        dataFolder = "reflection_creation_data",
        filePrefix = "Router_downlink",
        cabinets = true,
        highlightCabinetBounces = true,
        afterDirectLine = true,
    };

    private static readonly McqTask[] MCQ_TASKS = { PHONE_OPTIMIZATION, LOS_CREATION, REFLECTION_CREATION };

    private static McqTask TaskFor(PlayStep play) => play switch
    {
        PlayStep.PhoneOptimization => PHONE_OPTIMIZATION,
        PlayStep.LosCreation => LOS_CREATION,
        PlayStep.ReflectionCreation => REFLECTION_CREATION,
        _ => null,
    };

    private static McqTask TaskNamed(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        foreach (McqTask t in MCQ_TASKS)
            if (t.name == name) return t;
        return null;
    }

    private const string FREE_ROAM_TEXT = "Walk around and look at the room.\n\nPress Next when you are ready.";
    private const string FREE_ROAM_TEXT_ENTRY_TEXT = "Walk around and look at the room.\n\nDescribe what you found in the box below, then press Next.";

    protected override string GameplayObject => GAMEPLAY_OBJECT;

    // Its states for the flow graph (state ids), from the PlayManager in the scene. A flow step's
    // screens must match the flow PlayFlowFor returns for it.
    public static List<FlowGraph.State> DescribeStates() => Describe(GAMEPLAY_OBJECT, FlowScreensFor);

    private static FlowGraph.FlowScreen[] FlowScreensFor(PlayStep play)
    {
        McqTask task = TaskFor(play);
        return task != null ? McqFlow.ScreensFor(task) : null;
    }

    public Lesson1TaskManager(Game game, bool startAtEnd = false) : base(game)
    {
        game.Main.SetReceiverModel(Main.ReceiverModel.Antenna);
        game.Data.SetDemoPaths(full: true, filtered: true);

        LoadSteps(startAtEnd);
    }

    // The Wooden Shelf and Metal Cabinet (with their labels, as in Design_MaterialTaskManager) are
    // in the room whenever the materials data is: the step that sets Data = materials and after.
    // They fade in when they appear (the materials cutscene), MATERIALS_FADE_SECONDS.
    private const string MATERIALS_DATA = "materials";
    private const float MATERIALS_FADE_SECONDS = 2f;
    private bool materialObjectsShown;

    // Data naming an MCQ task: the room its question opens on (that option's dataset).
    protected override void UseData(string prefix)
    {
        McqTask task = TaskNamed(prefix);
        if (task != null)
        {
            McqFlow.LoadOption(game, task, task.OpeningOption);
            return;
        }
        game.Main.SetReceiverModel(Main.ReceiverModel.Antenna);
        base.UseData(prefix);
    }

    protected override void ShowSceneFor(string data)
    {
        ShowMaterialObjects(data == MATERIALS_DATA);
        McqTask task = TaskNamed(data);
        ShowRoomCabinet(task != null && task.cabinets ? task : null);
    }

    // The opening option's cabinet while a task's room is shown before its step (the task's own
    // step spawns all four).
    private GameObject roomCabinet;
    private McqTask roomCabinetTask;

    private void ShowRoomCabinet(McqTask task)
    {
        if (task == roomCabinetTask) return;
        if (roomCabinet != null) Object.Destroy(roomCabinet);
        roomCabinet = task != null ? McqFlow.SpawnCabinet(task, task.OpeningOption) : null;
        roomCabinetTask = task;
    }

    private void ShowMaterialObjects(bool show)
    {
        if (show == materialObjectsShown) return;
        DesignSceneObjects.ShowMaterialObjects(show, show ? MATERIALS_FADE_SECONDS : 0f);
        materialObjectsShown = show;
    }

    public override void Leave()
    {
        base.Leave();
        ShowMaterialObjects(false);
        ShowRoomCabinet(null);
    }

    // The receiver the lesson's other steps expect, put back when a multiple-choice step is left.
    // Set before the reload: the base class reloads the next step's data (or the demo) right after.
    private void RestoreScene() => game.Main.SetReceiverModel(Main.ReceiverModel.Antenna);

    protected override IPlayFlow PlayFlowFor(PlayStep play, string text)
    {
        switch (play)
        {
            case PlayStep.PhoneOptimization:
            case PlayStep.LosCreation:
            case PlayStep.ReflectionCreation:
                return new McqFlow(game, TaskFor(play), nameof(Lesson1TaskManager), text, RestoreScene);
            default:
                return null;
        }
    }

    protected override void ShowPlay(PlayStep play, string text)
    {
        switch (play)
        {
            case PlayStep.FreeRoam:
                ui.QuestionText.text = text ?? FREE_ROAM_TEXT;
                break;

            case PlayStep.FreeRoamTextEntry:
                ui.QuestionText.text = text ?? FREE_ROAM_TEXT_ENTRY_TEXT;
                break;
        }
    }

    protected override List<Step> FallbackSteps() => new() { PlayStepOf(PlayStep.FreeRoam) };

    protected override void ShowComplete()
    {
        ui.QuestionText.text = "Lesson 1 complete! Thank you.\n\nPlease wait for the researcher.";
        TrialLog.Write();
    }
}

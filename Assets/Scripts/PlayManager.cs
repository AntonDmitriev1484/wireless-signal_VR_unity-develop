/*
 *  PlayManager: the running order of a task manager, authored in the Inspector. Each step is
 *  either
 *
 *    - Play       free gameplay: the player can move. The step itself is one of the task
 *                 manager's predefined Play steps (often a multiple-choice question that updates
 *                 the manager's state), picked from a dropdown;
 *    - Cutscene   a cutscene authored right in the step, with the same fields as a
 *                 CutsceneManager (steps, onFinish, finishTransition). One of its steps plays
 *                 per Next; the camera is taken over while it runs and handed back after its last
 *                 step. The task manager builds a CutsceneManager from it at runtime.
 *
 *  Steps run in list order (drag to reorder), so cutscenes and gameplay mix freely: Play,
 *  Cutscene, Play, Play, Cutscene ... After the last step the next task manager starts.
 *
 *  Which Play steps the dropdown offers: the members of the nested enum PlayStep of the task
 *  manager named in taskManager (e.g. HighlightTestTaskManager.PlayStep). A [Tooltip] on a member
 *  is shown next to the dropdown. The step stores the member's name, so reordering the enum is
 *  safe; renaming a member leaves steps that used it marked missing. A member marked
 *  [EditableText] also shows a Text field: the panel text for that step (empty = the step's
 *  built-in text).
 *
 *  PlayManager holds no game state - it is only the list. The task manager reads it and runs it
 *  (see HighlightTestTaskManager).
 */

using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Cinemachine;
using UnityEngine;

public enum GameplayStepKind { Play, Cutscene }

[Serializable]
public class GameplayStep
{
    public GameplayStepKind kind = GameplayStepKind.Play;

    [Tooltip("Before this step starts, load Resources/<Data>_filtered, _full and _heatmap (e.g. \"materials\") as the demo data. The steps after it keep it until another step sets one. Empty = keep what the steps before loaded (the task manager's own data if none did).")]
    public string data = "";

    [Tooltip("Play: one of the task manager's predefined Play steps.")]
    public string play = "";

    [Tooltip("Play: the panel text, for Play steps that allow it. Empty = the step's built-in text.")]
    [TextArea(2, 6)]
    public string text = "";

    [Tooltip("Cutscene: played in list order, one step per Next (see CutsceneManager).")]
    public List<CutsceneStep> cutsceneSteps = new();

    [Tooltip("Cutscene: what happens to the view after its last step.")]
    public CutsceneManager.FinishMode onFinish = CutsceneManager.FinishMode.ReturnToPlayer;

    [Tooltip("Cutscene: blend back to the player (ReturnToPlayer only).")]
    public CinemachineBlendDefinition finishTransition = new(CinemachineBlendDefinition.Styles.EaseInOut, 1f);

    public override string ToString() =>
        kind == GameplayStepKind.Play ? $"Play {play}" : $"Cutscene ({cutsceneSteps.Count} steps)";
}

// On a PlayStep member: its panel text can be set per step in the PlayManager (GameplayStep.text).
[AttributeUsage(AttributeTargets.Field)]
public class EditableTextAttribute : Attribute { }

// On a PlayStep member: the step shows a text box in the QA panel in place of the answer buttons,
// and Next unlocks once something has been typed. What was typed is logged (TrialLog.TextAnswer).
[AttributeUsage(AttributeTargets.Field)]
public class TextEntryAttribute : Attribute { }

// On a string field holding a task manager's class name: the Inspector shows a dropdown of the
// task managers that define Play steps.
public class PlayStepProviderAttribute : PropertyAttribute { }

public class PlayManager : MonoBehaviour
{
    public const string PLAY_STEP_ENUM = "PlayStep";

    [Tooltip("The task manager whose Play steps the dropdowns offer.")]
    [PlayStepProvider]
    public string taskManager = nameof(HighlightTestTaskManager);

    [Tooltip("Played in list order: each Play step and each cutscene step takes one Next.")]
    public List<GameplayStep> steps = new();

    // ---- Play steps by task manager (used by the Inspector) --------------------------------------

    // Task managers that offer Play steps: ITaskManager classes with a nested enum PlayStep.
    public static IEnumerable<Type> Providers() =>
        typeof(ITaskManager).Assembly.GetTypes()
            .Where(t => typeof(ITaskManager).IsAssignableFrom(t) && !t.IsAbstract && PlayStepEnum(t) != null)
            .OrderBy(t => t.Name);

    public static Type PlayStepEnum(string taskManagerName)
    {
        Type type = typeof(ITaskManager).Assembly.GetType(taskManagerName ?? "");
        return type != null ? PlayStepEnum(type) : null;
    }

    private static Type PlayStepEnum(Type taskManager)
    {
        Type nested = taskManager.GetNestedType(PLAY_STEP_ENUM);
        return nested != null && nested.IsEnum ? nested : null;
    }
}

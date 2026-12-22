/*
 *  TaskManagerBehaviors.cs (class Hook): behaviours a step can switch on in its task manager,
 *  chosen from a list in the Inspector (CutsceneStep.behaviors). The task manager calls
 *  Hook.Apply when it shows the step.
 *
 *    NextAfter...   Next (and the answer buttons) stay locked until the participant presses that
 *                   menu button. Uses GameUI.WaitPlay, so the awaited button is highlighted, and
 *                   Back still works (it releases the gate).
 *    Play...OnStart the particle animation restarts and plays as soon as the step is shown, with
 *                   the named layer made opaque.
 *
 *  Actions run before gates, whatever their order in the list: starting the animation presses
 *  Play/Restart in code, which would otherwise open a NextAfterPlay gate at once.
 *
 *  Behaviours common to every task manager live here. One that only makes sense for a single task
 *  manager can be added to TaskManagerBehavior and handled in that manager before it calls
 *  Hook.Apply (Apply ignores members it has no case for).
 */

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public enum TaskManagerBehavior
{
    // ---- gates
    [Tooltip("Next unlocks once the Full button is pressed.")] NextAfterFull,
    [Tooltip("Next unlocks once the Paths button is pressed.")] NextAfterPaths,
    [Tooltip("Next unlocks once the Map button is pressed.")] NextAfterMap,
    [Tooltip("Next unlocks once Play or Restart is pressed.")] NextAfterPlay,

    // ---- actions
    [Tooltip("Make the full paths opaque, then restart and play the animation.")] PlayFullOnStart,
    [Tooltip("Make the filtered paths opaque (full faded), then restart and play the animation.")] PlayPathsOnStart,
}

public static class Hook
{
    public static void Apply(IEnumerable<TaskManagerBehavior> behaviors, Game game)
    {
        if (behaviors == null) return;

        List<TaskManagerBehavior> gates = new();
        foreach (TaskManagerBehavior behavior in behaviors)
        {
            if (IsGate(behavior)) gates.Add(behavior);
            else Act(behavior, game);
        }
        foreach (TaskManagerBehavior gate in gates) Gate(gate, game);
    }

    public static bool IsGate(TaskManagerBehavior behavior) => behavior switch
    {
        TaskManagerBehavior.NextAfterFull => true,
        TaskManagerBehavior.NextAfterPaths => true,
        TaskManagerBehavior.NextAfterMap => true,
        TaskManagerBehavior.NextAfterPlay => true,
        _ => false,
    };

    // ---- Gates ------------------------------------------------------------------------------------

    // One gate at a time: GameUI holds a single WaitPlay, so a second NextAfter... replaces the first.
    private static void Gate(TaskManagerBehavior behavior, Game game)
    {
        GameUI ui = game.UI;
        switch (behavior)
        {
            case TaskManagerBehavior.NextAfterFull: WaitFor(ui, ui.FullButton, "Full"); break;
            case TaskManagerBehavior.NextAfterPaths: WaitFor(ui, ui.RaysButton, "Paths"); break;
            case TaskManagerBehavior.NextAfterMap: WaitFor(ui, ui.HeatmapButton, "Map"); break;
            case TaskManagerBehavior.NextAfterPlay: ui.WaitPlay(); break;
        }
    }

    // WaitPlay(null) would wait on Play/Restart instead, so a missing button leaves Next open.
    private static void WaitFor(GameUI ui, Button button, string buttonName)
    {
        if (button == null)
        {
            Debug.LogWarning($"Hook: no {buttonName} button found; Next is not gated.");
            return;
        }
        ui.WaitPlay(button);
    }

    // ---- Actions ----------------------------------------------------------------------------------

    private static void Act(TaskManagerBehavior behavior, Game game)
    {
        Main main = game.Main;
        switch (behavior)
        {
            case TaskManagerBehavior.PlayFullOnStart:
                if (!main.FullOpaque) main.ToggleFullHighlight();
                PlayFromStart(main);
                break;

            case TaskManagerBehavior.PlayPathsOnStart:
                if (main.FullOpaque) main.ToggleFullHighlight();
                if (!main.RaysOpaque) main.ToggleRays();
                PlayFromStart(main);
                break;
        }
    }

    private static void PlayFromStart(Main main)
    {
        main.Restart();                                   // keeps play / pause as it was
        if (!main.IsAnyAnimationPlaying) main.RayPlayPause();
    }
}

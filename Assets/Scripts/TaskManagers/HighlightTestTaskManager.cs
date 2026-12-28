/*
 *  HighlightTestTaskManager: a mix of free-gameplay steps and cutscenes, authored in the
 *  PlayManager on "HighlightTest_Gameplay". First in the design-study chain. How the steps run
 *  is shared with TutorialTaskManager: see GameplayTaskManager.
 *
 *  Fallbacks when there is no HighlightTest_Gameplay: the CutsceneManager on "HighlightTestCutscene"
 *  as the only step, else the built-in demo cutscene:
 *    1  no highlight
 *    2  transmitter highlighted               "This is a transmitter"
 *    3  transmitter and receiver highlighted  "This is a receiver"
 *
 *  Adding a Play step: add a member to PlayStep (a [Tooltip] becomes its description in the
 *  Inspector), then either give it a Question in QUESTIONS or a case in ShowPlay.
 */

using System.Collections.Generic;
using UnityEngine;

public class HighlightTestTaskManager : GameplayTaskManager<HighlightTestTaskManager.PlayStep>
{
    public const string GAMEPLAY_OBJECT = "HighlightTest_Gameplay";
    public const string CUTSCENE_OBJECT = "HighlightTestCutscene";

    // ---- Play steps offered to the PlayManager dropdown ------------------------------------------
    public enum PlayStep
    {
        [Tooltip("Free movement. Shows a short prompt; Next continues.")]
        FreeRoam,

        [Tooltip("Question: which device sends the signal? The answer is stored and Next waits for one.")]
        IdentifyTransmitter,

        [Tooltip("Question: which material blocks WiFi the most? The answer is stored and Next waits for one.")]
        BlockingMaterial,

        [Tooltip("Shows the answers given so far in this manager, with the correct ones.")]
        ReviewAnswers,
    }

    private static readonly Dictionary<PlayStep, Question> QUESTIONS = new()
    {
        [PlayStep.IdentifyTransmitter] = new Question
        {
            text = "Look around the room.\n\nWhich device sends the WiFi signal?",
            options = new[] { "The router", "The TV antenna", "The lamp", "The window" },
            correct = 0,
        },
        [PlayStep.BlockingMaterial] = new Question
        {
            text = "Which material do you think blocks WiFi the most?",
            options = new[] { "Wood", "Glass", "Metal", "Drywall" },
            correct = 2,
        },
    };

    protected override string GameplayObject => GAMEPLAY_OBJECT;

    // Its states for the flow graph (state ids), from the PlayManager in the scene.
    public static List<FlowGraph.State> DescribeStates() => Describe(GAMEPLAY_OBJECT, null);
    protected override IReadOnlyDictionary<PlayStep, Question> Questions => QUESTIONS;

    // startAtEnd: entered with Back from the next manager, so resume on the last step.
    public HighlightTestTaskManager(Game game, bool startAtEnd = false) : base(game)
    {
        // The demo scene: TV antenna receiver, the demo's full + filtered paths. Loaded before the
        // steps so the Tx / Rx markers exist when a cutscene resolves its targets.
        game.Main.SetReceiverModel(Main.ReceiverModel.Antenna);
        game.Data.SetDemoPaths(full: true, filtered: true);

        LoadSteps(startAtEnd);
    }

    protected override void ShowPlay(PlayStep play, string text)
    {
        switch (play)
        {
            case PlayStep.FreeRoam:
                ui.QuestionText.text = "Walk around and explore the room.\n\nPress Next when you are ready.";
                break;

            case PlayStep.ReviewAnswers:
                ui.QuestionText.text = ReviewText();
                break;
        }
    }

    private string ReviewText()
    {
        if (Answers.Count == 0) return "No answers yet.\n\nPress Next to continue.";

        string text = "Your answers:\n";
        foreach (KeyValuePair<PlayStep, Question> entry in QUESTIONS)
        {
            if (!Answers.TryGetValue(entry.Key, out int chosen)) continue;
            Question q = entry.Value;
            text += chosen == q.correct
                ? $"\n{q.options[chosen]}: correct"
                : $"\n{q.options[chosen]}: the answer is {q.options[q.correct]}";
        }
        return text + "\n\nPress Next to continue.";
    }

    protected override List<Step> FallbackSteps()
    {
        GameObject authored = GameObject.Find(CUTSCENE_OBJECT);
        CutsceneManager cutscene = authored != null && authored.TryGetComponent(out CutsceneManager c) && c.StepCount > 0
            ? c
            : BuiltInDemo();
        return new List<Step> { CutsceneStepOf(cutscene) };
    }

    // The original three-step demo, as a cutscene made in code (no camera moves).
    private static CutsceneManager BuiltInDemo()
    {
        GameObject existing = GameObject.Find("HighlightTestCutscene_BuiltIn");
        CutsceneManager demo = existing != null
            ? existing.GetComponent<CutsceneManager>()
            : new GameObject("HighlightTestCutscene_BuiltIn").AddComponent<CutsceneManager>();

        demo.steps.Clear();
        demo.steps.Add(new CutsceneStep { text = "Highlight test.\n\nPress Next to start." });
        demo.steps.Add(new CutsceneStep
        {
            text = "This is a transmitter",
            highlightRuntime = { CutsceneRuntimeTarget.Transmitter },
        });
        demo.steps.Add(new CutsceneStep
        {
            text = "This is a receiver",
            highlightRuntime = { CutsceneRuntimeTarget.Transmitter, CutsceneRuntimeTarget.Receiver },
        });
        return demo;
    }
}

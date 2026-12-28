/*
 *  TutorialTaskManager: the tutorial, a mix of free-gameplay steps and cutscenes authored in the
 *  PlayManager on "Tutorial_Gameplay". Its own chain, run instead of the old lesson chain
 *  (DemoTaskManager -> Task1Manager -> Task2Manager) when Game.useDesignStudyManagers is off.
 *  How the steps run is shared with HighlightTestTaskManager: see GameplayTaskManager.
 *
 *  Scene: TV antenna receiver, the demo's full + filtered paths (as DemoTaskManager starts).
 *
 *  Without Tutorial_Gameplay in the scene it runs Welcome -> FreeRoam -> TryPlay.
 *  When every step is done it shows a closing message and writes the trial log.
 *
 *  Adding a Play step: add a member to PlayStep (a [Tooltip] becomes its description in the
 *  Inspector), then either give it a Question in QUESTIONS or a case in ShowPlay.
 */

using System.Collections.Generic;
using UnityEngine;

public class TutorialTaskManager : GameplayTaskManager<TutorialTaskManager.PlayStep>
{
    public const string GAMEPLAY_OBJECT = "Tutorial_Gameplay";

    // ---- Play steps offered to the PlayManager dropdown ------------------------------------------
    public enum PlayStep
    {
        [Tooltip("Welcome text. Next continues.")]
        Welcome,

        [Tooltip("Free movement: look around the room. Next continues. Its text can be set below (empty = the built-in text).")]
        [EditableText]
        FreeRoam,

        [Tooltip("Asks the participant to press Play; Next unlocks once they do.")]
        TryPlay,

        [Tooltip("Question: where does the signal start? The answer is stored and Next waits for one.")]
        SignalSource,

        [Tooltip("Free movement, with a text box in place of the answer buttons. Next unlocks once something is typed; the text is logged. Its prompt can be set below (empty = the built-in prompt).")]
        [EditableText]
        [TextEntry]
        FreeRoamTextEntry,
    }

    private static readonly Dictionary<PlayStep, Question> QUESTIONS = new()
    {
        [PlayStep.SignalSource] = new Question
        {
            text = "Where do the particles start from?",
            options = new[] { "The router", "The TV", "The walls", "Everywhere at once" },
            correct = 0,
        },
    };

    protected override string GameplayObject => GAMEPLAY_OBJECT;

    // Its states for the flow graph (state ids), from the PlayManager in the scene.
    public static List<FlowGraph.State> DescribeStates() => Describe(GAMEPLAY_OBJECT, null);
    protected override IReadOnlyDictionary<PlayStep, Question> Questions => QUESTIONS;

    public TutorialTaskManager(Game game, bool startAtEnd = false) : base(game)
    {
        game.Main.SetReceiverModel(Main.ReceiverModel.Antenna);
        game.Data.SetDemoPaths(full: true, filtered: true);

        LoadSteps(startAtEnd);
    }

    private const string FREE_ROAM_TEXT_ENTRY_TEXT = "Walk around and look at the room.\n\nDescribe what you found in the box below, then press Next.";

    private const string FREE_ROAM_TEXT = "Walk around and look at the room.\n\nPress Next when you are ready.";

    protected override void ShowPlay(PlayStep play, string text)
    {
        switch (play)
        {
            case PlayStep.Welcome:
                ui.QuestionText.text = "Welcome!\n\nThis tutorial shows how a WiFi signal travels through a room.\n\nPress Next to begin.";
                break;

            case PlayStep.FreeRoam:
                ui.QuestionText.text = text ?? FREE_ROAM_TEXT;
                break;

            case PlayStep.FreeRoamTextEntry:
                ui.QuestionText.text = text ?? FREE_ROAM_TEXT_ENTRY_TEXT;
                break;

            case PlayStep.TryPlay:
                ui.QuestionText.text = "Press Play to send the signal.\n\nWatch the particles travel from the router.";
                ui.WaitPlay();   // Next unlocks once Play (or Restart) is pressed
                break;
        }
    }

    protected override List<Step> FallbackSteps() => new()
    {
        PlayStepOf(PlayStep.Welcome),
        PlayStepOf(PlayStep.FreeRoam),
        PlayStepOf(PlayStep.TryPlay),
    };

    // Only seen if the tutorial is the last manager: Lesson1TaskManager normally follows (and writes
    // the trial log when it completes).
    protected override void ShowComplete()
    {
        ui.QuestionText.text = "Tutorial complete! Thank you.\n\nPlease wait for the researcher.";
        TrialLog.Write();
    }
}

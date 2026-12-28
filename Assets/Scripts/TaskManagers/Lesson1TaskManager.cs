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
 *  PhoneOptimization is a multiple-choice task with screens of its own (McqFlow, ported from
 *  Task1Manager's phone_optimization): each option A-D loads its dataset from
 *  Resources/phone_optimization_data/, and the phone is the receiver while it runs. Leaving it
 *  puts the scene above back.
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

        [Tooltip("Multiple choice: which of four spots gives the phone the best signal? Each option (A-D) loads its own dataset from phone_optimization_data/. After Next: an explain-to-the-researcher screen (Next locked 10 s), then the right or wrong explanation; a wrong answer goes back to the question. Its question can be set below (empty = the built-in question).")]
        [EditableText]
        PhoneOptimization,
    }

    // ---- Multiple-choice tasks (McqFlow) ---------------------------------------------------------
    // Answer key: B, as phone_optimization_data/metrics/summary.json's 'correct' field says - though
    // its measurements put D strongest (-34.3 dBm; B -43.6, A -52.5, C -53.0).
    // The explanation texts are placeholders.
    private static readonly McqTask PHONE_OPTIMIZATION = new McqTask
    {
        name = "phone_optimization",
        prompt = "You're using your phone. Which one of these locations will give you the best signal strength?",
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

    private const string FREE_ROAM_TEXT = "Walk around and look at the room.\n\nPress Next when you are ready.";
    private const string FREE_ROAM_TEXT_ENTRY_TEXT = "Walk around and look at the room.\n\nDescribe what you found in the box below, then press Next.";

    protected override string GameplayObject => GAMEPLAY_OBJECT;

    public Lesson1TaskManager(Game game, bool startAtEnd = false) : base(game)
    {
        game.Main.SetReceiverModel(Main.ReceiverModel.Antenna);
        game.Data.SetDemoPaths(full: true, filtered: true);

        LoadSteps(startAtEnd);
    }

    // The receiver the lesson's other steps expect, put back when a multiple-choice step is left.
    // Set before the reload: the base class reloads the next step's data (or the demo) right after.
    private void RestoreScene() => game.Main.SetReceiverModel(Main.ReceiverModel.Antenna);

    protected override IPlayFlow PlayFlowFor(PlayStep play, string text)
    {
        switch (play)
        {
            case PlayStep.PhoneOptimization:
                return new McqFlow(game, PHONE_OPTIMIZATION, nameof(Lesson1TaskManager), text, RestoreScene);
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

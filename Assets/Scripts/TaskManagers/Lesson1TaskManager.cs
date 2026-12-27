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
 *  Adding a Play step: add a member to PlayStep (a [Tooltip] becomes its description in the
 *  Inspector), then either give it a Question in Questions or a case in ShowPlay.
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
    }

    private const string FREE_ROAM_TEXT = "Walk around and look at the room.\n\nPress Next when you are ready.";
    private const string FREE_ROAM_TEXT_ENTRY_TEXT = "Walk around and look at the room.\n\nDescribe what you found in the box below, then press Next.";

    protected override string GameplayObject => GAMEPLAY_OBJECT;

    public Lesson1TaskManager(Game game, bool startAtEnd = false) : base(game)
    {
        game.Main.SetReceiverModel(Main.ReceiverModel.Antenna);
        game.Data.SetDemoPaths(full: true, filtered: true);

        LoadSteps(startAtEnd);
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

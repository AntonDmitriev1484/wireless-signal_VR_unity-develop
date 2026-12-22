/*
 *  HighlightTestTaskManager: plays a HighlightCutscene one step per Next. First in the
 *  design-study chain.
 *
 *  The steps come from the scene: the HighlightCutscene on the GameObject named CUTSCENE_OBJECT
 *  ("HighlightTestCutscene"). Each step can move the view to a CinemachineCamera, aim it at a
 *  focus (e.g. a CameraCue), and spotlight objects; the order of the Steps list is the order they
 *  play in. See HighlightCutscene for the fields.
 *
 *  Without that object in the scene it falls back to the built-in demo:
 *    1  no highlight
 *    2  transmitter highlighted               "This is a transmitter"
 *    3  transmitter and receiver highlighted  "This is a receiver"
 *
 *  Next past the last step plays the cutscene's outro (highlight fades, camera returns) while the
 *  next manager starts.
 */

using UnityEngine;

public class HighlightTestTaskManager : ITaskManager
{
    public const string CUTSCENE_OBJECT = "HighlightTestCutscene";

    private readonly Game game;
    private readonly GameUI ui;
    private readonly HighlightCutscene cutscene;

    private int step;
    private bool begun;

    public bool IsComplete => step >= cutscene.StepCount;

    // startAtEnd: entered with Back from the next manager, so resume on the last step.
    public HighlightTestTaskManager(Game game, bool startAtEnd = false)
    {
        this.game = game;
        ui = game.UI;

        // The demo scene: TV antenna receiver, the demo's full + filtered paths. Loaded here so
        // the Tx / Rx markers exist before the cutscene resolves its targets.
        game.Main.SetReceiverModel(Main.ReceiverModel.Antenna);
        game.Data.SetDemoPaths(full: true, filtered: true);

        GameObject authored = GameObject.Find(CUTSCENE_OBJECT);
        cutscene = authored != null && authored.TryGetComponent(out HighlightCutscene c) && c.StepCount > 0
            ? c
            : BuiltInDemo();

        step = startAtEnd ? cutscene.StepCount - 1 : 0;
    }

    public void OnAnswerSelected(int answerIdx) { }

    public void Advance()
    {
        if (IsComplete) return;
        step++;
        if (IsComplete) cutscene.Finish();
    }

    public void Back()
    {
        if (step > 0) step--;
    }

    public void DoState()
    {
        if (IsComplete) return;

        if (!begun)
        {
            cutscene.Begin(game.PlayerCamera, game.Spotlight, game.Main);
            begun = true;
        }

        ui.QuestionText.text = cutscene.TextFor(step);
        cutscene.ShowStep(step);
    }

    // The original three-step demo, as a cutscene made in code (no camera moves).
    private static HighlightCutscene BuiltInDemo()
    {
        GameObject existing = GameObject.Find("HighlightTestCutscene_BuiltIn");
        HighlightCutscene demo = existing != null
            ? existing.GetComponent<HighlightCutscene>()
            : new GameObject("HighlightTestCutscene_BuiltIn").AddComponent<HighlightCutscene>();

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

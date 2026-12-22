/*
 *  HighlightTestTaskManager: runs a mix of free-gameplay steps and cutscenes. First in the
 *  design-study chain.
 *
 *  The running order comes from the scene: the PlayManager on (or under) the GameObject named
 *  GAMEPLAY_OBJECT ("HighlightTest_Gameplay"). Its steps run in list order:
 *
 *    Play       one of the Play steps below (PlayStep), picked from a dropdown in the PlayManager.
 *               The player moves freely. A question step shows its options on the answer buttons;
 *               the choice is kept in this manager (answers) and Next waits for one.
 *    Cutscene   a cutscene authored in the step itself (same fields as a CutsceneManager), one
 *               of its steps per Next. At load each one becomes a CutsceneManager on a runtime
 *               child of the PlayManager (CUTSCENES_OBJECT). After its last step it plays its
 *               outro (camera returns or stays, highlight fades) while the next step starts.
 *
 *  A cutscene step's behaviors (TaskManagerBehavior, see TaskManagerBehaviors.cs) are applied each time it is shown:
 *  e.g. NextAfterFull locks Next until Full is pressed, PlayFullOnStart starts the animation.
 *
 *  Back steps back through cutscene steps and gameplay steps alike; Back into a cutscene resumes
 *  it on its last step.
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

using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class HighlightTestTaskManager : ITaskManager
{
    public const string GAMEPLAY_OBJECT = "HighlightTest_Gameplay";
    public const string CUTSCENE_OBJECT = "HighlightTestCutscene";
    private const string CUTSCENES_OBJECT = "Cutscenes (runtime)";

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

    private sealed class Question
    {
        public string text;
        public string[] options;   // up to 4, on the answer buttons A-D
        public int correct;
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

    private static readonly char[] LETTERS = { 'A', 'B', 'C', 'D' };

    // A loaded step: a Play step, or a cutscene ready to play.
    private sealed class Step
    {
        public PlayStep play;
        public CutsceneManager cutscene;   // null for a Play step
        public bool IsCutscene => cutscene != null;
    }

    // ---- State -----------------------------------------------------------------------------------
    private readonly Game game;
    private readonly GameUI ui;
    private readonly List<Step> steps;

    private int index;                    // current gameplay step
    private int sub;                      // current step within a cutscene step
    private CutsceneManager playing;      // the cutscene begun and not yet finished

    // The answer chosen for each question step (button index). Kept across Back/Next so a
    // revisited question shows its answer.
    private readonly Dictionary<PlayStep, int> answers = new();

    private readonly Image[] buttonImages = new Image[4];
    private readonly TextMeshProUGUI[] buttonLabels = new TextMeshProUGUI[4];
    private readonly Color[] buttonOrigColors = new Color[4];

    public bool IsComplete => index >= steps.Count;

    // startAtEnd: entered with Back from the next manager, so resume on the last step.
    public HighlightTestTaskManager(Game game, bool startAtEnd = false)
    {
        this.game = game;
        ui = game.UI;

        // The demo scene: TV antenna receiver, the demo's full + filtered paths. Loaded here so
        // the Tx / Rx markers exist before a cutscene resolves its targets.
        game.Main.SetReceiverModel(Main.ReceiverModel.Antenna);
        game.Data.SetDemoPaths(full: true, filtered: true);

        GameObject[] buttons = ui.AnswerButtons;
        for (int i = 0; i < 4 && i < buttons.Length; i++)
        {
            if (buttons[i] == null) continue;
            buttonImages[i] = buttons[i].GetComponent<Image>();
            buttonLabels[i] = buttons[i].GetComponentInChildren<TextMeshProUGUI>(true);
            buttonOrigColors[i] = buttonImages[i] != null ? buttonImages[i].color : Color.white;
        }

        steps = LoadSteps();
        if (startAtEnd)
        {
            index = steps.Count - 1;
            sub = LastSub(steps[index]);
        }
    }

    // ==============================================================================================
    // ITaskManager
    // ==============================================================================================

    public void Advance()
    {
        if (IsComplete) return;
        Step step = steps[index];

        if (step.IsCutscene)
        {
            if (++sub < step.cutscene.StepCount) return;
            step.cutscene.Finish();   // its outro plays on while the next step starts
            playing = null;
        }
        else
        {
            PlayStep play = step.play;
            if (QUESTIONS.ContainsKey(play))
            {
                if (!answers.TryGetValue(play, out int chosen)) return;   // Next waits for an answer
                TrialLog.Answer(nameof(HighlightTestTaskManager), play.ToString(), 0, LETTERS[chosen], true);
            }
        }

        index++;
        sub = 0;
        if (IsComplete) ResetButtons();
    }

    public void Back()
    {
        if (IsComplete) return;
        Step step = steps[index];

        if (step.IsCutscene && sub > 0) { sub--; return; }
        if (index == 0) return;

        if (step.IsCutscene)
        {
            step.cutscene.Abort();
            playing = null;
        }
        index--;
        sub = LastSub(steps[index]);
    }

    public void DoState()
    {
        if (IsComplete) return;
        Step step = steps[index];

        if (step.IsCutscene)
        {
            ResetButtons();
            if (playing != step.cutscene)
            {
                step.cutscene.Begin(game.PlayerCamera, game.Spotlight, game.Main);
                playing = step.cutscene;
            }
            ui.QuestionText.text = step.cutscene.TextFor(sub);
            step.cutscene.ShowStep(sub);
            Hook.Apply(step.cutscene.BehaviorsFor(sub), game);
            return;
        }

        ShowPlay(step.play);
    }

    public void OnAnswerSelected(int answerIdx)
    {
        if (IsComplete || steps[index].IsCutscene) return;

        PlayStep play = steps[index].play;
        if (!QUESTIONS.TryGetValue(play, out Question q) || answerIdx < 0 || answerIdx >= q.options.Length) return;

        answers[play] = answerIdx;
        TrialLog.Answer(nameof(HighlightTestTaskManager), play.ToString(), 0, LETTERS[answerIdx], false);
        ShowSelection(answerIdx);
    }

    // ==============================================================================================
    // Play steps
    // ==============================================================================================

    private void ShowPlay(PlayStep play)
    {
        if (QUESTIONS.TryGetValue(play, out Question q))
        {
            ui.QuestionText.text = q.text + "\n\nChoose an answer, then press Next.";
            ShowButtons(q.options);
            ShowSelection(answers.TryGetValue(play, out int chosen) ? chosen : -1);
            return;
        }

        ResetButtons();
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
        if (answers.Count == 0) return "No answers yet.\n\nPress Next to continue.";

        string text = "Your answers:\n";
        foreach (KeyValuePair<PlayStep, Question> entry in QUESTIONS)
        {
            if (!answers.TryGetValue(entry.Key, out int chosen)) continue;
            Question q = entry.Value;
            text += chosen == q.correct
                ? $"\n{q.options[chosen]}: correct"
                : $"\n{q.options[chosen]}: the answer is {q.options[q.correct]}";
        }
        return text + "\n\nPress Next to continue.";
    }

    // ==============================================================================================
    // Steps from the scene
    // ==============================================================================================

    private static List<Step> LoadSteps()
    {
        List<Step> loaded = new();

        GameObject root = GameObject.Find(GAMEPLAY_OBJECT);
        PlayManager manager = root != null ? root.GetComponentInChildren<PlayManager>() : null;
        if (manager != null)
        {
            Transform holder = NewCutsceneHolder(manager.transform);
            for (int i = 0; i < manager.steps.Count; i++)
            {
                Step step = Load(manager.steps[i], i, holder);
                if (step != null) loaded.Add(step);
                else Debug.LogWarning($"{GAMEPLAY_OBJECT}: skipping step {i} '{manager.steps[i]}' (nothing to play).");
            }
        }
        else if (root != null)
        {
            Debug.LogWarning($"{GAMEPLAY_OBJECT} has no PlayManager under it.");
        }

        if (loaded.Count == 0)
        {
            GameObject authored = GameObject.Find(CUTSCENE_OBJECT);
            CutsceneManager cutscene = authored != null && authored.TryGetComponent(out CutsceneManager c) && c.StepCount > 0
                ? c
                : BuiltInDemo();
            loaded.Add(new Step { cutscene = cutscene });
        }
        return loaded;
    }

    private static Step Load(GameplayStep authored, int index, Transform holder)
    {
        if (authored.kind == GameplayStepKind.Play)
            return Enum.TryParse(authored.play, out PlayStep play) ? new Step { play = play } : null;

        if (authored.cutsceneSteps.Count == 0) return null;

        CutsceneManager cutscene = new GameObject($"Cutscene (step {index})").AddComponent<CutsceneManager>();
        cutscene.transform.SetParent(holder, false);
        cutscene.steps = authored.cutsceneSteps;   // shared, not copied
        cutscene.onFinish = authored.onFinish;
        cutscene.finishTransition = authored.finishTransition;
        return new Step { cutscene = cutscene };
    }

    // A fresh parent for this manager's runtime cutscenes. One left by an earlier visit (Back from
    // the next manager builds a new HighlightTestTaskManager) is destroyed, which also stops a
    // cutscene of it still playing its outro.
    private static Transform NewCutsceneHolder(Transform parent)
    {
        Transform old = parent.Find(CUTSCENES_OBJECT);
        if (old != null) UnityEngine.Object.Destroy(old.gameObject);

        Transform holder = new GameObject(CUTSCENES_OBJECT).transform;
        holder.SetParent(parent, false);
        return holder;
    }

    private static int LastSub(Step step) => step.IsCutscene ? step.cutscene.StepCount - 1 : 0;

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

    // ==============================================================================================
    // Answer buttons
    // ==============================================================================================

    private void ShowButtons(string[] labels)
    {
        GameObject[] objs = ui.AnswerButtons;
        for (int i = 0; i < 4 && i < objs.Length; i++)
        {
            if (objs[i] == null) continue;
            objs[i].SetActive(i < labels.Length);
            if (i < labels.Length && buttonLabels[i] != null) buttonLabels[i].text = labels[i];
        }
    }

    private static readonly Color SELECTED = new(1f, 0.85f, 0.2f);

    // The chosen button tinted, the rest in their original colour (-1: none chosen).
    private void ShowSelection(int chosen)
    {
        for (int i = 0; i < 4; i++)
            if (buttonImages[i] != null) buttonImages[i].color = i == chosen ? SELECTED : buttonOrigColors[i];
    }

    private void ResetButtons()
    {
        ShowSelection(-1);
        ui.HideAnswerButtons();
    }
}

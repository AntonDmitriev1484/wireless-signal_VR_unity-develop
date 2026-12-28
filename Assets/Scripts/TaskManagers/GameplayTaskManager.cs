/*
 *  GameplayTaskManager<TPlay>: the shared base of task managers that run a PlayManager - a list
 *  of free-gameplay steps and cutscenes authored in the scene (HighlightTestTaskManager,
 *  TutorialTaskManager). Not a task manager on its own (abstract).
 *
 *  A subclass:
 *    - declares a nested `public enum PlayStep` and derives from GameplayTaskManager<PlayStep>.
 *      The enum is what the PlayManager's dropdown offers (a [Tooltip] on a member is shown as
 *      its description);
 *    - names the GameObject its PlayManager is on (GameplayObject);
 *    - gives its question steps in Questions and draws its other Play steps in ShowPlay. A
 *      PlayStep member marked [EditableText] gets a Text field in the PlayManager; what the step
 *      was given there is passed to ShowPlay (null when left empty);
 *    - sets up its scene in its constructor, then calls LoadSteps(startAtEnd).
 *
 *  Running the steps (list order, one Next each):
 *    Play       the player moves freely. A question step shows its options on the answer
 *               buttons; the choice is kept (Answers), logged to TrialLog, and Next waits for one.
 *               A step whose PlayStep member is marked [TextEntry] shows a text box instead; what
 *               is typed is kept per step (Back and Next keep it), Next waits until it is not
 *               blank, and it is logged with TrialLog.TextAnswer when Next is pressed.
 *    Cutscene   the step's own cutscene, built into a CutsceneManager at load (on a runtime child
 *               of the PlayManager). One of its steps per Next; each cutscene step's behaviors
 *               (TaskManagerBehaviors.cs) are applied when it is shown. After its last step its
 *               outro plays (camera returns or stays, highlight fades) while the next step starts.
 *    Flow       a Play step the subclass gives an IPlayFlow (PlayFlowFor): a step with screens of
 *               its own, e.g. a multiple-choice task (McqFlow). Next and Back go to the flow
 *               first; the step ends when the flow says it is done, or when Back is pressed on
 *               its first screen.
 *  Data       a step's Data (a Resources prefix) is loaded as the demo data before it starts
 *               (UseData), and kept by the steps after it. Back reloads what the step returned to
 *               had. A flow step loads its own data; after it, the data is applied again.
 *  Back steps back through all of them; Back into a cutscene resumes it on its last step, and
 *  Back into a flow enters it at its end.
 */

using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// A Play step with screens of its own. The manager enters it when the step is shown and leaves it
// when the step is left, in either direction.
public interface IPlayFlow
{
    // atEnd: entered with Back from the step after it, so start on the last screen.
    void Enter(bool atEnd);
    // Next. True when the flow is done and the next step should start; false when it moved to
    // another of its screens, or Next is not allowed yet.
    bool Next();
    // Back. True when it moved to an earlier screen; false on its first screen (the manager then
    // steps back to the previous step).
    bool Back();
    // Draw the current screen (panel text, answer buttons, ...).
    void Show();
    void OnAnswerSelected(int answerIdx);
    // Undo what it set up (spawned objects, datasets, buttons).
    void Exit();

    // Its screens for the flow graph: how many, and which is showing (as in its FlowScreen list).
    int ScreenCount { get; }
    int ScreenIndex { get; }
}

public abstract class GameplayTaskManager<TPlay> : ITaskManager where TPlay : struct, Enum
{
    protected sealed class Question
    {
        public string text;
        public string[] options;   // up to 4, on the answer buttons A-D
        public int correct;
    }

    // A loaded step: a Play step, or a cutscene ready to play.
    protected sealed class Step
    {
        public TPlay play;
        public string text;                // Play: the Text set in the PlayManager, or null
        public CutsceneManager cutscene;   // null for a Play step
        public IPlayFlow flow;             // a Play step with screens of its own (PlayFlowFor), or null
        public string data;                // Resources prefix to load before the step, or null
        public bool IsCutscene => cutscene != null;
    }

    private const string CUTSCENES_OBJECT = "Cutscenes (runtime)";
    private static readonly char[] LETTERS = { 'A', 'B', 'C', 'D' };
    private static readonly Color SELECTED = Color.white;   // opaque: brighter than the others. Yellow means "press to continue" (GameUI)
    private static readonly Dictionary<TPlay, Question> NO_QUESTIONS = new();

    // The PlayStep members marked [TextEntry].
    private static readonly HashSet<TPlay> TEXT_ENTRY_STEPS = FindTextEntrySteps();

    private static HashSet<TPlay> FindTextEntrySteps()
    {
        HashSet<TPlay> found = new();
        foreach (TPlay play in Enum.GetValues(typeof(TPlay)))
        {
            FieldInfo field = typeof(TPlay).GetField(play.ToString(), BindingFlags.Public | BindingFlags.Static);
            if (field != null && field.IsDefined(typeof(TextEntryAttribute))) found.Add(play);
        }
        return found;
    }

    // ---- What a subclass provides ----------------------------------------------------------------

    // The GameObject the PlayManager is on (or under).
    protected abstract string GameplayObject { get; }

    // The Play steps that are multiple-choice questions.
    protected virtual IReadOnlyDictionary<TPlay, Question> Questions => NO_QUESTIONS;

    // A Play step that is not a question: set the panel text and whatever else it needs.
    // text: the step's Text from the PlayManager, or null when none was given.
    protected virtual void ShowPlay(TPlay play, string text) => ui.QuestionText.text = text ?? "";

    // A Play step with screens of its own (e.g. a multiple-choice task), or null. Called once per
    // loaded step, so two steps of the same PlayStep get separate flows. text: as for ShowPlay.
    protected virtual IPlayFlow PlayFlowFor(TPlay play, string text) => null;

    // Load a step's data: Resources/<prefix>_filtered/_full/_heatmap as the demo set; null puts back
    // the manager's own data (the Inspector's demo files).
    protected virtual void UseData(string prefix) => game.Data.UseDemoFileSet(prefix);

    // Called as each step is shown, with the Data in force there (null: none set, or a flow step,
    // which loads its own). For scene objects that go with a dataset; called every time, so
    // compare with what is already shown.
    protected virtual void ShowSceneFor(string data) { }

    // The steps to run when the scene has no PlayManager (or none of its steps is playable).
    protected virtual List<Step> FallbackSteps() => new();

    // Shown once every step is done (the next manager, if any, takes over from here).
    protected virtual void ShowComplete() { }

    // ---- State -----------------------------------------------------------------------------------
    protected readonly Game game;
    protected readonly GameUI ui;
    private List<Step> steps = new();

    private int index;                    // current gameplay step
    private int sub;                      // current step within a cutscene step
    private CutsceneManager playing;      // the cutscene begun and not yet finished
    private IPlayFlow entered;            // the flow entered and not yet left
    private bool enterAtEnd;              // the next flow entered starts on its last screen (Back)

    // The data prefix last loaded by UseData ("" = the manager's own); null = unknown (a flow
    // loaded its own), so the next step applies its data again.
    private string appliedData = "";

    // The answer chosen for each question step (button index). Kept across Back/Next so a
    // revisited question shows its answer.
    private readonly Dictionary<TPlay, int> answers = new();
    protected IReadOnlyDictionary<TPlay, int> Answers => answers;

    // What was typed into each text-entry step, by step index.
    private readonly Dictionary<int, string> typed = new();

    private readonly Image[] buttonImages = new Image[4];
    private readonly TextMeshProUGUI[] buttonLabels = new TextMeshProUGUI[4];
    private readonly Color[] buttonOrigColors = new Color[4];

    public bool IsComplete => index >= steps.Count;

    private string TaskName => GetType().Name;

    protected GameplayTaskManager(Game game)
    {
        this.game = game;
        ui = game.UI;

        GameObject[] buttons = ui.AnswerButtons;
        for (int i = 0; i < 4 && i < buttons.Length; i++)
        {
            if (buttons[i] == null) continue;
            buttonImages[i] = buttons[i].GetComponent<Image>();
            buttonLabels[i] = buttons[i].GetComponentInChildren<TextMeshProUGUI>(true);
            buttonOrigColors[i] = buttonImages[i] != null ? buttonImages[i].color : Color.white;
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
        else if (step.flow != null)
        {
            if (!step.flow.Next()) return;
            LeaveFlow();
        }
        else if (Questions.ContainsKey(step.play))
        {
            if (!answers.TryGetValue(step.play, out int chosen)) return;   // Next waits for an answer
            TrialLog.Answer(TaskName, step.play.ToString(), 0, LETTERS[chosen], true);
        }
        else if (TEXT_ENTRY_STEPS.Contains(step.play))
        {
            if (!typed.TryGetValue(index, out string text) || string.IsNullOrWhiteSpace(text)) return;   // Next waits for text
            TrialLog.TextAnswer(TaskName, step.play.ToString(), index, text.Trim());
        }

        index++;
        sub = 0;
        if (IsComplete)
        {
            ResetButtons();
            ui.HideTextEntry();
        }
    }

    public void Back()
    {
        if (IsComplete) return;
        Step step = steps[index];

        if (step.flow != null && step.flow.Back()) return;
        if (step.IsCutscene && sub > 0) { sub--; return; }
        if (index == 0) return;

        if (step.IsCutscene)
        {
            step.cutscene.Abort();
            playing = null;
        }
        LeaveFlow();
        index--;
        sub = LastSub(steps[index]);
        enterAtEnd = true;
    }

    // Replaced part-way (Design Menu > Jump to): stop its cutscenes and leave its flow.
    public virtual void Leave()
    {
        foreach (Step s in steps)
            if (s.IsCutscene) s.cutscene.Abort();
        playing = null;
        LeaveFlow();
        ResetButtons();
        ui.HideTextEntry();
    }

    private void LeaveFlow()
    {
        if (entered == null) return;
        entered.Exit();
        entered = null;
        appliedData = null;
    }

    // The data in force at step i: the latest Data set at or before it ("" = none).
    private string DataFor(int i)
    {
        for (; i >= 0; i--)
            if (!string.IsNullOrEmpty(steps[i].data)) return steps[i].data;
        return "";
    }

    private void ApplyData()
    {
        string want = DataFor(index);
        if (want == appliedData) return;
        UseData(want == "" ? null : want);
        appliedData = want;
    }

    public void DoState()
    {
        bool atEnd = enterAtEnd;
        enterAtEnd = false;

        if (IsComplete)
        {
            ResetButtons();
            ui.HideTextEntry();
            ShowComplete();
            return;
        }
        Step step = steps[index];

        bool textEntry = !step.IsCutscene && TEXT_ENTRY_STEPS.Contains(step.play);
        if (!textEntry) ui.HideTextEntry();

        if (step.flow == null) ApplyData();   // a flow loads its own
        string inForce = step.flow == null ? DataFor(index) : "";
        ShowSceneFor(inForce == "" ? null : inForce);

        if (step.flow != null)
        {
            if (entered != step.flow)
            {
                LeaveFlow();
                step.flow.Enter(atEnd);
                entered = step.flow;
            }
            step.flow.Show();
            return;
        }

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

        if (Questions.TryGetValue(step.play, out Question q))
        {
            ui.QuestionText.text = q.text + "\n\nChoose an answer, then press Next.";
            ShowButtons(q.options);
            ShowSelection(answers.TryGetValue(step.play, out int chosen) ? chosen : -1);
            return;
        }

        ResetButtons();
        ShowPlay(step.play, step.text);

        if (textEntry)
        {
            int stepIndex = index;
            ui.ShowTextEntry(typed.TryGetValue(stepIndex, out string text) ? text : null,
                value => typed[stepIndex] = value);
        }
    }

    public void OnAnswerSelected(int answerIdx)
    {
        if (IsComplete || steps[index].IsCutscene) return;
        if (steps[index].flow != null) { steps[index].flow.OnAnswerSelected(answerIdx); return; }

        TPlay play = steps[index].play;
        if (!Questions.TryGetValue(play, out Question q) || answerIdx < 0 || answerIdx >= q.options.Length) return;

        answers[play] = answerIdx;
        TrialLog.Answer(TaskName, play.ToString(), 0, LETTERS[answerIdx], false);
        ShowSelection(answerIdx);
    }

    // ==============================================================================================
    // Loading the steps
    // ==============================================================================================

    // Call at the end of the subclass constructor, once the scene is set up (a cutscene resolves
    // its runtime targets, e.g. the Tx / Rx markers, when it begins).
    // startAtEnd: entered with Back from the next manager, so resume on the last step.
    protected void LoadSteps(bool startAtEnd)
    {
        steps = new List<Step>();

        GameObject root = GameObject.Find(GameplayObject);
        PlayManager manager = root != null ? root.GetComponentInChildren<PlayManager>() : null;
        if (manager != null)
        {
            if (manager.taskManager != TaskName)
                Debug.LogWarning($"{GameplayObject}: its PlayManager offers {manager.taskManager}'s Play steps, but {TaskName} runs it.");

            Transform holder = NewCutsceneHolder(manager.transform);
            for (int i = 0; i < manager.steps.Count; i++)
            {
                Step step = Load(manager.steps[i], i, holder);
                if (step != null && !step.IsCutscene) step.flow = PlayFlowFor(step.play, step.text);
                if (step != null) steps.Add(step);
                else Debug.LogWarning($"{GameplayObject}: skipping step {i} '{manager.steps[i]}' (nothing to play).");
            }
        }
        else if (root != null)
        {
            Debug.LogWarning($"{GameplayObject} has no PlayManager under it.");
        }

        if (steps.Count == 0) steps = FallbackSteps();

        if (startAtEnd && steps.Count > 0)
        {
            index = steps.Count - 1;
            sub = LastSub(steps[index]);
            enterAtEnd = true;
        }
    }

    protected static Step PlayStepOf(TPlay play) => new Step { play = play };
    protected static Step CutsceneStepOf(CutsceneManager cutscene) => new Step { cutscene = cutscene };

    private static Step Load(GameplayStep authored, int index, Transform holder)
    {
        if (authored.kind == GameplayStepKind.Play)
        {
            if (!Enum.TryParse(authored.play, out TPlay play)) return null;
            Step step = PlayStepOf(play);
            step.text = string.IsNullOrWhiteSpace(authored.text) ? null : authored.text;
            step.data = DataOf(authored);
            return step;
        }

        if (authored.cutsceneSteps.Count == 0) return null;

        CutsceneManager cutscene = new GameObject($"Cutscene (step {index})").AddComponent<CutsceneManager>();
        cutscene.transform.SetParent(holder, false);
        cutscene.steps = authored.cutsceneSteps;   // shared, not copied
        cutscene.onFinish = authored.onFinish;
        cutscene.finishTransition = authored.finishTransition;
        Step cut = CutsceneStepOf(cutscene);
        cut.data = DataOf(authored);
        return cut;
    }

    private static string DataOf(GameplayStep authored) =>
        string.IsNullOrWhiteSpace(authored.data) ? null : authored.data.Trim();

    // A fresh parent for this manager's runtime cutscenes. One left by an earlier visit (Back from
    // the next manager builds a new manager) is destroyed, which also stops a cutscene of it still
    // playing its outro.
    private static Transform NewCutsceneHolder(Transform parent)
    {
        Transform old = parent.Find(CUTSCENES_OBJECT);
        if (old != null) UnityEngine.Object.Destroy(old.gameObject);

        Transform holder = new GameObject(CUTSCENES_OBJECT).transform;
        holder.SetParent(parent, false);
        return holder;
    }

    // ==============================================================================================
    // Flow graph (state ids)
    // ==============================================================================================

    // One state per Play step, per cutscene step and per flow screen, in step order.
    private static int StateCount(Step s) =>
        s.IsCutscene ? s.cutscene.StepCount : s.flow != null ? s.flow.ScreenCount : 1;

    public int CurrentState
    {
        get
        {
            int n = 0;
            for (int i = 0; i < index && i < steps.Count; i++) n += StateCount(steps[i]);
            if (IsComplete) return n;
            Step step = steps[index];
            return n + (step.IsCutscene ? sub : step.flow != null ? step.flow.ScreenIndex : 0);
        }
    }

    // The states LoadSteps would give for the PlayManager on gameplayObject, without building
    // anything (also works in edit mode). flowScreens: a Play step's flow screens - the same flow
    // PlayFlowFor returns for it - or null for an ordinary Play step.
    protected static List<FlowGraph.State> Describe(string gameplayObject, Func<TPlay, FlowGraph.FlowScreen[]> flowScreens)
    {
        List<FlowGraph.State> states = new();
        GameObject root = GameObject.Find(gameplayObject);
        PlayManager manager = root != null ? root.GetComponentInChildren<PlayManager>() : null;

        if (manager != null)
        {
            for (int i = 0; i < manager.steps.Count; i++)
            {
                GameplayStep a = manager.steps[i];
                string data = string.IsNullOrWhiteSpace(a.data) ? "" : $" {{data: {a.data.Trim()}}}";

                if (a.kind == GameplayStepKind.Play)
                {
                    if (!Enum.TryParse(a.play, out TPlay play)) continue;   // skipped, as in LoadSteps
                    FlowGraph.FlowScreen[] screens = flowScreens?.Invoke(play);
                    if (screens == null)
                    {
                        states.Add(new FlowGraph.State($"[{i}] {play}{data}{Quote(a.text)}"));
                        continue;
                    }
                    int start = states.Count;
                    foreach (FlowGraph.FlowScreen s in screens)
                    {
                        int[] next = new int[s.next.Length];
                        for (int k = 0; k < next.Length; k++)
                            next[k] = s.next[k] == FlowGraph.FlowScreen.LEAVE ? start + screens.Length : start + s.next[k];
                        states.Add(new FlowGraph.State($"[{i}] {play}: {s.name}{data}", next));
                    }
                }
                else
                {
                    int n = a.cutsceneSteps.Count;
                    for (int k = 0; k < n; k++)
                        states.Add(new FlowGraph.State($"[{i}] Cutscene {k + 1}/{n}{(k == 0 ? data : "")}{Quote(a.cutsceneSteps[k].text)}"));
                }
            }
        }

        if (states.Count == 0) states.Add(new FlowGraph.State("(no PlayManager steps: the built-in fallback)"));
        return states;
    }

    private static string Quote(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        string t = text.Replace('\n', ' ').Trim();
        return t.Length > 70 ? $"  \"{t.Substring(0, 67)}...\"" : $"  \"{t}\"";
    }

    private static int LastSub(Step step) => step.IsCutscene ? step.cutscene.StepCount - 1 : 0;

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

    // The chosen button bright white, the rest in their original colour (-1: none chosen).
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

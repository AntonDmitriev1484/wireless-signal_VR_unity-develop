/*
 *  McqTask + McqFlow: a multiple-choice task run as one Play step of a GameplayTaskManager
 *  (Lesson1TaskManager's PhoneOptimization). Not a task manager on its own: the manager returns
 *  an McqFlow from PlayFlowFor.
 *
 *  The flow of Task1Manager's MCQs, without its sets: one answer key, and every option is a
 *  dataset of its own in one folder of Assets/Resources.
 *
 *      Question -> Explain (Next locked EXPLAIN_SECONDS) -> Correct -> (step done)
 *                                                       -> Wrong   -> Question again
 *
 *  The question starts on a wrong option (A, or B when A is right), so there is something to look
 *  at without giving the answer away. Choosing an option loads its dataset and is logged
 *  (TrialLog.Answer, submitted false); Next logs the committed answer (submitted true). Back
 *  steps back through the screens, and leaves the step from the question.
 *
 *  Each option's dataset is loaded as the demo set (DataLoader.UseDemoFiles), so the Full, Paths
 *  and Map buttons work as everywhere else. Leaving the step calls the manager's restoreScene.
 */

using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// One multiple-choice task: the text, the answer key and where its datasets are.
public sealed class McqTask
{
    public string name;                 // logged as the step name in TrialLog
    public string prompt;               // the question (the PlayManager step's Text overrides it)
    public char correct;                // 'A'..'D'
    public string correctText;
    public Dictionary<char, string> wrongText = new();   // per wrong option

    // Option X's files: Resources/<dataFolder>/<filePrefix>_{filtered,full,heatmap}_case_X.csv
    public string dataFolder;
    public string filePrefix;

    public Main.ReceiverModel receiver = Main.ReceiverModel.Antenna;

    // The receiver (Rx_Number) the options move, or -1 when they don't. Where it stands in each
    // option is marked with a letter badge, and it is ringed in the option on screen.
    public int optionRx = -1;

    public string Filtered(char option) => $"{dataFolder}/{filePrefix}_filtered_case_{option}";
    public string Full(char option) => $"{dataFolder}/{filePrefix}_full_case_{option}";
    public string Heatmap(char option) => $"{dataFolder}/{filePrefix}_heatmap_case_{option}";
}

public sealed class McqFlow : IPlayFlow
{
    private enum Screen { Question, Explain, Correct, Wrong }

    private static readonly char[] LETTERS = { 'A', 'B', 'C', 'D' };

    // How long the "explain your answer" screen keeps Next locked.
    private const float EXPLAIN_SECONDS = 10f;

    private const string EXPLAIN_TEXT = "Explain to the researcher why you chose your answer.";
    private const string WRONG_FALLBACK = "Not quite. Look at the paths and the heatmap and try another option.";

    private readonly Game game;
    private readonly McqTask task;
    private readonly string logTask;
    private readonly string prompt;
    private readonly Action restoreScene;

    private Screen screen;
    private int selected = -1;          // 0..3
    private bool answerWasCorrect;      // decided at Next on the question, shown a screen later
    private int loaded = -1;            // option whose dataset is loaded, -1 none

    // Screens visited, most recent last; Back pops them. Empty: on the first screen.
    private struct Snapshot { public Screen screen; public int selected; public bool answerWasCorrect; }
    private readonly List<Snapshot> history = new();

    private readonly GameObject[] badges = new GameObject[4];
    private readonly Image[] buttonImages = new Image[4];
    private readonly TextMeshProUGUI[] buttonLabels = new TextMeshProUGUI[4];
    private readonly Color[] buttonOrigColors = new Color[4];

    // logTask: the task name TrialLog records. prompt: overrides task.prompt when not null.
    // restoreScene: puts the manager's scene back (receiver, data) when the step is left.
    public McqFlow(Game game, McqTask task, string logTask, string prompt, Action restoreScene)
    {
        this.game = game;
        this.task = task;
        this.logTask = logTask;
        this.prompt = prompt ?? task.prompt;
        this.restoreScene = restoreScene;

        GameObject[] objs = game.UI.AnswerButtons;
        for (int i = 0; i < 4 && i < objs.Length; i++)
        {
            if (objs[i] == null) continue;
            buttonImages[i] = objs[i].GetComponent<Image>();
            buttonLabels[i] = objs[i].GetComponentInChildren<TextMeshProUGUI>(true);
            buttonOrigColors[i] = buttonImages[i] != null ? buttonImages[i].color : Color.white;
        }

        ValidateDatasets();
    }

    private int CorrectIndex => Array.IndexOf(LETTERS, task.correct);

    // A wrong option to start on.
    private int PreviewIndex => task.correct == 'A' ? 1 : 0;

    // ==============================================================================================
    // IPlayFlow
    // ==============================================================================================

    public void Enter(bool atEnd)
    {
        history.Clear();
        loaded = -1;

        if (atEnd)
        {
            // Back from the next step: on the correct answer's explanation, with the question and
            // the explain screen behind it.
            int c = CorrectIndex;
            history.Add(new Snapshot { screen = Screen.Question, selected = c });
            history.Add(new Snapshot { screen = Screen.Explain, selected = c, answerWasCorrect = true });
            screen = Screen.Correct;
            selected = c;
            answerWasCorrect = true;
        }
        else
        {
            screen = Screen.Question;
            selected = PreviewIndex;
            answerWasCorrect = false;
        }

        Load(selected);
        SpawnBadges();
    }

    public bool Next()
    {
        switch (screen)
        {
            case Screen.Question:
                if (selected < 0) return false;
                TrialLog.Answer(logTask, task.name, 0, LETTERS[selected], true);
                Push();
                answerWasCorrect = LETTERS[selected] == task.correct;
                screen = Screen.Explain;
                return false;

            case Screen.Explain:
                Push();
                screen = answerWasCorrect ? Screen.Correct : Screen.Wrong;
                return false;

            case Screen.Wrong:
                // Retry. The rejected option stays selected: it is the dataset on screen.
                Push();
                screen = Screen.Question;
                return false;

            default:   // Correct
                return true;
        }
    }

    public bool Back()
    {
        if (history.Count == 0) return false;

        Snapshot s = history[history.Count - 1];
        history.RemoveAt(history.Count - 1);
        screen = s.screen;
        selected = s.selected;
        answerWasCorrect = s.answerWasCorrect;
        Load(selected);
        return true;
    }

    public void Show()
    {
        GameUI ui = game.UI;
        switch (screen)
        {
            case Screen.Question:
                ui.QuestionText.text = prompt;
                ShowButtons(true);
                break;

            case Screen.Explain:
                // Asked before the answer is revealed, so what they say is their own reasoning.
                ui.QuestionText.text = EXPLAIN_TEXT;
                ShowButtons(false);
                ui.WaitTimer(EXPLAIN_SECONDS);
                break;

            case Screen.Correct:
                ui.QuestionText.text = task.correctText;
                ShowButtons(false);
                break;

            case Screen.Wrong:
                ui.QuestionText.text = task.wrongText.TryGetValue(LETTERS[selected], out string text) ? text : WRONG_FALLBACK;
                ShowButtons(false);
                break;
        }
        RingReceiver();
    }

    public void OnAnswerSelected(int answerIdx)
    {
        if (screen != Screen.Question || answerIdx < 0 || answerIdx > 3) return;

        selected = answerIdx;

        // Logged at the press: choosing an option previews its dataset, so this records what was looked at.
        TrialLog.Answer(logTask, task.name, 0, LETTERS[answerIdx], false);

        Load(answerIdx);
        ColourButtons();
        RingReceiver();
    }

    public void Exit()
    {
        ClearBadges();
        game.Highlighter?.ClearAllHighlights();

        for (int i = 0; i < 4; i++)
            if (buttonImages[i] != null) buttonImages[i].color = buttonOrigColors[i];
        game.UI.HideAnswerButtons();

        history.Clear();
        loaded = -1;
        restoreScene?.Invoke();
    }

    // ==============================================================================================
    // Helpers
    // ==============================================================================================

    private void Push() => history.Add(new Snapshot { screen = screen, selected = selected, answerWasCorrect = answerWasCorrect });

    private void Load(int option)
    {
        if (option < 0 || option == loaded) return;

        // Rings key on the Rx markers, which the load destroys and respawns.
        game.Highlighter?.ClearAllHighlights();

        char o = LETTERS[option];
        game.Main.SetReceiverModel(task.receiver);   // before the load: the markers are built during it
        game.Data.UseDemoFiles(task.Filtered(o), task.Full(o), task.Heatmap(o));
        loaded = option;
    }

    private void RingReceiver()
    {
        if (task.optionRx < 0) return;
        ObjectHighlighter h = game.Highlighter;
        if (h == null) return;

        h.ClearAllHighlights();
        GameObject rx = game.Main.RxMarkerFor(task.optionRx);
        if (rx != null) h.SetHighlighted(rx, true, Color.black);
    }

    // A letter badge in the option's colour above where the receiver stands in each option.
    private void SpawnBadges()
    {
        ClearBadges();
        if (task.optionRx < 0) return;

        Material[] mats = game.OptionMaterials;
        for (int i = 0; i < 4; i++)
        {
            string file = task.Filtered(LETTERS[i]);
            if (!DataLoader.TryReadRxPosition(file, task.optionRx, out Vector3 pos))
            {
                Debug.LogError($"McqFlow ({task.name}): no Rx {task.optionRx} in {file}");
                continue;
            }
            badges[i] = CandidateMarkers.SpawnBadge(pos, LETTERS[i], CandidateMarkers.OptionColor(mats[i]), mats[i],
                $"Badge_{task.name}_{LETTERS[i]}");
        }
    }

    private void ClearBadges()
    {
        for (int i = 0; i < 4; i++)
        {
            if (badges[i] != null) UnityEngine.Object.Destroy(badges[i]);
            badges[i] = null;
        }
    }

    private void ShowButtons(bool show)
    {
        GameObject[] objs = game.UI.AnswerButtons;
        for (int i = 0; i < 4 && i < objs.Length; i++)
        {
            if (objs[i] == null) continue;
            objs[i].SetActive(show);
            if (show && buttonLabels[i] != null) buttonLabels[i].text = LETTERS[i].ToString();
        }
        if (show) ColourButtons();
    }

    // Each button in its option's colour, matching the badges: the chosen one opaque, the others
    // at the button's original alpha.
    private void ColourButtons()
    {
        Material[] mats = game.OptionMaterials;
        for (int i = 0; i < 4; i++)
        {
            if (buttonImages[i] == null) continue;
            Color c = CandidateMarkers.OptionColor(mats[i]);
            c.a = i == selected ? 1f : buttonOrigColors[i].a;
            buttonImages[i].color = c;
        }
    }

    // Log a missing dataset up front instead of failing mid-session. The heatmaps (~2.4 MB each)
    // are not probed: loading them here would keep them cached.
    private void ValidateDatasets()
    {
        foreach (char o in LETTERS)
            foreach (string file in new[] { task.Filtered(o), task.Full(o) })
            {
                TextAsset ta = Resources.Load<TextAsset>(file);
                if (ta == null) Debug.LogError($"McqFlow ({task.name}): dataset missing in Resources: {file}");
                else Resources.UnloadAsset(ta);
            }
    }
}

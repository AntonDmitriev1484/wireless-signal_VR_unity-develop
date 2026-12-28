/*
 *  McqTask + McqFlow: a multiple-choice task run as one Play step of a GameplayTaskManager
 *  (Lesson1TaskManager's PhoneOptimization, LosCreation, ReflectionCreation). Not a task manager
 *  on its own: the manager returns an McqFlow from PlayFlowFor.
 *
 *  The flow of Task1Manager's MCQs, without its sets: one answer key, and every option is a
 *  dataset of its own in one folder of Assets/Resources.
 *
 *      [Intro] -> Question -> Explain (Next locked EXPLAIN_SECONDS) -> Correct -> [After] -> (done)
 *                                                                  -> Wrong   -> Question again
 *
 *  Intro and After are shown only when the task has their text. The question starts on the
 *  opening option (A, or B when A is right), so there is something to look at without giving the
 *  answer away. Choosing an option loads its dataset and is logged (TrialLog.Answer, submitted
 *  false); Next logs the committed answer (submitted true). Back steps back through the screens,
 *  and leaves the step from the first one.
 *
 *  What each option changes is shown in the room:
 *    - optionRx: the receiver moves - a letter badge where it stands in each option, and a black
 *      ring on it (phone_optimization);
 *    - cabinets: a piece of furniture moves - each option's model (<dataFolder>/unity_models/
 *      case_X_cabinet) in its option's colour, opaque when chosen, with a letter badge above it.
 *      On Correct and After only the correct one stays.
 *  On Correct, showPathsOnCorrect draws the paths as lines and highlightCabinetBounces picks out
 *  in green the paths that bounce off the correct cabinet. After (afterDirectLine) draws the
 *  straight router-to-TV line instead.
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
    public string name;                 // logged as the step name in TrialLog; a step's Data may name it
    public string intro;                // optional screen before the question
    public string prompt;               // the question (the PlayManager step's Text overrides it)
    public char correct;                // 'A'..'D'
    public string correctText;
    public Dictionary<char, string> wrongText = new();   // per wrong option
    public string afterText;            // optional screen after Correct

    // Option X's files: Resources/<dataFolder>/<filePrefix>_{filtered,full,heatmap}_case_X.csv
    public string dataFolder;
    public string filePrefix;

    public Main.ReceiverModel receiver = Main.ReceiverModel.Antenna;

    // The receiver (Rx_Number) the options move, or -1 when they don't. Where it stands in each
    // option is marked with a letter badge, and it is ringed in the option on screen.
    public int optionRx = -1;

    // The options move a cabinet: Resources/<dataFolder>/unity_models/case_X_cabinet.
    public bool cabinets;
    public bool showPathsOnCorrect;         // Correct: draw the paths as lines
    public bool highlightCabinetBounces;    // Correct: green the paths that bounce off the correct cabinet
    public bool afterDirectLine;            // After: the straight router-to-receiver line

    public string Filtered(char option) => $"{dataFolder}/{filePrefix}_filtered_case_{option}";
    public string Full(char option) => $"{dataFolder}/{filePrefix}_full_case_{option}";
    public string Heatmap(char option) => $"{dataFolder}/{filePrefix}_heatmap_case_{option}";
    public string Cabinet(char option) => $"{dataFolder}/unity_models/case_{option}_cabinet";

    // The option the question opens on: a wrong one.
    public char OpeningOption => correct == 'A' ? 'B' : 'A';
}

public sealed class McqFlow : IPlayFlow
{
    private enum Screen { Intro, Question, Explain, Correct, After, Wrong }

    private static readonly char[] LETTERS = { 'A', 'B', 'C', 'D' };

    // How long the "explain your answer" screen keeps Next locked.
    private const float EXPLAIN_SECONDS = 10f;

    private const string EXPLAIN_TEXT = "Explain to the researcher why you chose your answer.";
    private const string WRONG_FALLBACK = "Not quite. Look at the paths and the heatmap and try another option.";

    // How far outside the cabinet's mesh an interaction point may sit and still count as a bounce
    // off it (float error and the OBJ's slightly irregular hull).
    private const float CABINET_HIT_MARGIN = 0.15f;

    private readonly Game game;
    private readonly McqTask task;
    private readonly string logTask;
    private readonly string prompt;
    private readonly Action restoreScene;
    private readonly List<Screen> screens;   // the screens this task has, in order

    private Screen screen;
    private int selected = -1;          // 0..3
    private bool answerWasCorrect;      // decided at Next on the question, shown a screen later
    private int loaded = -1;            // option whose dataset is loaded, -1 none
    private bool shownRays;             // this flow drew the path lines (so it takes them down)

    // Screens visited, most recent last; Back pops them. Empty: on the first screen.
    private struct Snapshot { public Screen screen; public int selected; public bool answerWasCorrect; }
    private readonly List<Snapshot> history = new();

    private readonly GameObject[] cabinets = new GameObject[4];
    private readonly GameObject[] badges = new GameObject[4];
    private Material[] normalMats, activeMats;
    private readonly Image[] buttonImages = new Image[4];
    private readonly TextMeshProUGUI[] buttonLabels = new TextMeshProUGUI[4];
    private readonly Color[] buttonOrigColors = new Color[4];

    // logTask: the task name TrialLog records. prompt: overrides task.prompt when not null.
    // restoreScene: puts the manager's scene back (receiver) when the step is left.
    public McqFlow(Game game, McqTask task, string logTask, string prompt, Action restoreScene)
    {
        this.game = game;
        this.task = task;
        this.logTask = logTask;
        this.prompt = prompt ?? task.prompt;
        this.restoreScene = restoreScene;
        screens = ScreenList(task);

        GameObject[] objs = game.UI.AnswerButtons;
        for (int i = 0; i < 4 && i < objs.Length; i++)
        {
            if (objs[i] == null) continue;
            buttonImages[i] = objs[i].GetComponent<Image>();
            buttonLabels[i] = objs[i].GetComponentInChildren<TextMeshProUGUI>(true);
            buttonOrigColors[i] = buttonImages[i] != null ? buttonImages[i].color : Color.white;
        }

        Material[] src = game.OptionMaterials;
        normalMats = new Material[4];
        activeMats = new Material[4];
        for (int i = 0; i < 4; i++)
        {
            normalMats[i] = src[i];
            activeMats[i] = CandidateMarkers.Tint(src[i], CandidateMarkers.OptionColor(src[i]), 1f);
        }

        ValidateDatasets();
    }

    // ==============================================================================================
    // Screens (also the flow graph's: FlowGraph numbers them in this order)
    // ==============================================================================================

    private static List<Screen> ScreenList(McqTask t)
    {
        List<Screen> list = new();
        if (!string.IsNullOrEmpty(t.intro)) list.Add(Screen.Intro);
        list.Add(Screen.Question);
        list.Add(Screen.Explain);
        list.Add(Screen.Correct);
        if (!string.IsNullOrEmpty(t.afterText)) list.Add(Screen.After);
        list.Add(Screen.Wrong);
        return list;
    }

    // The task's screens for the flow graph, with where Next goes from each.
    public static FlowGraph.FlowScreen[] ScreensFor(McqTask t)
    {
        List<Screen> list = ScreenList(t);
        int I(Screen s) => list.IndexOf(s);
        bool after = list.Contains(Screen.After);

        FlowGraph.FlowScreen[] result = new FlowGraph.FlowScreen[list.Count];
        for (int i = 0; i < list.Count; i++)
        {
            Screen s = list[i];
            result[i] = s switch
            {
                Screen.Intro => new("Intro", I(Screen.Question)),
                Screen.Question => new("Question", I(Screen.Explain)),
                Screen.Explain => new("Explain", I(Screen.Correct), I(Screen.Wrong)),
                Screen.Correct => new("Correct", after ? I(Screen.After) : FlowGraph.FlowScreen.LEAVE),
                Screen.After => new("After", FlowGraph.FlowScreen.LEAVE),
                _ => new("Wrong", I(Screen.Question)),
            };
        }
        return result;
    }

    public int ScreenCount => screens.Count;
    public int ScreenIndex => screens.IndexOf(screen);

    private Screen First => screens[0];
    private bool Has(Screen s) => screens.Contains(s);

    private int CorrectIndex => Array.IndexOf(LETTERS, task.correct);
    private int OpeningIndex => Array.IndexOf(LETTERS, task.OpeningOption);

    // ==============================================================================================
    // IPlayFlow
    // ==============================================================================================

    public void Enter(bool atEnd)
    {
        history.Clear();
        loaded = -1;

        if (atEnd)
        {
            // Back from the next step: on the last screen after a correct answer, with the screens
            // that led there behind it.
            int c = CorrectIndex;
            if (Has(Screen.Intro)) history.Add(new Snapshot { screen = Screen.Intro, selected = c });
            history.Add(new Snapshot { screen = Screen.Question, selected = c });
            history.Add(new Snapshot { screen = Screen.Explain, selected = c, answerWasCorrect = true });
            if (Has(Screen.After)) history.Add(new Snapshot { screen = Screen.Correct, selected = c, answerWasCorrect = true });
            screen = Has(Screen.After) ? Screen.After : Screen.Correct;
            selected = c;
            answerWasCorrect = true;
        }
        else
        {
            screen = First;
            selected = OpeningIndex;
            answerWasCorrect = false;
        }

        Load(selected);
        SpawnMarkers();
    }

    public bool Next()
    {
        switch (screen)
        {
            case Screen.Intro:
                Push();
                screen = Screen.Question;
                return false;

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

            case Screen.Correct:
                if (!Has(Screen.After)) return true;
                Push();
                screen = Screen.After;
                return false;

            default:   // After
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
        ClearPathDecorations();

        bool correctOnly = screen == Screen.Correct || screen == Screen.After;
        ShowCabinets(correctOnly);

        switch (screen)
        {
            case Screen.Intro:
                ui.QuestionText.text = task.intro;
                ShowButtons(false);
                break;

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
                if (task.showPathsOnCorrect || task.highlightCabinetBounces) ShowRays();
                if (task.highlightCabinetBounces) HighlightCabinetBounces();
                break;

            case Screen.After:
                ui.QuestionText.text = task.afterText;
                ShowButtons(false);
                if (task.afterDirectLine) game.Main.ShowDirectLine();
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
        ShowCabinets(false);
        RingReceiver();
    }

    public void Exit()
    {
        ClearPathDecorations();
        ClearMarkers();
        game.Highlighter?.ClearAllHighlights();

        for (int i = 0; i < 4; i++)
            if (buttonImages[i] != null) buttonImages[i].color = buttonOrigColors[i];
        game.UI.HideAnswerButtons();

        history.Clear();
        loaded = -1;
        restoreScene?.Invoke();
    }

    // ==============================================================================================
    // Data and markers
    // ==============================================================================================

    private void Push() => history.Add(new Snapshot { screen = screen, selected = selected, answerWasCorrect = answerWasCorrect });

    // Load one option's dataset as the demo set (receiver model first: the markers are built
    // during the load). Also used by a manager to show a task's room before its step.
    public static void LoadOption(Game game, McqTask task, char option)
    {
        game.Main.SetReceiverModel(task.receiver);
        game.Data.UseDemoFiles(task.Filtered(option), task.Full(option), task.Heatmap(option));
    }

    private void Load(int option)
    {
        if (option < 0 || option == loaded) return;

        // Rings key on the Rx markers, which the load destroys and respawns.
        game.Highlighter?.ClearAllHighlights();

        LoadOption(game, task, LETTERS[option]);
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

    // One option's cabinet model, as imported (no transform: the OBJ is in Unity coordinates), or
    // null (logged). Also used by a manager to show a task's room before its step.
    public static GameObject SpawnCabinet(McqTask task, char option)
    {
        GameObject prefab = Resources.Load<GameObject>(task.Cabinet(option));
        if (prefab == null)
        {
            Debug.LogError($"McqFlow ({task.name}): cabinet model not found: {task.Cabinet(option)}");
            return null;
        }
        GameObject cabinet = UnityEngine.Object.Instantiate(prefab, Vector3.zero, Quaternion.identity);
        cabinet.name = $"Cabinet_{task.name}_{option}";
        return cabinet;
    }

    // Per option: its cabinet (cabinet tasks) and a letter badge, above the cabinet or where the
    // receiver stands.
    private void SpawnMarkers()
    {
        ClearMarkers();
        Material[] mats = game.OptionMaterials;

        for (int i = 0; i < 4; i++)
        {
            char o = LETTERS[i];
            Color color = CandidateMarkers.OptionColor(mats[i]);
            string badgeName = $"Badge_{task.name}_{o}";

            if (task.cabinets)
            {
                cabinets[i] = SpawnCabinet(task, o);
                if (cabinets[i] == null) continue;
                // A separate root, not a child: ApplyMaterial walks the cabinet's children.
                badges[i] = CandidateMarkers.SpawnBadgeAbove(cabinets[i], o, color, mats[i], badgeName);
            }
            else if (task.optionRx >= 0)
            {
                if (!DataLoader.TryReadRxPosition(task.Filtered(o), task.optionRx, out Vector3 pos))
                {
                    Debug.LogError($"McqFlow ({task.name}): no Rx {task.optionRx} in {task.Filtered(o)}");
                    continue;
                }
                badges[i] = CandidateMarkers.SpawnBadge(pos, o, color, mats[i], badgeName);
            }
        }
        ShowCabinets(false);
    }

    // Cabinets in their option's colour, the chosen one opaque. correctOnly: only the correct
    // option's cabinet and badge stay (Correct / After).
    private void ShowCabinets(bool correctOnly)
    {
        if (!task.cabinets) return;
        int c = CorrectIndex;
        for (int i = 0; i < 4; i++)
        {
            bool keep = !correctOnly || i == c;
            if (cabinets[i] != null)
            {
                cabinets[i].SetActive(keep);
                ApplyMaterial(cabinets[i], i == selected ? activeMats[i] : normalMats[i]);
            }
            if (badges[i] != null) badges[i].SetActive(keep);
        }
    }

    private static void ApplyMaterial(GameObject go, Material mat)
    {
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
        {
            Material[] mats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++) mats[i] = mat;
            r.sharedMaterials = mats;
        }
    }

    private void ClearMarkers()
    {
        for (int i = 0; i < 4; i++)
        {
            if (cabinets[i] != null) UnityEngine.Object.Destroy(cabinets[i]);
            if (badges[i] != null) UnityEngine.Object.Destroy(badges[i]);
            cabinets[i] = null;
            badges[i] = null;
        }
    }

    // ==============================================================================================
    // Path lines (Correct / After)
    // ==============================================================================================

    private void ShowRays()
    {
        if (game.Main.RaysShown) return;   // already up: not ours to take down
        game.Main.ShowMainRays();
        shownRays = true;
    }

    private void ClearPathDecorations()
    {
        game.Main.ClearRayHighlights();
        game.Main.ClearDirectLine();
        if (shownRays) game.Main.HideMainRays();
        shownRays = false;
    }

    // Every filtered path with an interaction inside the correct cabinet: the mirror effect. The
    // CSV labels every interaction just "I", so which surface was hit comes from geometry.
    private void HighlightCabinetBounces()
    {
        GameObject cabinet = cabinets[CorrectIndex];
        if (cabinet == null) return;

        Renderer[] renderers = cabinet.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;
        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        bounds.Expand(CABINET_HIT_MARGIN * 2f);   // Expand takes the total growth per axis

        DataLoader data = game.Data;
        game.Main.HighlightRays(path => !data.IsFullPath(path) && BouncesInside(path, bounds));

        if (game.Main.HighlightedRayCount == 0)
            Debug.LogWarning($"McqFlow ({task.name}): no path bounces off the correct cabinet ({task.correct}).");
    }

    // The first and last points are the router and the receiver, so only the ones between count.
    private static bool BouncesInside(RayPathSet_v2 path, Bounds bounds)
    {
        for (int i = 1; i < path.PathPositions.Count - 1; i++)
            if (bounds.Contains(path.PathPositions[i])) return true;
        return false;
    }

    // ==============================================================================================
    // Answer buttons
    // ==============================================================================================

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

    // Log a missing dataset or model up front instead of failing mid-session. The heatmaps
    // (~2.4 MB each) are not probed: loading them here would keep them cached.
    private void ValidateDatasets()
    {
        foreach (char o in LETTERS)
        {
            foreach (string file in new[] { task.Filtered(o), task.Full(o) })
            {
                TextAsset ta = Resources.Load<TextAsset>(file);
                if (ta == null) Debug.LogError($"McqFlow ({task.name}): dataset missing in Resources: {file}");
                else Resources.UnloadAsset(ta);
            }
            if (task.cabinets && Resources.Load<GameObject>(task.Cabinet(o)) == null)
                Debug.LogError($"McqFlow ({task.name}): cabinet model missing in Resources: {task.Cabinet(o)}");
        }
    }
}

/*
 *  GameUI: the participant-facing menus, driven by Game and the task managers.
 *
 *    - QA panel (PanelQA): question text, the four answer buttons, Next and Back; or, in place of
 *      the answer buttons, a white text box (ShowTextEntry) that keeps Next locked until
 *      something has been typed in it.
 *    - Gates: WaitPlay holds the lesson until a button (Play/Restart by default, or e.g. Paths
 *      or Map) is pressed; WaitTimer holds it for a while. Both lock Next and the answer buttons
 *      (never Back); WaitPlay also highlights the awaited button. Set together, the panel opens
 *      once both are done.
 *    - Main menu (PanelMain): the Play/Pause label follows whether anything is animating, and the
 *      Full / Paths / Map buttons turn bright (opaque) white while their visualization is on.
 *
 *  Yellow is kept for one meaning only: this button must be pressed before Next unlocks (a
 *  WaitPlay gate). So the buttons' own hover colour, a pale yellow in the scene, is replaced with
 *  a neutral one at runtime (FindMenuButtons).
 *
 *  The menu buttons are found by the method their onClick calls on Main or Game (FindMenuButtons),
 *  so none of this needs Inspector wiring.
 */

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class GameUI
{
    private readonly Game game;
    private readonly Main main;

    private readonly GameObject qTextObj;
    private readonly GameObject[] answerButtonObjs;

    public GameUI(Game game, Main main, GameObject qTextObj, GameObject[] answerButtonObjs)
    {
        this.game = game;
        this.main = main;
        this.qTextObj = qTextObj;
        this.answerButtonObjs = answerButtonObjs;

        // Play or Restart releases a gate that is waiting on them.
        main.TransportPressed += () => { if (awaitingTransport) EndWaitPlay(); };
    }

    // ---- QA panel ----------------------------------------------------------------------------------

    public TextMeshProUGUI QuestionText => qTextObj.GetComponent<TextMeshProUGUI>();
    public GameObject[] AnswerButtons => answerButtonObjs;

    // Hidden until a task manager shows them.
    public void HideAnswerButtons()
    {
        foreach (GameObject obj in answerButtonObjs)
            if (obj != null) obj.SetActive(false);
    }

    // The answer buttons still carry stale persistent onClick calls (RayPlayPause). Turn those off
    // and route the buttons to onAnswer(index) instead. Must run before FindMenuButtons, which
    // skips disabled listeners.
    public void WireAnswerButtons(UnityAction<int> onAnswer)
    {
        for (int k = 0; k < answerButtonObjs.Length; k++)
        {
            if (answerButtonObjs[k] == null) continue;
            Button button = answerButtonObjs[k].GetComponent<Button>();
            if (button == null) continue;

            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
                button.onClick.SetPersistentListenerState(i, UnityEventCallState.Off);

            int idx = k;   // captured per button
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(() => onAnswer(idx));
        }
    }

    // Wrap each substring in a TextMeshPro colour tag.
    public static string HighlightSubstrings(string text, List<string> substrings, string colorHex = "#00FF00")
    {
        if (string.IsNullOrEmpty(text) || substrings == null) return text;

        foreach (string substring in substrings)
        {
            if (string.IsNullOrEmpty(substring)) continue;
            text = text.Replace(substring, "<color=" + colorHex + ">" + substring + "</color>");
        }
        return text;
    }

    // Same, in the colour the thing is drawn in.
    public static string HighlightSubstrings(string text, List<string> substrings, Color color) =>
        HighlightSubstrings(text, substrings, "#" + ColorUtility.ToHtmlStringRGB(color));

    // ---- Menu buttons --------------------------------------------------------------------------------

    private readonly List<Button> transportButtons = new List<Button>();       // Play/Pause + Restart
    private readonly List<TextMeshProUGUI> playPauseLabels = new List<TextMeshProUGUI>();

    public Button RaysButton { get; private set; }
    public Button HeatmapButton { get; private set; }
    public Button FullButton { get; private set; }
    public Button BackButton { get; private set; }

    public void FindMenuButtons()
    {
        transportButtons.Clear();
        playPauseLabels.Clear();

        foreach (Button button in AllButtons())
        {
            NeutralHover(button);

            for (int i = 0; i < button.onClick.GetPersistentEventCount(); i++)
            {
                if (!IsLiveCallToUs(button, i)) continue;

                switch (button.onClick.GetPersistentMethodName(i))
                {
                    case nameof(Main.RayPlayPause):
                        transportButtons.Add(button);
                        // Every Play/Pause button, not just the first - they must all read the same.
                        TextMeshProUGUI label = button.GetComponentInChildren<TextMeshProUGUI>(true);
                        if (label != null) playPauseLabels.Add(label);
                        break;
                    case nameof(Main.Restart):
                        transportButtons.Add(button);
                        break;
                    case nameof(Main.ToggleRays): RaysButton = button; break;
                    case nameof(Main.ToggleHeatmap): HeatmapButton = button; break;
                    case nameof(Main.ToggleFullHighlight): FullButton = button; break;
                    case nameof(Game.ButtonBack): BackButton = button; break;
                }
            }
        }
    }

    // Gaze / pointer hover: a slight darkening instead of the scene's pale yellow.
    private static readonly Color HOVER_COLOR = new Color(0.85f, 0.85f, 0.85f, 1f);

    private static void NeutralHover(Button button)
    {
        ColorBlock colors = button.colors;
        if (colors.highlightedColor == HOVER_COLOR) return;
        colors.highlightedColor = HOVER_COLOR;
        button.colors = colors;
    }

    private static Button[] AllButtons() =>
        Object.FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None);

    private bool IsLiveCallToUs(Button button, int i)
    {
        if (button.onClick.GetPersistentListenerState(i) == UnityEventCallState.Off) return false;
        Object target = button.onClick.GetPersistentTarget(i);
        return ReferenceEquals(target, main) || ReferenceEquals(target, game);
    }

    // ---- Per frame (called from Game.Update) -------------------------------------------------------

    public void Update()
    {
        RefreshVizButtonHighlights();
        if (highlightingAwaited) ApplyAwaitedHighlight();
        UpdateWaitTimer();
        UpdatePlayPauseLabel();
    }

    // Polled: an animation can also stop on its own when its last particle arrives.
    private void UpdatePlayPauseLabel()
    {
        string wanted = main.IsAnyAnimationPlaying ? "Pause" : "Play";
        foreach (TextMeshProUGUI label in playPauseLabels)
            if (label != null && label.text != wanted) label.text = wanted;
    }

    // Invariant: the button of the selected layer (Main.SelectedVisualization) is opaque white,
    // re-applied every frame; off, they keep their scene colour (white at 0.4 alpha), so "on" reads
    // as the brighter button. Only a button a gate is waiting on right now (yellow) is left to the
    // gate.
    private static readonly Color VIZ_ACTIVE_COLOR = new Color(1f, 1f, 1f, 1f);
    private readonly Dictionary<Button, Color> vizButtonBaseColors = new Dictionary<Button, Color>();

    private void RefreshVizButtonHighlights()
    {
        SetVizButtonHighlight(FullButton, main.FullOpaque);
        SetVizButtonHighlight(RaysButton, main.RaysOpaque);
        SetVizButtonHighlight(HeatmapButton, main.HeatmapOpaque);
    }

    private void SetVizButtonHighlight(Button button, bool active)
    {
        if (button == null || button.targetGraphic == null) return;
        if (highlightingAwaited && awaitedButtons.Contains(button)) return;

        if (!vizButtonBaseColors.TryGetValue(button, out Color baseColor))
        {
            baseColor = button.targetGraphic.color;
            vizButtonBaseColors[button] = baseColor;
        }

        Color want = active ? VIZ_ACTIVE_COLOR : baseColor;
        if (button.targetGraphic.color != want) button.targetGraphic.color = want;
    }

    // ---- WaitPlay: hold the lesson until a button is pressed -----------------------------------------

    private readonly List<Button> awaitedButtons = new List<Button>();
    private readonly List<Color> awaitedSavedColors = new List<Color>();

    private bool awaitingTransport;       // the gate is the default Play/Restart pair
    private bool highlightingAwaited;
    private bool qaLocked;                // Next and the answer buttons are non-interactable
    private bool releaseOnPress = true;

    // Runtime onClick hook used when waiting on a button other than Play/Restart.
    private Button hookedButton;
    private UnityAction hookedListener;

    // Wait on Play/Pause or Restart.
    //   releaseOnPlayPress: true  - Next unlocks as soon as one is pressed.
    //                       false - the caller unlocks it with ReleaseWaitPlay(), e.g. when the
    //                               animation has finished.
    public void WaitPlay(bool releaseOnPlayPress = true) => BeginWait(null, releaseOnPlayPress);

    // Wait on another menu button (Paths, Map, ...). Null falls back to Play/Restart.
    public void WaitPlay(Button awaitedButton, bool releaseOnPress = true) => BeginWait(awaitedButton, releaseOnPress);

    private void BeginWait(Button awaitedButton, bool releaseOnPress)
    {
        if (transportButtons.Count == 0) FindMenuButtons();

        UnhookAwaitedButton();
        awaitedButtons.Clear();

        if (awaitedButton != null)
        {
            awaitedButtons.Add(awaitedButton);
            awaitingTransport = false;

            hookedButton = awaitedButton;
            hookedListener = EndWaitPlay;
            hookedButton.onClick.AddListener(hookedListener);
        }
        else
        {
            awaitedButtons.AddRange(transportButtons);
            awaitingTransport = true;
        }

        // Saved only when not already highlighting, so a second call cannot store the highlight
        // colours as if they were the originals.
        if (!highlightingAwaited)
        {
            awaitedSavedColors.Clear();
            foreach (Button button in awaitedButtons)
                awaitedSavedColors.Add(button.targetGraphic != null ? button.targetGraphic.color : Color.white);
        }

        this.releaseOnPress = releaseOnPress;
        highlightingAwaited = true;
        qaLocked = true;

        ApplyAwaitedHighlight();
        SetGatedButtonsInteractable(false);
    }

    private void EndWaitPlay()
    {
        StopAwaitedHighlight();
        if (releaseOnPress) OpenIfNoOtherGate();   // a running timer or an empty text box keeps it shut
    }

    // Open a gate that was set with releaseOnPress: false.
    public void ReleaseWaitPlay()
    {
        StopAwaitedHighlight();
        ReleaseQAButtons();
    }

    private void StopAwaitedHighlight()
    {
        if (!highlightingAwaited) return;
        highlightingAwaited = false;
        awaitingTransport = false;

        for (int i = 0; i < awaitedButtons.Count; i++)
        {
            Button button = awaitedButtons[i];
            if (button != null && button.targetGraphic != null && i < awaitedSavedColors.Count)
                button.targetGraphic.color = awaitedSavedColors[i];
        }
        // Forgotten, so the visualization highlight takes the buttons back: a gated Paths button
        // that was just pressed is the selected layer and must turn white, not keep the faded
        // colour saved before it was pressed.
        awaitedButtons.Clear();
        awaitedSavedColors.Clear();

        UnhookAwaitedButton();
        RefreshVizButtonHighlights();
    }

    private void UnhookAwaitedButton()
    {
        if (hookedButton != null && hookedListener != null)
            hookedButton.onClick.RemoveListener(hookedListener);
        hookedButton = null;
        hookedListener = null;
    }

    // The one use of yellow: this button must be pressed before Next unlocks.
    private static readonly Color AWAITED_COLOR = new Color(1f, 0.85f, 0.1f, 1f);

    // Re-applied every frame while waiting: MenuManager's look-to-hover drives the buttons' own
    // colour transitions, which would otherwise wipe the highlight.
    private void ApplyAwaitedHighlight()
    {
        foreach (Button button in awaitedButtons)
            if (button != null && button.targetGraphic != null)
                button.targetGraphic.color = AWAITED_COLOR;
    }

    // ---- WaitTimer: the same lock, opened by the clock -----------------------------------------------

    private float waitTimerDeadline = -1f;
    private bool WaitTimerPending => waitTimerDeadline >= 0f;

    public void WaitTimer(float seconds)
    {
        if (transportButtons.Count == 0) FindMenuButtons();

        waitTimerDeadline = Time.time + Mathf.Max(0f, seconds);
        qaLocked = true;
        SetGatedButtonsInteractable(false);
    }

    // Drop a pending timer, e.g. when stepping back out of the state that set it.
    public void CancelWaitTimer()
    {
        if (waitTimerDeadline < 0f) return;
        waitTimerDeadline = -1f;
        ReleaseQAButtons();
    }

    // Opens the panel when the time is up - unless a button gate is still waiting, in which case
    // that gate opens it when its button is pressed.
    private void UpdateWaitTimer()
    {
        if (waitTimerDeadline < 0f || Time.time < waitTimerDeadline) return;
        waitTimerDeadline = -1f;
        OpenIfNoOtherGate();
    }

    // Open the panel unless a button gate, a timer or an empty text box still holds it.
    private void OpenIfNoOtherGate()
    {
        if (!highlightingAwaited && !WaitTimerPending && !textGateLocked) ReleaseQAButtons();
    }

    // ---- Text entry: a white text box in place of the answer buttons ---------------------------------

    // Where the answer row sits (AnsA-D: anchored to the top centre of PanelQA, just above it).
    private const float TEXT_ENTRY_WIDTH = 310f;    // the A-D row: 4 buttons of 70, centres 80 apart
    private const float TEXT_ENTRY_HEIGHT = 34f;    // the buttons' height
    private const float TEXT_ENTRY_GAP = 8f;
    private const float TEXT_ENTRY_FONT_SIZE = 16f;
    private const string TEXT_ENTRY_PLACEHOLDER = "Type here...";

    private TMP_InputField textEntry;
    private bool textGateLocked;                     // Next held shut until the box has text
    private System.Action<string> onTextEntryChanged;

    // True while the participant is typing into a text box: keyboard shortcuts (E for the menu, T
    // to play, R for the design menu) leave the keys to the box.
    public static bool IsTyping
    {
        get
        {
            GameObject selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            return selected != null && selected.TryGetComponent(out TMP_InputField field) && field.isFocused;
        }
    }

    // Show the box holding `text` (what was typed before, or null) and lock Next until it is not
    // blank. onChanged gets every edit.
    public void ShowTextEntry(string text, System.Action<string> onChanged)
    {
        EnsureTextEntry();
        if (textEntry == null) return;

        onTextEntryChanged = null;   // the initial text is not an edit
        textEntry.SetTextWithoutNotify(text ?? "");
        onTextEntryChanged = onChanged;
        textEntry.gameObject.SetActive(true);
        UpdateTextGate();
    }

    public void HideTextEntry()
    {
        onTextEntryChanged = null;
        if (textEntry != null && textEntry.gameObject.activeSelf)
        {
            textEntry.DeactivateInputField();
            textEntry.gameObject.SetActive(false);
        }

        if (textGateLocked)
        {
            textGateLocked = false;
            OpenIfNoOtherGate();
        }
    }

    // Set every time, not only on a change: Back may have opened the panel underneath.
    private void UpdateTextGate()
    {
        if (string.IsNullOrWhiteSpace(textEntry.text))
        {
            textGateLocked = true;
            qaLocked = true;
            SetGatedButtonsInteractable(false);
        }
        else if (textGateLocked)
        {
            textGateLocked = false;
            OpenIfNoOtherGate();
        }
    }

    // Built once, under PanelQA, in the answer row's place. MenuManager shows and hides it with the
    // other QA controls (its CanvasGroup); this class owns whether it is active.
    private void EnsureTextEntry()
    {
        if (textEntry != null) return;
        Transform panel = answerButtonObjs.Length > 0 && answerButtonObjs[0] != null ? answerButtonObjs[0].transform.parent : null;
        if (panel == null) { Debug.LogWarning("GameUI: no QA panel for the text box."); return; }

        GameObject go = TMP_DefaultControls.CreateInputField(new TMP_DefaultControls.Resources());
        go.name = "TextEntry";
        go.transform.SetParent(panel, false);

        RectTransform rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.anchoredPosition = new Vector2(0f, TEXT_ENTRY_GAP);
        rect.sizeDelta = new Vector2(TEXT_ENTRY_WIDTH, TEXT_ENTRY_HEIGHT);

        if (go.TryGetComponent(out Image background)) background.color = Color.white;

        textEntry = go.GetComponent<TMP_InputField>();
        textEntry.lineType = TMP_InputField.LineType.MultiLineSubmit;   // wraps; Enter finishes
        textEntry.textComponent.color = Color.black;
        textEntry.textComponent.fontSize = TEXT_ENTRY_FONT_SIZE;
        textEntry.textComponent.textWrappingMode = TextWrappingModes.Normal;
        if (textEntry.placeholder is TextMeshProUGUI placeholder)
        {
            placeholder.text = TEXT_ENTRY_PLACEHOLDER;
            placeholder.fontSize = TEXT_ENTRY_FONT_SIZE;
            placeholder.color = new Color(0.45f, 0.45f, 0.45f, 1f);
        }
        textEntry.onValueChanged.AddListener(value =>
        {
            UpdateTextGate();
            onTextEntryChanged?.Invoke(value);
        });

        CanvasGroup group = go.AddComponent<CanvasGroup>();
        group.alpha = MenuManager.IsOpen ? 1f : 0f;
        group.blocksRaycasts = MenuManager.IsOpen;

        go.SetActive(false);
    }

    // ---- Locking the QA panel ------------------------------------------------------------------------

    private void ReleaseQAButtons()
    {
        if (!qaLocked) return;
        qaLocked = false;
        SetGatedButtonsInteractable(true);
    }

    // Everything in the QA panel except Back, the transport buttons and whatever is awaited.
    private void SetGatedButtonsInteractable(bool interactable)
    {
        Transform panel = answerButtonObjs.Length > 0 && answerButtonObjs[0] != null ? answerButtonObjs[0].transform.parent : null;
        if (panel == null) return;

        foreach (Button button in panel.GetComponentsInChildren<Button>(true))
            if (!transportButtons.Contains(button) && !awaitedButtons.Contains(button) &&
                !ReferenceEquals(button, BackButton))
                button.interactable = interactable;
    }
}

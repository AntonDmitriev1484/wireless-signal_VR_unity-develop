/*
 *  Design_Menu: a researcher-facing panel, opened and closed with R.
 *
 *  Toggles the demo's two path sets in Main:
 *    - Full paths      (csvFile_Demo_full, e.g. demo_full)
 *    - Filtered paths  (csvFile_Demo,      e.g. demo_filtered)
 *  Both can be on at once; Main merges them into one animation. The filtered set's single
 *  receiver is shown regardless (see Main.SetDemoPaths).
 *  Also toggles the live intersection marks (off by default) and the highlight rings (on by default).
 *
 *  Built entirely at runtime, so it needs nothing in the scene. Like MenuManager's menus, it is
 *  used with the cursor locked: look at an option (centre of view) and left-click.
 */

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class DesignMenu : MonoBehaviour
{
    private const float DISTANCE_FROM_CAMERA = 1.5f;
    private const float PIXELS_TO_METRES = 0.0015f;   // canvas units -> world size

    private static readonly Color PANEL_COLOR = new Color(0.08f, 0.08f, 0.1f, 0.92f);
    private static readonly Color BUTTON_COLOR = new Color(0.22f, 0.22f, 0.26f, 1f);
    private static readonly Color BUTTON_HOVER_COLOR = new Color(0.35f, 0.45f, 0.75f, 1f);
    private static readonly Color ON_COLOR = new Color(0.35f, 0.9f, 0.45f, 1f);
    private static readonly Color OFF_COLOR = new Color(0.9f, 0.4f, 0.4f, 1f);

    private Main main;
    private Camera cam;

    private GameObject canvasObj;
    private GraphicRaycaster raycaster;

    private Button fullButton;
    private Button filteredButton;
    private Button marksButton;
    private Button highlightsButton;
    private TextMeshProUGUI fullLabel;
    private TextMeshProUGUI filteredLabel;
    private TextMeshProUGUI marksLabel;
    private TextMeshProUGUI highlightsLabel;

    private Button hoveredButton;
    private readonly List<RaycastResult> hits = new List<RaycastResult>();

    public bool IsOpen => canvasObj != null && canvasObj.activeSelf;

    public void Initialize(Main main, Camera cam)
    {
        this.main = main;
        this.cam = cam;
        Build();
        canvasObj.SetActive(false);
    }

    private void Update()
    {
        if (main == null || cam == null) return;

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.rKey.wasPressedThisFrame)
        {
            if (IsOpen) Close();
            else Open();
        }

        if (!IsOpen) return;

        UpdateHover();

        Mouse mouse = Mouse.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame && hoveredButton != null)
            hoveredButton.onClick.Invoke();
    }

    private void OnDestroy()
    {
        if (canvasObj != null) Destroy(canvasObj);
    }

    // ------------------------------------------------------------------
    // Open / close
    // ------------------------------------------------------------------

    public void Open()
    {
        // In front of the camera, level, and facing the viewer.
        Vector3 forward = cam.transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 1e-4f) forward = cam.transform.up; // looking straight up/down
        forward.Normalize();

        canvasObj.transform.position = cam.transform.position + forward * DISTANCE_FROM_CAMERA;
        canvasObj.transform.rotation = Quaternion.LookRotation(forward, Vector3.up);

        RefreshLabels();
        canvasObj.SetActive(true);
    }

    public void Close()
    {
        SetHovered(null);
        canvasObj.SetActive(false);
    }

    // ------------------------------------------------------------------
    // Hover (centre of view) and labels
    // ------------------------------------------------------------------

    private void UpdateHover()
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null || raycaster == null)
        {
            SetHovered(null);
            return;
        }

        PointerEventData pointer = new PointerEventData(eventSystem)
        {
            position = new Vector2(cam.pixelWidth * 0.5f, cam.pixelHeight * 0.5f)
        };

        hits.Clear();
        raycaster.Raycast(pointer, hits);

        Button found = null;
        foreach (RaycastResult hit in hits)
        {
            found = hit.gameObject.GetComponentInParent<Button>();
            if (found != null) break;
        }
        SetHovered(found);
    }

    private void SetHovered(Button button)
    {
        if (hoveredButton == button) return;
        if (hoveredButton != null) hoveredButton.image.color = BUTTON_COLOR;
        hoveredButton = button;
        if (hoveredButton != null) hoveredButton.image.color = BUTTON_HOVER_COLOR;
    }

    private void RefreshLabels()
    {
        SetLabel(fullLabel, "Full paths", main.FullPathsVisible);
        SetLabel(filteredLabel, "Filtered paths", main.FilteredPathsVisible);
        SetLabel(marksLabel, "Intersection marks", main.IntersectionMarksVisible);
        SetLabel(highlightsLabel, "Highlights", main.HighlightsVisible);
    }

    private static void SetLabel(TextMeshProUGUI label, string name, bool on)
    {
        string state = on ? "ON" : "OFF";
        string color = ColorUtility.ToHtmlStringRGB(on ? ON_COLOR : OFF_COLOR);
        label.text = $"{name}: <color=#{color}><b>{state}</b></color>";
    }

    // ------------------------------------------------------------------
    // Construction
    // ------------------------------------------------------------------

    private void Build()
    {
        canvasObj = new GameObject("Design_Menu", typeof(RectTransform));
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = cam;
        canvas.sortingOrder = 100;
        raycaster = canvasObj.AddComponent<GraphicRaycaster>();

        RectTransform root = (RectTransform)canvasObj.transform;
        root.sizeDelta = new Vector2(420f, 390f);
        root.localScale = Vector3.one * PIXELS_TO_METRES;

        Image background = canvasObj.AddComponent<Image>();
        background.color = PANEL_COLOR;
        background.raycastTarget = false;

        AddText(root, "Design Menu", 34f, new Vector2(0f, 155f), new Vector2(400f, 50f), FontStyles.Bold);

        fullButton = AddButton(root, new Vector2(0f, 85f), out fullLabel);
        fullButton.onClick.AddListener(() => { main.ToggleFullPaths(); RefreshLabels(); });

        filteredButton = AddButton(root, new Vector2(0f, 15f), out filteredLabel);
        filteredButton.onClick.AddListener(() => { main.ToggleFilteredPaths(); RefreshLabels(); });

        marksButton = AddButton(root, new Vector2(0f, -55f), out marksLabel);
        marksButton.onClick.AddListener(() => { main.ToggleLiveMarksVisibility(); RefreshLabels(); });

        highlightsButton = AddButton(root, new Vector2(0f, -125f), out highlightsLabel);
        highlightsButton.onClick.AddListener(() => { main.ToggleHighlights(); RefreshLabels(); });

        AddText(root, "Look at an option and click.  R to close.", 18f, new Vector2(0f, -175f),
            new Vector2(400f, 30f), FontStyles.Italic);
    }

    private static TextMeshProUGUI AddText(RectTransform parent, string text, float size, Vector2 position,
        Vector2 dimensions, FontStyles style)
    {
        GameObject obj = new GameObject("Text", typeof(RectTransform));
        RectTransform rect = (RectTransform)obj.transform;
        rect.SetParent(parent, false);
        rect.anchoredPosition = position;
        rect.sizeDelta = dimensions;

        TextMeshProUGUI tmp = obj.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.fontStyle = style;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = Color.white;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static Button AddButton(RectTransform parent, Vector2 position, out TextMeshProUGUI label)
    {
        GameObject obj = new GameObject("Button", typeof(RectTransform));
        RectTransform rect = (RectTransform)obj.transform;
        rect.SetParent(parent, false);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(360f, 56f);

        Image image = obj.AddComponent<Image>();
        image.color = BUTTON_COLOR;

        Button button = obj.AddComponent<Button>();
        button.targetGraphic = image;
        // Hover colour is driven by DesignMenu itself (the cursor is locked, so Unity's own
        // pointer states never fire); keep the built-in tint from fighting it.
        button.transition = Selectable.Transition.None;

        label = AddText(rect, "", 26f, Vector2.zero, rect.sizeDelta, FontStyles.Normal);
        return button;
    }
}

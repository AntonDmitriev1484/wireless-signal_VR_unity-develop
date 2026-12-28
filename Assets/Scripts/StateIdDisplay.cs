/*
 *  StateIdDisplay: the current state's id (FlowGraph) in red at the top right of the screen, like
 *  a slide number. Built at runtime by Game; reads the id every frame, so it follows Next, Back
 *  and the Design Menu's Jump to without being told. "?" for a manager not in the graph.
 *
 *  A Screen Space Overlay canvas: drawn on the desktop view, not inside a headset.
 */

using TMPro;
using UnityEngine;

public class StateIdDisplay : MonoBehaviour
{
    private static readonly Color COLOR = new Color(1f, 0.15f, 0.15f, 1f);
    private const float FONT_SIZE = 40f;
    private const float MARGIN = 16f;

    private Game game;
    private TextMeshProUGUI label;
    private int shown = int.MinValue;

    public void Initialize(Game game)
    {
        this.game = game;

        GameObject canvasObj = new GameObject("StateIdDisplay");
        canvasObj.transform.SetParent(transform, false);
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;

        GameObject textObj = new GameObject("Id", typeof(RectTransform));
        RectTransform rect = (RectTransform)textObj.transform;
        rect.SetParent(canvasObj.transform, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 1f);
        rect.anchoredPosition = new Vector2(-MARGIN, -MARGIN);
        rect.sizeDelta = new Vector2(200f, 60f);

        label = textObj.AddComponent<TextMeshProUGUI>();
        label.fontSize = FONT_SIZE;
        label.fontStyle = FontStyles.Bold;
        label.color = COLOR;
        label.alignment = TextAlignmentOptions.TopRight;
        label.raycastTarget = false;
    }

    private void LateUpdate()
    {
        if (game == null || label == null) return;
        int id = game.CurrentStateId;
        if (id == shown) return;
        shown = id;
        label.text = id >= 0 ? id.ToString() : "?";
    }
}

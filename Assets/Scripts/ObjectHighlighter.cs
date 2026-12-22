using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

public class ObjectHighlighter : MonoBehaviour
{
    private Camera playerCamera;
    private Sprite highlightSprite;
    private float padding = 20f;

    private Canvas highlightCanvas;

    private Dictionary<GameObject, Image> highlights = new();

    // Highlights are only drawn while this is true. Callers keep setting and clearing highlights
    // as usual either way, so turning it back on shows whatever is currently highlighted.
    private bool showHighlights = false;
    public bool ShowHighlights
    {
        get => showHighlights;
        set
        {
            showHighlights = value;
            if (highlightCanvas != null) highlightCanvas.enabled = value;
        }
    }

    public void Initialize(
        Camera camera,
        Sprite circleSprite,
        float circlePadding = 20f)
    {
        playerCamera = camera;
        highlightSprite = circleSprite;
        padding = circlePadding;

        CreateHighlightCanvas();
    }

    private void LateUpdate()
    {
        if (!showHighlights) return;
        UpdateHighlights();
    }

    private void CreateHighlightCanvas()
    {
        GameObject canvasObject =
            new GameObject("HighlightCanvas");

        highlightCanvas =
            canvasObject.AddComponent<Canvas>();

        highlightCanvas.renderMode =
            RenderMode.ScreenSpaceOverlay;

        CanvasScaler scaler =
            canvasObject.AddComponent<CanvasScaler>();

        scaler.uiScaleMode =
            CanvasScaler.ScaleMode.ScaleWithScreenSize;

        canvasObject.AddComponent<GraphicRaycaster>();

        highlightCanvas.enabled = showHighlights;
    }

    public void SetHighlighted(
        GameObject target,
        bool highlighted)
    {
        SetHighlighted(target, highlighted, Color.yellow);
    }

    // Same, in a given colour - e.g. black to ring the receiver an MCQ option currently refers to.
    public void SetHighlighted(
        GameObject target,
        bool highlighted,
        Color color)
    {
        if (target == null)
            return;

        if (highlighted)
        {
            if (!highlights.ContainsKey(target))
                CreateHighlight(target, color);
            else
                highlights[target].color = color;   // already ringed: just retint it
        }
        else
        {
            RemoveHighlight(target);
        }
    }

    private void CreateHighlight(GameObject target, Color color)
    {
        if (highlightSprite == null)
        {
            Debug.LogError(
                "Highlight sprite has not been initialized."
            );

            return;
        }

        if (highlightCanvas == null)
        {
            Debug.LogError(
                "Highlight canvas has not been created."
            );

            return;
        }

        GameObject highlightObject =
            new GameObject("Highlight Sprite");

        highlightObject.transform.SetParent(
            highlightCanvas.transform,
            false
        );

        Image highlight =
            highlightObject.AddComponent<Image>();

        highlight.sprite = highlightSprite;
        highlight.preserveAspect = true;

        highlight.color = color;

        highlightObject.SetActive(true);

        highlights.Add(
            target,
            highlight
        );
    }

    private void RemoveHighlight(GameObject target)
    {
        if (highlights.TryGetValue(
            target,
            out Image highlight))
        {
            if (highlight != null)
                Destroy(highlight.gameObject);

            highlights.Remove(target);
        }
    }

    private void UpdateHighlights()
    {
        foreach (
            KeyValuePair<GameObject, Image> pair
            in highlights)
        {
            if (pair.Key == null ||
                pair.Value == null)
            {
                continue;
            }

            UpdateHighlight(
                pair.Key,
                pair.Value
            );
        }
    }

    private void UpdateHighlight(GameObject target, Image highlight)
    {
        if (!ScreenProjection.TryGetScreenRect(playerCamera, target, out Rect rect))
        {
            highlight.gameObject.SetActive(false);
            return;
        }

        float circleSize = Mathf.Max(rect.width, rect.height) + padding * 2f;

        // Final safety check.
        if (circleSize > Mathf.Max(Screen.width, Screen.height) * 2f)
        {
            highlight.gameObject.SetActive(false);
            return;
        }

        highlight.gameObject.SetActive(true);
        highlight.rectTransform.position = new Vector3(rect.center.x, rect.center.y, 0f);
        highlight.rectTransform.sizeDelta = new Vector2(circleSize, circleSize);
    }

    public void ClearAllHighlights()
    {
        foreach (
            Image highlight
            in highlights.Values)
        {
            if (highlight != null)
                Destroy(highlight.gameObject);
        }

        highlights.Clear();
    }

    private void OnDestroy()
    {
        if (highlightCanvas != null)
        {
            Destroy(
                highlightCanvas.gameObject
            );
        }
    }
}
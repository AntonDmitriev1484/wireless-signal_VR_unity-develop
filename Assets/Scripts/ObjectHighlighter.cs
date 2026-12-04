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

    private void UpdateHighlight(
    GameObject target,
    Image highlight)
    {
        Renderer[] renderers =
            target.GetComponentsInChildren<Renderer>();

        if (renderers.Length == 0)
        {
            highlight.gameObject.SetActive(false);
            return;
        }

        Bounds bounds =
            renderers[0].bounds;

        for (int i = 1;
             i < renderers.Length;
             i++)
        {
            bounds.Encapsulate(
                renderers[i].bounds
            );
        }

        // --------------------------------------------------
        // Check whether the CENTER of the object is in front
        // of the camera.
        // --------------------------------------------------

        Vector3 cameraSpaceCenter =
            playerCamera.transform.InverseTransformPoint(
                bounds.center
            );

        if (cameraSpaceCenter.z <= 0f)
        {
            highlight.gameObject.SetActive(false);
            return;
        }

        // --------------------------------------------------
        // Project the bounds corners onto the screen.
        // --------------------------------------------------

        Vector3 min = bounds.min;
        Vector3 max = bounds.max;

        Vector3[] corners =
        {
        new Vector3(min.x, min.y, min.z),
        new Vector3(min.x, min.y, max.z),
        new Vector3(min.x, max.y, min.z),
        new Vector3(min.x, max.y, max.z),

        new Vector3(max.x, min.y, min.z),
        new Vector3(max.x, min.y, max.z),
        new Vector3(max.x, max.y, min.z),
        new Vector3(max.x, max.y, max.z)
    };

        float minX = float.MaxValue;
        float maxX = float.MinValue;
        float minY = float.MaxValue;
        float maxY = float.MinValue;

        bool anyPointInFront = false;

        // Don't project points that are extremely close
        // to the camera plane.
        const float minimumDepth = 0.05f;

        foreach (Vector3 corner in corners)
        {
            Vector3 cameraSpacePoint =
                playerCamera.transform.InverseTransformPoint(
                    corner
                );

            // Ignore points behind or extremely close
            // to the camera plane.
            if (cameraSpacePoint.z <= minimumDepth)
                continue;

            Vector3 screenPoint =
                playerCamera.WorldToScreenPoint(corner);

            if (float.IsNaN(screenPoint.x) ||
                float.IsNaN(screenPoint.y) ||
                float.IsInfinity(screenPoint.x) ||
                float.IsInfinity(screenPoint.y))
            {
                continue;
            }

            anyPointInFront = true;

            minX = Mathf.Min(
                minX,
                screenPoint.x
            );

            maxX = Mathf.Max(
                maxX,
                screenPoint.x
            );

            minY = Mathf.Min(
                minY,
                screenPoint.y
            );

            maxY = Mathf.Max(
                maxY,
                screenPoint.y
            );
        }

        if (!anyPointInFront)
        {
            highlight.gameObject.SetActive(false);
            return;
        }

        // --------------------------------------------------
        // Prevent pathological projections from creating a
        // full-screen highlight.
        // --------------------------------------------------

        float width = maxX - minX;
        float height = maxY - minY;

        if (width <= 0f ||
            height <= 0f ||
            width > Screen.width * 2f ||
            height > Screen.height * 2f)
        {
            highlight.gameObject.SetActive(false);
            return;
        }

        // --------------------------------------------------
        // Clamp the projected bounds to the screen.
        // --------------------------------------------------

        float clampedMinX =
            Mathf.Clamp(
                minX,
                0f,
                Screen.width
            );

        float clampedMaxX =
            Mathf.Clamp(
                maxX,
                0f,
                Screen.width
            );

        float clampedMinY =
            Mathf.Clamp(
                minY,
                0f,
                Screen.height
            );

        float clampedMaxY =
            Mathf.Clamp(
                maxY,
                0f,
                Screen.height
            );

        float clampedWidth =
            clampedMaxX - clampedMinX;

        float clampedHeight =
            clampedMaxY - clampedMinY;

        // Object is completely outside the screen.
        if (clampedWidth <= 0f ||
            clampedHeight <= 0f)
        {
            highlight.gameObject.SetActive(false);
            return;
        }

        // --------------------------------------------------
        // Calculate highlight size.
        // --------------------------------------------------

        float circleSize =
            Mathf.Max(
                clampedWidth,
                clampedHeight
            ) + padding * 2f;

        // Final safety check.
        if (circleSize > Mathf.Max(
                Screen.width,
                Screen.height) * 2f)
        {
            highlight.gameObject.SetActive(false);
            return;
        }

        // --------------------------------------------------
        // Position the highlight.
        // --------------------------------------------------

        highlight.gameObject.SetActive(true);

        highlight.rectTransform.position =
            new Vector3(
                (clampedMinX + clampedMaxX) / 2f,
                (clampedMinY + clampedMaxY) / 2f,
                0f
            );

        highlight.rectTransform.sizeDelta =
            new Vector2(
                circleSize,
                circleSize
            );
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
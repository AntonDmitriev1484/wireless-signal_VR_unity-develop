/*
 *  ScreenProjection: where a GameObject appears on screen. Shared by ObjectHighlighter (rings) and
 *  SpotlightOverlay (holes in the dimming layer).
 */

using UnityEngine;

public static class ScreenProjection
{
    // Points nearer the camera plane than this are not projected.
    private const float MIN_DEPTH = 0.05f;

    // The world bounds of what the target shows: its enabled renderers, or - for invisible markers
    // such as CameraCue - its enabled colliders.
    public static bool TryGetWorldBounds(GameObject target, out Bounds bounds)
    {
        bounds = default;
        bool found = false;

        foreach (Renderer r in target.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled) continue;
            if (found) bounds.Encapsulate(r.bounds); else { bounds = r.bounds; found = true; }
        }
        if (found) return true;

        foreach (Collider c in target.GetComponentsInChildren<Collider>())
        {
            if (!c.enabled) continue;
            if (found) bounds.Encapsulate(c.bounds); else { bounds = c.bounds; found = true; }
        }
        return found;
    }

    // The screen-pixel rectangle (origin bottom-left, clamped to the screen) covered by the
    // target's bounds (TryGetWorldBounds). False when the object has nothing to measure, is behind the camera,
    // is off screen, or projects to something absurd (bigger than twice the screen).
    public static bool TryGetScreenRect(Camera camera, GameObject target, out Rect rect)
    {
        rect = default;
        if (camera == null || target == null) return false;

        if (!TryGetWorldBounds(target, out Bounds bounds)) return false;

        // The centre of the object must be in front of the camera.
        if (camera.transform.InverseTransformPoint(bounds.center).z <= 0f) return false;

        Vector3 min = bounds.min, max = bounds.max;
        Vector3[] corners =
        {
            new Vector3(min.x, min.y, min.z), new Vector3(min.x, min.y, max.z),
            new Vector3(min.x, max.y, min.z), new Vector3(min.x, max.y, max.z),
            new Vector3(max.x, min.y, min.z), new Vector3(max.x, min.y, max.z),
            new Vector3(max.x, max.y, min.z), new Vector3(max.x, max.y, max.z),
        };

        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        bool anyPointInFront = false;

        foreach (Vector3 corner in corners)
        {
            if (camera.transform.InverseTransformPoint(corner).z <= MIN_DEPTH) continue;

            Vector3 p = camera.WorldToScreenPoint(corner);
            if (float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsInfinity(p.x) || float.IsInfinity(p.y)) continue;

            anyPointInFront = true;
            minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
            minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y);
        }
        if (!anyPointInFront) return false;

        float width = maxX - minX, height = maxY - minY;
        if (width <= 0f || height <= 0f || width > Screen.width * 2f || height > Screen.height * 2f) return false;

        float x0 = Mathf.Clamp(minX, 0f, Screen.width), x1 = Mathf.Clamp(maxX, 0f, Screen.width);
        float y0 = Mathf.Clamp(minY, 0f, Screen.height), y1 = Mathf.Clamp(maxY, 0f, Screen.height);
        if (x1 - x0 <= 0f || y1 - y0 <= 0f) return false;   // completely off screen

        rect = Rect.MinMaxRect(x0, y0, x1, y1);
        return true;
    }
}

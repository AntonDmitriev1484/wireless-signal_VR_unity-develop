/*
 *  SpotlightOverlay: dims the screen to DIM_ALPHA black except for a clear circle over each
 *  highlighted GameObject. Each circle is centred on the object's on-screen bounds and sized to
 *  cover them (plus padding), and follows the object as the camera moves.
 *
 *  Two ways to drive it:
 *    - directly:   Show(targets) / Clear();
 *    - Timeline:   a SpotlightTrack bound to this component; each SpotlightClip lists its targets,
 *                  and its ease-in fades the dimming in and closes the circles in on the objects.
 *
 *  Drawn on its own screen-space canvas below the menus (sortingOrder -1), so the Q&A text and
 *  buttons stay readable. Created by Game.Start (Game.Spotlight).
 */

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class SpotlightOverlay : MonoBehaviour
{
    public const float DIM_ALPHA = 0.85f;
    private const int MAX_HOLES = 8;                 // must match the shader
    private const float PADDING_PX = 20f;            // circle radius beyond the object's bounds
    private const float FEATHER_PX = 6f;
    // A circle starts this many times its final size and closes in as its clip eases in.
    private const float OPENING_SCALE = 4f;

    private Camera cam;
    private Canvas canvas;
    private Material material;

    private float darkness;                          // 0..1, scales DIM_ALPHA
    private readonly Dictionary<GameObject, float> targets = new Dictionary<GameObject, float>();   // target -> 0..1 "closed in"

    private readonly Vector4[] holes = new Vector4[MAX_HOLES];

    public bool IsShowing => darkness > 0f;

    public void Initialize(Camera camera)
    {
        cam = camera;

        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -1;

        Shader shader = Shader.Find("WiViz/SpotlightOverlay");
        if (shader == null)
        {
            Debug.LogError("SpotlightOverlay: shader 'WiViz/SpotlightOverlay' not found (Assets/Resources/SpotlightOverlay.shader).");
            enabled = false;
            return;
        }
        material = new Material(shader);
        material.SetFloat("_Feather", FEATHER_PX);

        GameObject imageObj = new GameObject("Dim", typeof(RectTransform));
        RectTransform rect = (RectTransform)imageObj.transform;
        rect.SetParent(transform, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;

        RawImage image = imageObj.AddComponent<RawImage>();
        image.material = material;
        image.raycastTarget = false;   // never blocks clicks

        canvas.enabled = false;
    }

    // Dim the screen fully, with a closed circle over each target.
    public void Show(IEnumerable<GameObject> highlightTargets)
    {
        targets.Clear();
        if (highlightTargets != null)
            foreach (GameObject target in highlightTargets)
                if (target != null) targets[target] = 1f;
        darkness = 1f;
    }

    public void Clear()
    {
        targets.Clear();
        darkness = 0f;
    }

    // Used by the Timeline mixer: darkness 0..1, and how far each target's circle has closed in.
    public void SetState(float darkness01, IReadOnlyDictionary<GameObject, float> targetWeights)
    {
        darkness = Mathf.Clamp01(darkness01);
        targets.Clear();
        foreach (KeyValuePair<GameObject, float> pair in targetWeights)
            if (pair.Key != null) targets[pair.Key] = Mathf.Clamp01(pair.Value);
    }

    // Re-projected every frame: the camera and the objects can move.
    private void LateUpdate()
    {
        if (material == null) return;

        canvas.enabled = darkness > 0f;
        if (!canvas.enabled) return;

        int count = 0;
        foreach (KeyValuePair<GameObject, float> pair in targets)
        {
            if (count >= MAX_HOLES) break;
            if (!ScreenProjection.TryGetScreenRect(cam, pair.Key, out Rect rect)) continue;   // off screen: stays dimmed

            float radius = Mathf.Max(rect.width, rect.height) * 0.5f + PADDING_PX;
            radius *= Mathf.Lerp(OPENING_SCALE, 1f, pair.Value);
            holes[count++] = new Vector4(rect.center.x, rect.center.y, radius, 0f);
        }

        material.SetColor("_Color", new Color(0f, 0f, 0f, DIM_ALPHA * darkness));
        material.SetVectorArray("_Holes", holes);
        material.SetFloat("_HoleCount", count);
        material.SetVector("_ScreenSizePx", new Vector4(Screen.width, Screen.height, 0f, 0f));
    }

    private void OnDestroy()
    {
        if (material != null) Destroy(material);
    }
}

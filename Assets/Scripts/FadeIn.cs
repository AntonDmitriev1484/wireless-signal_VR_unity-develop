using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

// Fades a GameObject (and its children) in from invisible over a few seconds, then removes itself.
// Added at runtime (FadeIn.Begin), never placed in the scene.
//
// URP Lit / Unlit materials are opaque, so while fading each renderer gets transparent copies of
// its materials with _BaseColor's alpha raised from 0 to its own value; at the end the renderer's
// original materials are put back. TextMeshPro text fades through its colour's alpha.
public class FadeIn : MonoBehaviour
{
    private float duration;
    private float elapsed;

    private struct Faded { public Renderer renderer; public Material[] originals; public Material[] copies; public float[] alphas; }
    private readonly List<Faded> renderers = new();
    private readonly List<(TMP_Text text, float alpha)> texts = new();

    // Start fading target in over seconds (restarts a fade already running on it).
    public static void Begin(GameObject target, float seconds)
    {
        if (target == null || seconds <= 0f) return;
        FadeIn existing = target.GetComponent<FadeIn>();
        if (existing != null) existing.Finish();
        target.AddComponent<FadeIn>().Setup(seconds);
    }

    private void Setup(float seconds)
    {
        duration = seconds;

        foreach (TMP_Text text in GetComponentsInChildren<TMP_Text>(true))
            texts.Add((text, text.color.a));

        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
        {
            if (r is TMP_SubMesh || r.GetComponent<TMP_Text>() != null) continue;   // faded by colour

            Material[] originals = r.sharedMaterials;
            Material[] copies = new Material[originals.Length];
            float[] alphas = new float[originals.Length];
            for (int i = 0; i < originals.Length; i++)
            {
                if (originals[i] == null || !originals[i].HasProperty("_BaseColor")) { copies[i] = originals[i]; alphas[i] = -1f; continue; }
                copies[i] = new Material(originals[i]);
                MakeTransparent(copies[i]);
                alphas[i] = originals[i].GetColor("_BaseColor").a;
            }
            r.sharedMaterials = copies;
            renderers.Add(new Faded { renderer = r, originals = originals, copies = copies, alphas = alphas });
        }

        Apply(0f);
    }

    private static void MakeTransparent(Material m)
    {
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.renderQueue = (int)RenderQueue.Transparent;
    }

    private void Update()
    {
        elapsed += Time.deltaTime;
        if (elapsed >= duration) { Finish(); return; }
        Apply(elapsed / duration);
    }

    private void Apply(float t)
    {
        foreach (Faded f in renderers)
            for (int i = 0; i < f.copies.Length; i++)
            {
                if (f.alphas[i] < 0f) continue;
                Color c = f.copies[i].GetColor("_BaseColor");
                c.a = f.alphas[i] * t;
                f.copies[i].SetColor("_BaseColor", c);
            }

        foreach ((TMP_Text text, float alpha) in texts)
        {
            if (text == null) continue;
            Color c = text.color;
            c.a = alpha * t;
            text.color = c;
        }
    }

    // Put the original materials and text alpha back, and go.
    private void Finish()
    {
        if (this == null) return;
        Restore();
        Destroy(this);
    }

    private bool restored;

    private void Restore()
    {
        if (restored) return;
        restored = true;

        foreach (Faded f in renderers)
        {
            if (f.renderer != null) f.renderer.sharedMaterials = f.originals;
            for (int i = 0; i < f.copies.Length; i++)
                if (f.alphas[i] >= 0f && f.copies[i] != null) Destroy(f.copies[i]);
        }
        foreach ((TMP_Text text, float alpha) in texts)
        {
            if (text == null) continue;
            Color c = text.color;
            c.a = alpha;
            text.color = c;
        }
    }

    // Hidden or destroyed part-way (the step is left): end as if the fade had finished, so the
    // object is not left transparent the next time it is shown.
    private void OnDisable()
    {
        Restore();
        Destroy(this);
    }
}

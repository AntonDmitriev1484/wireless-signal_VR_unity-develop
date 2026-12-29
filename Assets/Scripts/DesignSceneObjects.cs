using TMPro;
using UnityEngine;

// The Wooden Shelf and Metal Cabinet scene objects, and their name labels. Hidden at start; shown by
// Design_MaterialTaskManager, and by Lesson1TaskManager while the materials data is loaded.
public static class DesignSceneObjects
{
    private const string WOODEN_SHELF = "Wooden Shelf";
    private const string METAL_CABINET = "Metal Cabinet";

    private const float LABEL_GAP = 0.3f;          // label centre above the object's top face (m)
    private const float LABEL_WIDTH = 1.2f;
    private const float LABEL_HEIGHT = 0.25f;
    private const float LABEL_THICKNESS = 0.02f;
    private const float LABEL_FONT_SIZE = 2f;

    private static readonly Color METAL_BACKDROP = new Color(0.6f, 0.6f, 0.6f);     // grey
    private static readonly Color WOOD_BACKDROP = new Color(0.82f, 0.68f, 0.5f);    // light brown

    private static GameObject woodenShelf, metalCabinet;
    private static GameObject woodenShelfLabel, metalCabinetLabel;

    // Called once from Game.Start: remember the objects (GameObject.Find cannot see inactive
    // ones), then hide them.
    public static void Initialize()
    {
        woodenShelf = GameObject.Find(WOODEN_SHELF);
        metalCabinet = GameObject.Find(METAL_CABINET);

        if (woodenShelf == null) Debug.LogWarning($"DesignSceneObjects: '{WOODEN_SHELF}' not found.");
        if (metalCabinet == null) Debug.LogWarning($"DesignSceneObjects: '{METAL_CABINET}' not found.");

        ShowMaterialObjects(false);
    }

    // fadeInSeconds > 0: shown objects and labels fade in over that time (FadeIn).
    public static void ShowMaterialObjects(bool show, float fadeInSeconds = 0f)
    {
        if (woodenShelf != null) woodenShelf.SetActive(show);
        if (metalCabinet != null) metalCabinet.SetActive(show);

        if (woodenShelfLabel != null) Object.Destroy(woodenShelfLabel);
        if (metalCabinetLabel != null) Object.Destroy(metalCabinetLabel);

        if (!show) return;

        woodenShelfLabel = SpawnLabelAbove(woodenShelf, "Wooden Shelf", WOOD_BACKDROP);
        metalCabinetLabel = SpawnLabelAbove(metalCabinet, "Metal Cabinet", METAL_BACKDROP);

        if (fadeInSeconds <= 0f) return;
        foreach (GameObject o in new[] { woodenShelf, metalCabinet, woodenShelfLabel, metalCabinetLabel })
            FadeIn.Begin(o, fadeInSeconds);
    }

    // A text box LABEL_GAP above the top of the object's rendered bounds that turns to face the
    // user (FaceCamera, as the particle text does): black text on a coloured slab. A separate root
    // object, so it is not scaled with the object.
    private static GameObject SpawnLabelAbove(GameObject target, string label, Color backdropColor)
    {
        if (target == null) return null;

        Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return null;

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

        GameObject root = new GameObject($"Label_{target.name}");
        root.transform.position = new Vector3(bounds.center.x, bounds.max.y + LABEL_GAP, bounds.center.z);
        root.AddComponent<FaceCamera>();

        GameObject backdrop = GameObject.CreatePrimitive(PrimitiveType.Cube);
        backdrop.name = "Backdrop";
        backdrop.transform.SetParent(root.transform, false);
        backdrop.transform.localScale = new Vector3(LABEL_WIDTH, LABEL_HEIGHT, LABEL_THICKNESS);
        Object.Destroy(backdrop.GetComponent<Collider>());

        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
        Material mat = unlit != null ? new Material(unlit) : new Material(backdrop.GetComponent<MeshRenderer>().sharedMaterial);
        mat.color = backdropColor;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", backdropColor);
        backdrop.GetComponent<MeshRenderer>().sharedMaterial = mat;

        // FaceCamera points +Z away from the viewer, so the text goes just in front of the -Z face.
        GameObject textObject = new GameObject("Text");
        textObject.transform.SetParent(root.transform, false);
        textObject.transform.localPosition = new Vector3(0f, 0f, -(LABEL_THICKNESS * 0.5f + 0.005f));

        TextMeshPro text = textObject.AddComponent<TextMeshPro>();
        text.rectTransform.sizeDelta = new Vector2(LABEL_WIDTH * 0.95f, LABEL_HEIGHT);
        text.text = label;
        text.alignment = TextAlignmentOptions.Center;
        text.color = Color.black;
        text.enableAutoSizing = true;
        text.fontSizeMax = LABEL_FONT_SIZE;
        text.fontSizeMin = 0.5f;

        return root;
    }
}

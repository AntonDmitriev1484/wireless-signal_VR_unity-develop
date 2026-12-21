/*
 *  Design-study task managers. Next runs them in this order:
 *
 *    Design_DemoTaskManager -> Design_MaterialTaskManager -> Design_CommunicationTaskManager
 *      -> Design_InterferenceTaskManager
 *
 *  Back runs them in reverse (Main.ButtonBack). Each is a single placeholder state for now (fill in DoState). Design_DemoTaskManager loads the
 *  demo dataset (full + filtered paths); Design_MaterialTaskManager swaps in the materials_*
 *  files while it runs, and the others use the demo's. Design_MaterialTaskManager is the
 *  only one that shows the "Wooden Shelf" and "Metal Cabinet" scene objects: Main hides them at
 *  start (see DesignSceneObjects), the material manager reveals them with a camera-facing name
 *  label above each, and hides them again when Next leaves it.
 */

using TMPro;
using UnityEngine;

// Single-state placeholder manager: shows its text, and finishes on the next Next.
public abstract class DesignPlaceholderTaskManager : ITaskManager
{
    private enum State { S1, END }

    private State state = State.S1;
    protected readonly Main m;

    protected DesignPlaceholderTaskManager(Main m) { this.m = m; }

    protected abstract string PlaceholderText { get; }

    public bool IsComplete => state == State.END;

    public void OnAnswerSelected(int answerIdx) { }

    public void Advance()
    {
        if (state == State.END) return;
        state = State.END;
        OnExit();
    }

    // A single state, so nothing to step back through: Main.ButtonBack hands over to the previous
    // design manager instead (calling Leave on this one first).
    public void Back() { }

    // Leaving backwards (Back): undo what DoState set up, as Advance does when leaving forwards.
    public void Leave()
    {
        if (state == State.S1) OnExit();
    }

    public void DoState()
    {
        if (state != State.S1) return;
        m.QuestionText.text = PlaceholderText;
        OnEnter();
    }

    protected virtual void OnEnter() { }
    protected virtual void OnExit() { }
}

public class Design_DemoTaskManager : DesignPlaceholderTaskManager
{
    // Loads the current demo dataset, as DemoTaskManager does: TV antenna receiver, and the
    // demo's full + filtered path sets. Loaded here, not in DoState, so a dataset exists before the
    // first Play press; the later design managers keep using it.
    public Design_DemoTaskManager(Main m) : base(m)
    {
        m.SetReceiverModel(Main.ReceiverModel.Antenna);
        m.SetDemoPaths(full: true, filtered: true);
    }

    protected override string PlaceholderText => "Design demo placeholder text";
}

public class Design_MaterialTaskManager : DesignPlaceholderTaskManager
{
    public Design_MaterialTaskManager(Main m) : base(m) { }
    protected override string PlaceholderText => "Design material placeholder text";

    // Paths and heatmap from materials_filtered / materials_full / materials_heatmap while this
    // manager runs; the demo's own files are put back when Next leaves it.
    private const string FILE_SET = "materials";

    protected override void OnEnter()
    {
        m.UseDemoFileSet(FILE_SET);
        DesignSceneObjects.ShowMaterialObjects(true);
    }

    protected override void OnExit()
    {
        DesignSceneObjects.ShowMaterialObjects(false);
        m.UseDemoFileSet(null);
    }
}

// Same data as the demo (demo_filtered / demo_full / demo_heatmap). The signal carries the
// message "Hello": on filtered paths it rides each particle fully opaque and is delivered at full
// opacity; full paths carry no message and deliver nothing.
public class Design_CommunicationTaskManager : DesignPlaceholderTaskManager
{
    private const string MESSAGE = "Hello";

    public Design_CommunicationTaskManager(Main m) : base(m) { }
    protected override string PlaceholderText => "Design communication placeholder text";

    protected override void OnEnter()
    {
        m.UseDemoFileSet(null);                 // the demo's files (no reload if already loaded)
        m.MessageOnFilteredPathsOnly = true;    // must precede SetMessage, which builds the labels
        // changeAlpha 1: a single arrival on a filtered path shows the message fully opaque.
        m.SetMessage(MESSAGE);
    }

    protected override void OnExit()
    {
        m.MessageOnFilteredPathsOnly = false;
        m.SetMessage("");
        m.ClearAllMessageText();
    }
}

// Interference: two phones transmit to the Router at once (uplink, baseline case).
//   - Node A: A_uplink_{filtered,full,heatmap}, message "Hello".
//   - Node B: B_uplink_{filtered,full,heatmap}_case_baseline, message "Goodbye".
// Each node keeps its own full and filtered paths; both are merged into the main animation, so
// one Play runs both and the Full / Paths / Map highlights apply to both. The two heatmaps are
// drawn as one: a receiver cell keeps the max of its current power and each arriving
// RSS_dBm_path_arrival (Main.CombineHeatmapByMax). A phone marks each transmitter and the
// antenna marks the Router. Messages ride filtered paths only, as in the communication step, and
// the two messages delivered to the Router overlap (Main.StackEndpointMessages = false).
public class Design_InterferenceTaskManager : DesignPlaceholderTaskManager
{
    private const string CASE = "baseline";

    private static readonly Main.TransmitterSource NODE_A = new Main.TransmitterSource(
        "A_uplink_filtered", "A_uplink_full", "A_uplink_heatmap", "Hello");

    private static readonly Main.TransmitterSource NODE_B = new Main.TransmitterSource(
        $"B_uplink_filtered_case_{CASE}", $"B_uplink_full_case_{CASE}", $"B_uplink_heatmap_case_{CASE}", "Goodbye");

    public Design_InterferenceTaskManager(Main m) : base(m) { }
    protected override string PlaceholderText => "Design interference placeholder text";

    protected override void OnEnter()
    {
        m.SetMessage("");                       // no shared message: each node carries its own
        m.ClearAllMessageText();
        m.MessageOnFilteredPathsOnly = true;
        m.StackEndpointMessages = false;        // "Hello" and "Goodbye" overlap at the Router

        // Markers are built during the load, so the models are set first.
        m.SetReceiverModel(Main.ReceiverModel.Antenna);      // the Router
        m.SetTransmitterModel(Main.TransmitterModel.Phone);  // phones A and B
        m.UseTransmitterSources(new[] { NODE_A, NODE_B });
    }

    protected override void OnExit()
    {
        m.ClearAllMessageText();
        m.MessageOnFilteredPathsOnly = false;
        m.StackEndpointMessages = true;
        m.SetTransmitterModel(Main.TransmitterModel.Default);
        m.UseTransmitterSources(null);          // back to the demo files
    }
}

// The scene objects only Design_MaterialTaskManager shows, and their name labels.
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

    // Called once from Main.Start: remember the objects (GameObject.Find cannot see inactive
    // ones), then hide them.
    public static void Initialize()
    {
        woodenShelf = GameObject.Find(WOODEN_SHELF);
        metalCabinet = GameObject.Find(METAL_CABINET);

        if (woodenShelf == null) Debug.LogWarning($"DesignSceneObjects: '{WOODEN_SHELF}' not found.");
        if (metalCabinet == null) Debug.LogWarning($"DesignSceneObjects: '{METAL_CABINET}' not found.");

        ShowMaterialObjects(false);
    }

    public static void ShowMaterialObjects(bool show)
    {
        if (woodenShelf != null) woodenShelf.SetActive(show);
        if (metalCabinet != null) metalCabinet.SetActive(show);

        if (woodenShelfLabel != null) Object.Destroy(woodenShelfLabel);
        if (metalCabinetLabel != null) Object.Destroy(metalCabinetLabel);

        if (!show) return;

        woodenShelfLabel = SpawnLabelAbove(woodenShelf, "Wooden Shelf", WOOD_BACKDROP);
        metalCabinetLabel = SpawnLabelAbove(metalCabinet, "Metal Cabinet", METAL_BACKDROP);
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

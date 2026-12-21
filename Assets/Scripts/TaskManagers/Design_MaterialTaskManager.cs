// The only design step that shows the "Wooden Shelf" and "Metal Cabinet" scene objects
// (DesignSceneObjects), with a camera-facing name label above each.
public class Design_MaterialTaskManager : DesignPlaceholderTaskManager
{
    public Design_MaterialTaskManager(Game game) : base(game) { }
    protected override string PlaceholderText => "Design material placeholder text";

    // Paths and heatmap from materials_filtered / materials_full / materials_heatmap while this
    // manager runs; the demo's own files are put back when Next leaves it.
    private const string FILE_SET = "materials";

    protected override void OnEnter()
    {
        data.UseDemoFileSet(FILE_SET);
        DesignSceneObjects.ShowMaterialObjects(true);
    }

    protected override void OnExit()
    {
        DesignSceneObjects.ShowMaterialObjects(false);
        data.UseDemoFileSet(null);
    }
}

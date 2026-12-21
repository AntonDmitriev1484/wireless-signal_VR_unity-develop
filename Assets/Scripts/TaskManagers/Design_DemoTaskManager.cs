public class Design_DemoTaskManager : DesignPlaceholderTaskManager
{
    // Loads the current demo dataset, as DemoTaskManager does: TV antenna receiver, and the
    // demo's full + filtered path sets. Loaded here, not in DoState, so a dataset exists before the
    // first Play press; the later design managers keep using it.
    public Design_DemoTaskManager(Game game) : base(game)
    {
        m.SetReceiverModel(Main.ReceiverModel.Antenna);
        data.SetDemoPaths(full: true, filtered: true);
    }

    protected override string PlaceholderText => "Design demo placeholder text";
}

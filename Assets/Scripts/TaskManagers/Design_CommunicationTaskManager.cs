// Same data as the demo (demo_filtered / demo_full / demo_heatmap). The signal carries the
// message "Hello": on filtered paths it rides each particle fully opaque and is delivered at full
// opacity; full paths carry no message and deliver nothing.
public class Design_CommunicationTaskManager : DesignPlaceholderTaskManager
{
    private const string MESSAGE = "Hello";

    public Design_CommunicationTaskManager(Game game) : base(game) { }
    protected override string PlaceholderText => "Design communication placeholder text";

    protected override void OnEnter()
    {
        data.UseDemoFileSet(null);                 // the demo's files (no reload if already loaded)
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

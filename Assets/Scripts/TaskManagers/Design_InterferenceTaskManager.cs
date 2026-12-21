// Interference: two phones transmit to the Router at once (uplink, baseline case).
//   - Node A: A_uplink_{filtered,full,heatmap}, message "Hello".
//   - Node B: B_uplink_{filtered,full,heatmap}_case_baseline, message "Goodbye".
// Each node keeps its own full and filtered paths; both are merged into the main animation, so
// one Play runs both and the Full / Paths / Map highlights apply to both. The two heatmaps are
// drawn as one: a receiver cell keeps the max of its current power and each arriving
// RSS_dBm_path_arrival (DataLoader.CombineHeatmapByMax). A phone marks each transmitter and the
// antenna marks the Router. Messages ride filtered paths only, as in the communication step, and
// the two messages delivered to the Router overlap (Main.StackEndpointMessages = false).
public class Design_InterferenceTaskManager : DesignPlaceholderTaskManager
{
    private const string CASE = "baseline";

    private static readonly DataLoader.TransmitterSource NODE_A = new DataLoader.TransmitterSource(
        "A_uplink_filtered", "A_uplink_full", "A_uplink_heatmap", "Hello");

    private static readonly DataLoader.TransmitterSource NODE_B = new DataLoader.TransmitterSource(
        $"B_uplink_filtered_case_{CASE}", $"B_uplink_full_case_{CASE}", $"B_uplink_heatmap_case_{CASE}", "Goodbye");

    public Design_InterferenceTaskManager(Game game) : base(game) { }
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
        data.UseTransmitterSources(new[] { NODE_A, NODE_B });
    }

    protected override void OnExit()
    {
        m.ClearAllMessageText();
        m.MessageOnFilteredPathsOnly = false;
        m.StackEndpointMessages = true;
        m.SetTransmitterModel(Main.TransmitterModel.Default);
        data.UseTransmitterSources(null);          // back to the demo files
    }
}

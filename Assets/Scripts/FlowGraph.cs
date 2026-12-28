/*
 *  FlowGraph: every state of the gameplay flow, numbered - the state ids shown in red at the top
 *  right (StateIdDisplay), for referring to a screen ("change state 17").
 *
 *  Built at Start (Game.BuildFlowGraph) from each manager's own description of its states, in
 *  chain order: the running chain first, so its first state is 0, then the other chain. A
 *  GameplayTaskManager describes the PlayManager in the scene: one state per Play step, per
 *  cutscene step, and per screen of a flow (McqFlow's Question / Explain / Correct / Wrong). The
 *  last manager of a chain also gets a Complete state.
 *
 *  Edges are what Next can lead to: the following state, or a flow's own branches. A manager
 *  reports which of its states it is on (ITaskManager.CurrentState), and IdOf turns that into
 *  the id here.
 *
 *  Written out to Trials/FlowGraph.txt on Start, and to Assets/Scripts/FLOW_GRAPH.txt from the
 *  editor (Tools > WiViz > Write Flow Graph). Ids follow the scene: adding a step renumbers the
 *  states after it.
 */

using System;
using System.Collections.Generic;
using System.Text;

public sealed class FlowGraph
{
    // A state as a manager describes it. next: the manager's own state indices Next can go to,
    // where the manager's state count means "after this manager"; null = the following state.
    public sealed class State
    {
        public readonly string label;
        public readonly int[] next;
        public State(string label, int[] next = null) { this.label = label; this.next = next; }
    }

    // A screen of an IPlayFlow, as the flow numbers them (IPlayFlow.ScreenIndex). next: indices
    // of its screens, or LEAVE for the step after the flow.
    public sealed class FlowScreen
    {
        public const int LEAVE = -1;
        public readonly string name;
        public readonly int[] next;
        public FlowScreen(string name, params int[] next) { this.name = name; this.next = next; }
    }

    // One manager in a chain.
    public sealed class Block
    {
        public Type type;
        public string label;
        public List<State> states;
    }

    public sealed class Node
    {
        public int id;
        public string manager;
        public string label;
        public readonly List<int> next = new();
    }

    private readonly List<Node> nodes = new();
    private readonly Dictionary<Type, (int start, int count)> blocks = new();
    private readonly StringBuilder text = new();

    public IReadOnlyList<Node> Nodes => nodes;

    // chains: each a list of managers in Next order, each with its states.
    public static FlowGraph Build(IEnumerable<(string name, IList<Block> managers)> chains)
    {
        FlowGraph g = new FlowGraph();
        foreach ((string name, IList<Block> managers) in chains) g.AddChain(name, managers);
        return g;
    }

    private void AddChain(string chainName, IList<Block> managers)
    {
        text.Append("== ").Append(chainName).Append(" ==\n");

        // Ids first, so an edge can point into the next manager.
        int[] starts = new int[managers.Count];
        int id = nodes.Count;
        for (int m = 0; m < managers.Count; m++)
        {
            starts[m] = id;
            id += managers[m].states.Count + (m == managers.Count - 1 ? 1 : 0);   // + Complete
        }

        for (int m = 0; m < managers.Count; m++)
        {
            Block b = managers[m];
            bool last = m == managers.Count - 1;
            int start = starts[m];
            int count = b.states.Count;
            int after = last ? start + count : starts[m + 1];   // where "after this manager" goes

            if (blocks.ContainsKey(b.type)) continue;   // a manager in two chains keeps its first ids
            blocks[b.type] = (start, count + (last ? 1 : 0));

            text.Append('\n').Append(b.label).Append("  (").Append(b.type.Name).Append(")\n");

            for (int s = 0; s < count; s++)
            {
                Node n = new Node { id = start + s, manager = b.type.Name, label = b.states[s].label };
                int[] next = b.states[s].next ?? new[] { s + 1 };
                foreach (int t in next) n.next.Add(t >= count ? after : start + t);
                nodes.Add(n);
                AppendNode(n);
            }

            if (last)
            {
                Node done = new Node { id = start + count, manager = b.type.Name, label = "Complete" };
                nodes.Add(done);
                AppendNode(done);
            }
        }
        text.Append('\n');
    }

    private void AppendNode(Node n)
    {
        text.Append(n.id.ToString().PadLeft(5)).Append("  ").Append(n.label);
        if (n.next.Count > 0) text.Append("   -> ").Append(string.Join(", ", n.next));
        text.Append('\n');
    }

    // The id of a manager's state (its CurrentState), or -1 for a manager not in the graph.
    public int IdOf(Type manager, int state)
    {
        if (manager == null || state < 0 || !blocks.TryGetValue(manager, out var b)) return -1;
        return b.start + Math.Min(state, b.count - 1);
    }

    public Node NodeOf(int id) => id >= 0 && id < nodes.Count ? nodes[id] : null;

    public override string ToString() =>
        "WiViz flow graph: state id, what is on screen ([n] = PlayManager element n), and the ids Next can lead to.\n\n" + text;
}

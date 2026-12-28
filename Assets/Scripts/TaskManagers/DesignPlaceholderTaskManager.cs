/*
 *  Design-study task managers. Next runs them in this order (Game.NextManager):
 *
 *    Design_DemoTaskManager -> Design_MaterialTaskManager -> Design_CommunicationTaskManager
 *      -> Design_InterferenceTaskManager
 *
 *  Back runs them in reverse (Game.ButtonBack -> Game.PreviousDesignManager). Each is a single
 *  placeholder state for now: fill in PlaceholderText / OnEnter / OnExit.
 */

using System.Collections.Generic;

// Single-state placeholder manager: shows its text, and finishes on the next Next.
public abstract class DesignPlaceholderTaskManager : ITaskManager
{
    private enum State { S1, END }

    private State state = State.S1;
    protected readonly Game game;
    protected readonly Main m;
    protected readonly DataLoader data;
    protected readonly GameUI ui;

    protected DesignPlaceholderTaskManager(Game game)
    {
        this.game = game;
        m = game.Main;
        data = game.Data;
        ui = game.UI;
    }

    protected abstract string PlaceholderText { get; }

    public bool IsComplete => state == State.END;

    // One state (the placeholder screen) in the flow graph.
    public int CurrentState => IsComplete ? 1 : 0;
    public static List<FlowGraph.State> DescribeStates() => new() { new FlowGraph.State("Placeholder screen") };

    public void OnAnswerSelected(int answerIdx) { }

    public void Advance()
    {
        if (state == State.END) return;
        state = State.END;
        OnExit();
    }

    // A single state, so nothing to step back through: Game.ButtonBack hands over to the previous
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
        ui.QuestionText.text = PlaceholderText;
        OnEnter();
    }

    protected virtual void OnEnter() { }
    protected virtual void OnExit() { }
}

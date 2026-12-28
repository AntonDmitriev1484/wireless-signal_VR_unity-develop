/*
 *  Common interface for the Next-button driven task managers (DemoTaskManager, Task1Manager, ...).
 *  Game holds the current manager and forwards UI button presses to it,
 *  so swapping between managers needs no special-case logic.
 */
public interface ITaskManager
{
    // Move to the state chosen by the previous DoState() call (called on Next).
    void Advance();

    // Step back to the state this manager was in before the last Advance (called on Back). A
    // manager never rewinds past its own first state - Back cannot return to an earlier lesson.
    void Back();

    // Apply the current state to the UI / visualisation.
    void DoState();

    // Called when one of the answer buttons (A=0 .. D=3) is pressed. Selection only, no commit.
    void OnAnswerSelected(int answerIdx);

    // True once the manager has reached its terminal state.
    bool IsComplete { get; }

    // Being replaced part-way (the Design Menu's Jump to, or Back between design managers): undo
    // what it set up - spawned objects, running cutscenes, shown buttons. Nothing by default.
    void Leave() { }

    // Which of its states it is on, numbered as its FlowGraph description numbers them (the
    // state count once complete). -1: not described.
    int CurrentState => -1;
}

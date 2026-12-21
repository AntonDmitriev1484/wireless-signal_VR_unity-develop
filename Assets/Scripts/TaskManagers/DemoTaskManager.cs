/*
 *  The original intro lesson (D1 .. D11): router -> TV, what a signal and its paths look like,
 *  message strength at the receiver, and the heatmap. First in the lesson chain
 *  (DemoTaskManager -> Task1Manager -> Task2Manager); not used while Game.useDesignStudyManagers.
 */

using System.Collections.Generic;

public class DemoTaskManager : ITaskManager
{
    // Listed and handled in the order they run: D1 -> D2 -> ... -> D11 -> END.
    private enum State
    {
        D1, D2, D3, D4, D5, D6, D7, D8, D9, D10, D11, END
    }

    private State state, next_state;

    private readonly Game game;
    private readonly Main m;
    private readonly DataLoader data;
    private readonly GameUI ui;
    private List<string> highlights;

    public bool IsComplete => state == State.END;

    // The demo has no MCQ; answer buttons are hidden during it.
    public void OnAnswerSelected(int answerIdx) { }

    public DemoTaskManager(Game game)
    {
        this.game = game;
        m = game.Main;
        data = game.Data;
        ui = game.UI;
        state = State.D1;
        next_state = State.D1;

        // The demo's receiver is the TV antenna. Stated explicitly rather than relying on the
        // Start() default, so the demo is correct wherever it sits in the manager chain.
        m.SetReceiverModel(Main.ReceiverModel.Antenna);

        // SetCurrentDataset calls InitParticle functions, that need to make the message text, so message text must be defined beforehhand
        data.SetDemoPaths(full: true, filtered: true);
    }

    // States already visited, most recent last. Only pushed when Advance actually moves, so
    // Back never has to step over a state that did nothing.
    private readonly List<State> history = new List<State>();

    public void Advance()
    {
        if (next_state == state) return;

        history.Add(state);
        state = next_state;
    }

    // One state back, stopping at D1 - the demo is the first manager, so there is nothing
    // before it to return to. DoState rebuilds the screen and picks next_state again.
    public void Back()
    {
        if (history.Count == 0) return;

        State previous = history[history.Count - 1];
        history.RemoveAt(history.Count - 1);

        // D7 swaps to the trimmed set alone, so anything before it has to have the starting
        // sets (full + filtered) put back. D7 itself reloads the trimmed set from DoState.
        if (previous < State.D7) data.SetDemoPaths(full: true, filtered: true);

        state = previous;
        next_state = previous;
    }


    public void DoState()
    {

        switch (state)
        {
            case State.D1:
                ui.QuestionText.text = "Demo placeholder text";

                // Maybe remove mention of 'The wave' and just refere to it as a signal only

                // Add a highlight on the TV mesh.
                game.Highlighter.SetHighlighted(game.TvObject, true);

                next_state = State.D2;
                break;
            case State.D2:

                highlights = new List<string>
                    {
                        "router"
                    };

                ui.QuestionText.text = 
                    GameUI.HighlightSubstrings("" +
                    "Your WiFi router has a cable that connects it to the internet. " +
                    "It turns the video data into a signal, and sends it out into the environment." +
                    "\n\nPress Play to see what this signal looks like.", highlights);

                game.Highlighter.SetHighlighted(game.TvObject, false);
                game.Highlighter.SetHighlighted(m.TxMarker, true);
                game.Highlighter.SetHighlighted(m.RxMarker, false);

                ui.WaitPlay();
                // Halt here
                next_state = State.D3;
                break;


            case State.D3:
                highlights = new List<string>
                    {
                        "transmits (tx)",
                        "receiver (rx)"
                    };


                ui.QuestionText.text = 
                    GameUI.HighlightSubstrings("Your router turns the video into a signal, and transmits (tx) it." +
                    "\n\nYour TV has a receiver (rx) that lets it hear that signal.", highlights);

                game.Highlighter.SetHighlighted(game.TvObject, false);
                game.Highlighter.SetHighlighted(m.TxMarker, true); 
                game.Highlighter.SetHighlighted(m.RxMarker, true);
                next_state = State.D4;
                break;
            case State.D4:
                highlights = new List<string>{"rx", "tx"};
                game.Highlighter.SetHighlighted(m.TxMarker, true);
                game.Highlighter.SetHighlighted(m.RxMarker, true);
                ui.QuestionText.text =
                    GameUI.HighlightSubstrings("Let's look at how the tx sends a message to the rx. " +
                    "\n\nWhen you press Play, the router is going to say \"Hello\" to your TV!", highlights);
                m.SetMessage("Hello");
                // Playback is the participant's: they start it with Play/Pause or Restart.

                ui.WaitPlay();
                next_state = State.D5;
                break;
            case State.D5:
                ui.QuestionText.text =
                   GameUI.HighlightSubstrings("This is how wireless communication works!" +
                   "\n\nWiFi is a kind of wireless communication where devices can access the internet by communicating with your router.", highlights);

                next_state = State.D6;
                break;
            case State.D6:
                game.Highlighter.SetHighlighted(m.TxMarker, false);
                game.Highlighter.SetHighlighted(m.RxMarker, false);
                ui.QuestionText.text = "If you press 'Rays' you can see that the signal takes multiple paths through the entire room." +
                    "\n\nIf you press Re-start, you can see how each path moves on its own through the environment.";
                ui.WaitPlay(ui.RaysButton);

                next_state = State.D7;
                break;

            case State.D7:

                ui.QuestionText.text =
                            GameUI.HighlightSubstrings("" +
                            "As you've seen, signals have a ton of paths, and interact with the entire room." +
                            "\n\nFor this study, we only show you the strongest paths in the signal.", highlights);

                // Swapping to the trimmed dataset redraws whatever is currently on screen:
                // SetCurrentDataSet tears the old ray lines down and, if the participant left
                // "Rays" on in D6, rebuilds them from the new paths. Toggling around the swap is
                // not needed - it only drew the dense set a second time before it was replaced.
                data.SetDemoPaths(full: false, filtered: true);

                ui.WaitPlay();

                next_state = State.D8;
                break;

            case State.D8:

                highlights = new List<string> { "above the receiver" };

                ui.QuestionText.text = GameUI.HighlightSubstrings("To the receiver, the signal gets stronger as more paths arrive." +
                    "\n\nWhen you play the signal, you can see how the message gets clearer and easier to read above the receiver.", highlights);
                game.Highlighter.SetHighlighted(m.TxMarker, false);
                game.Highlighter.SetHighlighted(m.RxMarker, true);


                next_state = State.D9;
                break;

            //+ " A high received signal strength is like someone talking loudly. The louder you hear someone speak - the easier it is for you to understand them.";
            case State.D9:

                ui.QuestionText.text = "Receiving a strong signal is like hearing someone talking loudly." +
                    "\n\nThe louder you hear someone speak - the easier it is for you to understand them.";
                next_state = State.D10;
                break;
            case State.D10:
                game.Highlighter.SetHighlighted(m.TxMarker, false);
                game.Highlighter.SetHighlighted(m.RxMarker, false);
                ui.QuestionText.text = 
                                                            "Some paths in the signal are stronger than others, so some parts of the room get lower signal strength." +
                                                                "\n\nPress the \'Heatmap\' button to see the signal strength in each location.";
                ui.WaitPlay(ui.HeatmapButton);
                next_state = State.D11;
                break;
            case State.D11:
                ui.QuestionText.text = "To see the signal strength of a color, check the color bar at the bottom right-hand side of this menu." +
                    "\n\nex. Red indicates a strong signal, blue indicates a weak signal.";
                next_state = State.END;
                break;
                //  "To see the signal strength of a color, check the color bar at the bottom right-hand side of this menu."
        }

    }
}

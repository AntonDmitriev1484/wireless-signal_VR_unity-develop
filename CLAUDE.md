# CLAUDE.md

## Project Overview
WiViz: a VR research app that shows how a WiFi signal travels through a room. Particles follow
ray-traced paths from a transmitter to receivers, text above the receiver grows as paths arrive,
and a heatmap shows received signal strength. Participants work through task managers (lessons
or design-study steps) driven by a Q&A panel.
[TODO: study goal, who the participants are, what is being measured]

## Tech Stack
- **Engine:** Unity 6000.0.26f1, URP. C#, a single Assembly-CSharp.
- **Input:** Input System. `Controls.cs` is generated from `Controls.inputactions`, so don't edit it.
- **Cutscenes:** Timeline 1.8 + Cinemachine 3.1 (`Unity.Cinemachine` namespace; there is no
  Cinemachine 7). The brain on the player camera is off except while a CutsceneManager runs.
- **UI:** uGUI world-space canvases (PanelMain, PanelQA) and TextMeshPro.
- **Data:** ray-path and heatmap CSVs in `Assets/Resources/` (see DataLoader's header for the layouts).
- **Logs:** `TrialLog` writes `Trials/Trial_<date>_answers.json` and `Trials/Trial_<date>_viz_usage.json`.
- [TODO: target headset / build platform, the tool that generates the CSVs]

## Architecture
Three layers, kept apart. Game → Main is one-way: Main never knows about Game or task managers.

```
Game (MonoBehaviour)                    gameplay: session state, manager chain, Next/Back/Answer
├── GameUI (plain class)                Q&A panel, WaitPlay/WaitTimer gates, menu button highlights
├── ObjectHighlighter                   highlight rings
├── SpotlightOverlay                    dims the screen except circles over chosen objects;
│                                       driven directly or by a Timeline SpotlightTrack (Spotlight/)
├── FlowGraph / StateIdDisplay           every state of both chains numbered from 0; the id on
│                                       screen in red, top right (see "State ids" below)
├── DesignMenu / DesignRecorder         researcher tools (R menu, F8 clip recorder); the R menu's
│                                       "Jump to start of" restarts any manager (Game.JumpTo)
└── CurrentTaskManager : ITaskManager   one active at a time; see TaskManagers/
      HighlightTestTaskManager -> Design_DemoTaskManager -> Design_MaterialTaskManager
        -> Design_CommunicationTaskManager -> Design_InterferenceTaskManager   (useDesignStudyManagers)
      TutorialTaskManager -> Lesson1TaskManager             (useDesignStudyManagers off; replaces
                                                            the old Demo -> Task1 -> Task2 lessons)

Main (MonoBehaviour)                    rendering only: particles, message text, heatmap,
                                        Tx/Rx markers, ray lines. Holds NO game state.
DataLoader (MonoBehaviour)              CSV parsing + what is loaded; fires DataLoaded,
                                        Main rebuilds its visuals in response.
```

- All three components sit on the `RayParticles` GameObject in `Assets/Scenes/TestScene.unity`.
- A task manager takes a `Game` and uses `game.Main`, `game.Data`, `game.UI`, `game.Highlighter`
  and `game.OptionMaterials`.
- Data flow: a manager calls `Data.SetCurrentDataSet(...)` / `SetDemoPaths(...)`. DataLoader then
  fires `DataLoaded` and Main redraws. Loading never starts playback.
- Main → Game events: `TransportPressed` (Play/Restart; it releases WaitPlay) and
  `OnAllRaysCompleted`.
- Menu buttons are found at runtime from their persistent onClick target (Main or Game), not
  wired in the Inspector.

```
Assets/Scripts/
  Game.cs  GameUI.cs  Main.cs  DataLoader.cs  RayPathSet_v2.cs
  TaskManagers/      ITaskManager + one file per manager
  Spotlight/         SpotlightOverlay, SpotlightTrack/Clip (Timeline), CutscenePlayer,
                     CutsceneManager (Inspector-authored steps), CameraCue
  Editor/            Inspector drawers (PlayManager dropdowns), Hierarchy folder icons and
                     menus; editor-only assembly
  HierarchyFolder.cs marks an empty GameObject as a Hierarchy folder (GameObject > Folder)
  PlayManager.cs     Inspector-authored running order of Play and Cutscene steps
  TaskManagerBehaviors.cs TaskManagerBehaviors a cutscene step switches on (NextAfterFull, PlayFullOnStart, ...)
  MoveTempParticles.cs  CandidateMarkers.cs  DesignSceneObjects.cs  TrialLog.cs  ...
  STUDY_FLOW.md      screen-by-screen script of the study
```

## Conventions
- One task manager per file in `TaskManagers/`. Each manager has a `State` enum, and `DoState()`
  renders the current state.
- New behaviour goes in the layer it belongs to: drawing in Main, loading in DataLoader, flow and
  text in Game or a task manager.
- [TODO: naming rules, comment style, branch/commit rules]

## Game Design Context
- Full button: full paths. Paths button: filtered (strongest) paths. Map button: heatmap. The
  buttons make a layer opaque or faded; they never hide it. The heatmap is always on. Only one
  layer is opaque at a time (radio buttons, `Main.SelectVisualization`); at start it is Full.
- Button colours: a layer that is on makes its button opaque white. Yellow means only one thing:
  press this button before Next unlocks (a WaitPlay gate).
- Colour and opacity follow path power. The colour scale's floor is fixed from `demo_filtered`.
- [TODO: what each design-study step should teach, and the correct answers that live in code]

## Common Tasks
### Add a task manager
1. Create `TaskManagers/<Name>TaskManager.cs` implementing `ITaskManager`, with a constructor
   that takes `Game`.
2. Add it to `Game.NextManager`, and also to `Game.PreviousDesignManager` for the design chain.
   Add it to its chain in `Game` (`TUTORIAL_CHAIN` / `DESIGN_CHAIN`: Jump to and state ids), with
   a static `DescribeStates()` and a `CurrentState` that index the same states. Implement
   `Leave()` if it spawns anything that must go when it is replaced part-way.
3. Give it any data files in `Assets/Resources/` and load them through `game.Data`.
4. Update `STUDY_FLOW.md`.

### Mix gameplay and cutscenes (HighlightTestTaskManager, TutorialTaskManager, Lesson1TaskManager)
Both derive from `GameplayTaskManager<PlayStep>`, which runs the steps; a new manager of this kind
declares `public enum PlayStep`, names its GameObject, and calls `LoadSteps` in its constructor.
1. Add an empty GameObject named `HighlightTest_Gameplay` (or `Tutorial_Gameplay`, `Lesson1_Gameplay`) with a
   `PlayManager` on it or on a child, and set its Task Manager dropdown to match.
2. In the PlayManager's Steps, choose Play (a step from the task manager's `PlayStep` enum) or
   Cutscene. A Cutscene step holds its own steps, with the same fields as a CutsceneManager: text,
   viewpoint, focus, transition, highlight targets, order. Steps run in list order. Highlight
   Runtime adds objects that only exist at runtime: Transmitter, Receiver, and
   FullPathParticle85/570 (that particle of demo_full, followed as it moves; the camera does not
   aim at it). That enum is saved by number too: add new members at the end.
3. Place viewpoints with GameObject > Cinemachine > Cinemachine Camera, and mark spots with
   `Assets/Objects/CameraCue.prefab`.
4. A cutscene step's Behaviors list switches on TaskManagerBehaviors for that step (TaskManagerBehaviors.cs):
   NextAfter{Full,Paths,Map,Play} lock Next until that button is pressed, NextAfter7s for 7 s
   (both together: Next waits for both); Play{Full,Paths}OnStart start the animation;
   SelectFull makes Full the selected layer. The enum is
   saved by number: add new members at the end.
5. A new Play step is a `PlayStep` member plus a `Question` entry or a case in `ShowPlay`.
   Mark the member `[EditableText]` to give its steps a Text field (passed to `ShowPlay`), and
   `[TextEntry]` to show a text box instead of the answer buttons (Next waits for text; the text
   is logged with `TrialLog.TextAnswer`).
   Any task manager with a nested `enum PlayStep` shows up in the PlayManager's dropdown.
6. A step's Data field (a Resources prefix, e.g. `materials`) loads `<prefix>_filtered/_full/_heatmap`
   as the demo data before the step starts; later steps keep it until another sets one, and Back
   reloads what the earlier step had. Empty everywhere = the manager's own data.
7. A Play step with screens of its own: return an `IPlayFlow` for it from `PlayFlowFor`
   (GameplayTaskManager.cs); Next/Back/answers go to the flow first. Multiple-choice tasks use
   `McqFlow` with an `McqTask` (TaskManagers/McqFlow.cs): text, answer key, and the data folder
   whose `<prefix>_{filtered,full,heatmap}_case_<A-D>.csv` are the options, e.g. Lesson1's
   PhoneOptimization (`phone_optimization_data/`). An McqTask moves the receiver (`optionRx`) or a
   cabinet (`cabinets`: `<folder>/unity_models/case_<X>_cabinet`), and can add an Intro / After
   screen and path highlights on Correct. In Lesson1 a step's Data may be an MCQ task's name
   (`los_creation`): it loads the room that task's question opens on.
   Static path lines (`Main.ShowMainRays`) are drawn for the filtered paths only.

### State ids
Every state has an id (red, top right in Play mode), for referring to screens. `FlowGraph` numbers
them at Start: the running chain from 0, then the other chain; one per Play step, cutscene step
and flow screen (McqFlow: Question, Correct, Wrong), plus Complete at the end of a chain.
The list with labels and Next edges: `Trials/FlowGraph.txt` (each run) or Tools > WiViz > Write
Flow Graph (`Assets/Scripts/FLOW_GRAPH.txt`, from the open scene). Ids follow the scene: adding
a step renumbers what comes after. A new flow's screens go in a `FlowScreen[]` that the
manager's `DescribeStates` returns for that step (Lesson1's `FlowScreensFor`).

### Add a dataset
[TODO: CSV naming (`<name>`, `<name>_heatmap`, `_filtered` / `_full`), where the files come from]

## What NOT to Do
- Do NOT keep game or lesson state in Main or DataLoader.
- Do NOT make RayPathSet_v2 a MonoBehaviour: it is created with `new` thousands of times.
- Do NOT save TestScene in Unity after the YAML has been edited outside the editor. Reload it
  first.
- Do NOT edit `Controls.cs`.
- Do NOT move `Assets/Resources/SpotlightOverlay.shader` out of Resources: it is found with
  `Shader.Find`, which only works in a build if the shader is included.
- Do NOT add a script referenced from the scene without a `.meta` file whose guid matches.
- [TODO: past mistakes]

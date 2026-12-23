/*
 *  CutscenePlayer: plays a Timeline in sections. A task manager maps each of its states to a time
 *  range; PlayRange runs that range and then holds on its last frame until the next call. This
 *  keeps Next/Back in charge of pacing while Timeline handles the animation (fades, easing).
 *
 *  Destroying the player destroys the graph, which clears anything its tracks were driving
 *  (see SpotlightMixer.OnPlayableDestroy).
 */

using System;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

[RequireComponent(typeof(PlayableDirector))]
public class CutscenePlayer : MonoBehaviour
{
    public PlayableDirector Director { get; private set; }

    private double stopAt = -1;
    private Action onReached;

    public static CutscenePlayer Create(string name)
    {
        GameObject go = new GameObject(name);
        go.AddComponent<PlayableDirector>();
        return go.AddComponent<CutscenePlayer>();
    }

    private void Awake()
    {
        Director = GetComponent<PlayableDirector>();
        Director.playOnAwake = false;
        Director.extrapolationMode = DirectorWrapMode.Hold;
        Director.timeUpdateMode = DirectorUpdateMode.GameTime;
    }

    // Set the timeline to play. Bindings and exposed references are set on Director by the caller
    // before the first PlayRange.
    public void Load(TimelineAsset timeline)
    {
        Director.playableAsset = timeline;
    }

    // Holds land this much before `to`. A range usually ends exactly where the next one's clips
    // start and this one's end, and Timeline counts a clip as over at its end time and as already
    // on at its start time - so holding at `to` itself would show the next section's camera, or no
    // camera at all (Cinemachine then drops back to the player's view). 1 ms is never visible.
    private const double HOLD_EARLY = 1e-3;

    // Jump to `from` and play until (just before) `to`, then hold there and call onReached.
    // from == to just shows that frame. Always played (never only evaluated while paused):
    // Cinemachine's timeline mixer ignores its clips unless the graph is playing.
    public void PlayRange(double from, double to, Action onReached = null)
    {
        stopAt = Math.Max(from, to - HOLD_EARLY);
        this.onReached = onReached;
        Director.time = from;
        Director.Play();
    }

    private void LateUpdate()
    {
        if (stopAt < 0) return;

        // A director holding at the end of its timeline stops advancing, so stop there too.
        bool atEnd = Director.playableAsset != null && Director.time >= Director.duration - 1e-6;
        if (Director.time < stopAt && !atEnd) return;

        Director.time = Math.Min(stopAt, Director.duration);
        Director.Evaluate();
        Director.Pause();
        stopAt = -1;

        Action callback = onReached;
        onReached = null;
        callback?.Invoke();
    }
}

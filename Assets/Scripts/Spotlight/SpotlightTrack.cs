/*
 *  SpotlightTrack: a Timeline track that drives a SpotlightOverlay. Bind the track to the
 *  overlay (Game.Spotlight) and add SpotlightClips.
 *
 *  Mixing, each frame (weights are summed, then clamped to 1):
 *    - the screen is dimmed by the total clip weight (no clip playing -> no dimming);
 *    - every target of every playing clip gets a circle, closed in by the total weight of the
 *      clips that list it.
 *  Summing keeps a cross-fade between two clips (the Timeline window blends overlapping clips)
 *  fully dimmed, and keeps the circle on an object listed in both clips steady, while an object
 *  only in the incoming clip closes in.
 */

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

[TrackColor(0.95f, 0.8f, 0.2f)]
[TrackClipType(typeof(SpotlightClip))]
[TrackBindingType(typeof(SpotlightOverlay))]
public class SpotlightTrack : TrackAsset
{
    public override Playable CreateTrackMixer(PlayableGraph graph, GameObject go, int inputCount) =>
        ScriptPlayable<SpotlightMixer>.Create(graph, inputCount);
}

public class SpotlightMixer : PlayableBehaviour
{
    private SpotlightOverlay overlay;
    private readonly Dictionary<GameObject, float> weights = new Dictionary<GameObject, float>();

    public override void ProcessFrame(Playable playable, FrameData info, object playerData)
    {
        overlay = playerData as SpotlightOverlay;
        if (overlay == null) return;

        float darkness = 0f;
        weights.Clear();

        for (int i = 0; i < playable.GetInputCount(); i++)
        {
            float w = playable.GetInputWeight(i);
            if (w <= 0f) continue;

            SpotlightBehaviour clip = ((ScriptPlayable<SpotlightBehaviour>)playable.GetInput(i)).GetBehaviour();
            darkness += w;
            foreach (GameObject target in clip.targets)
            {
                if (target == null) continue;
                weights[target] = (weights.TryGetValue(target, out float existing) ? existing : 0f) + w;
            }
        }

        overlay.SetState(darkness, weights);
    }

    // The director was stopped or destroyed: take the highlight down with it.
    public override void OnPlayableDestroy(Playable playable)
    {
        if (overlay != null) overlay.Clear();
    }
}

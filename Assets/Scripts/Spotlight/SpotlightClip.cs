/*
 *  SpotlightClip: one highlight on a SpotlightTrack - the GameObjects to put a circle around while
 *  the clip plays. Use the clip's Ease In to fade the dimming in and close the circles in.
 *
 *  Targets are ExposedReferences, so a timeline asset made in the Timeline window can point at
 *  scene objects through its PlayableDirector. Code that builds a timeline at runtime sets them
 *  with SetTargets.
 */

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Timeline;

[Serializable]
public class SpotlightClip : PlayableAsset, ITimelineClipAsset
{
    public ExposedReference<GameObject>[] targets = new ExposedReference<GameObject>[0];

    public ClipCaps clipCaps => ClipCaps.Blending;

    public override Playable CreatePlayable(PlayableGraph graph, GameObject owner)
    {
        ScriptPlayable<SpotlightBehaviour> playable = ScriptPlayable<SpotlightBehaviour>.Create(graph);
        IExposedPropertyTable resolver = graph.GetResolver();

        List<GameObject> resolved = new List<GameObject>();
        foreach (ExposedReference<GameObject> target in targets)
        {
            GameObject go = target.Resolve(resolver);
            if (go != null) resolved.Add(go);
        }
        playable.GetBehaviour().targets = resolved.ToArray();
        return playable;
    }

    // Point this clip at scene objects through the director that will play it.
    public void SetTargets(PlayableDirector director, IList<GameObject> objects)
    {
        targets = new ExposedReference<GameObject>[objects.Count];
        for (int i = 0; i < objects.Count; i++)
        {
            PropertyName name = new PropertyName(Guid.NewGuid().ToString());
            targets[i].exposedName = name;
            director.SetReferenceValue(name, objects[i]);
        }
    }
}

// Runtime data of one clip: its resolved targets.
public class SpotlightBehaviour : PlayableBehaviour
{
    public GameObject[] targets = new GameObject[0];
}

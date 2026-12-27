/*
 *  ParticleFollower: an invisible stand-in for one animated particle, so the spotlight (which
 *  circles GameObjects) can follow it. Each frame it moves to the particle's world position
 *  (Main.TryGetParticlePosition); its small trigger collider gives the spotlight a size, as a
 *  CameraCue's does.
 *
 *  Made at runtime by CutsceneManager for the FullPathParticle runtime targets, and destroyed with
 *  the cutscene. Not placed in scenes.
 */

using UnityEngine;

// Before SpotlightOverlay's LateUpdate, which projects the targets: the circle then sits on the
// particle's position for this frame, not the last one.
[DefaultExecutionOrder(-100)]
public class ParticleFollower : MonoBehaviour
{
    private const float RADIUS = 0.15f;
    private const int IGNORE_RAYCAST_LAYER = 2;

    private Main main;
    private int particleIndex;

    public static ParticleFollower Create(Main main, int particleIndex)
    {
        GameObject go = new GameObject($"Particle {particleIndex}") { layer = IGNORE_RAYCAST_LAYER };
        SphereCollider sphere = go.AddComponent<SphereCollider>();
        sphere.isTrigger = true;
        sphere.radius = RADIUS;

        ParticleFollower follower = go.AddComponent<ParticleFollower>();
        follower.main = main;
        follower.particleIndex = particleIndex;
        follower.Follow();
        return follower;
    }

    private void LateUpdate() => Follow();

    private void Follow()
    {
        if (main != null && main.TryGetParticlePosition(particleIndex, out Vector3 position))
            transform.position = position;
    }
}

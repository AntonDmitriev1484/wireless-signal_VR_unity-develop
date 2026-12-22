/*
 *  CameraCue: an invisible marker for a spot in the environment that is not itself a GameObject
 *  worth highlighting (a corner of the room, a patch of wall, a point in the air).
 *
 *    - No renderer, so nothing is drawn in game. In the Scene view it shows as a wire sphere.
 *    - A SphereCollider (radius 0.25, trigger, so the player walks through it) gives it a size:
 *      SpotlightOverlay sizes its circle from the collider when there is no renderer
 *      (ScreenProjection), and a cutscene camera can aim at it as a focus.
 *
 *  Prefab: Assets/Objects/CameraCue.prefab. Scale it, or change the collider radius, to cover a
 *  bigger area.
 */

using UnityEngine;

[RequireComponent(typeof(SphereCollider))]
public class CameraCue : MonoBehaviour
{
    public const float DEFAULT_RADIUS = 0.25f;

    private static readonly Color GIZMO_COLOR = new Color(1f, 0.85f, 0.1f, 1f);

    private void Reset()
    {
        SphereCollider sphere = GetComponent<SphereCollider>();
        sphere.radius = DEFAULT_RADIUS;
        sphere.isTrigger = true;
    }

    private void OnDrawGizmos()
    {
        SphereCollider sphere = GetComponent<SphereCollider>();
        if (sphere == null) return;

        Gizmos.color = GIZMO_COLOR;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireSphere(sphere.center, sphere.radius);
    }

    private void OnDrawGizmosSelected()
    {
        SphereCollider sphere = GetComponent<SphereCollider>();
        if (sphere == null) return;

        Gizmos.color = new Color(GIZMO_COLOR.r, GIZMO_COLOR.g, GIZMO_COLOR.b, 0.35f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawSphere(sphere.center, sphere.radius);
    }
}

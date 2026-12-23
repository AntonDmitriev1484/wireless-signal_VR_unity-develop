/*
 *  HierarchyFolder: marks an empty GameObject as a folder for organising the Hierarchy, e.g. the
 *  Cinemachine cameras and CameraCues of a cutscene. The Hierarchy shows it with a folder icon
 *  (Editor/HierarchyFolderEditor.cs).
 *
 *  Create one with GameObject > Folder (or right-click in the Hierarchy), or select objects and
 *  use GameObject > Group Into Folder.
 *
 *  A folder starts at the origin with no rotation or scale, so its children's local positions are
 *  their world positions and moving objects in or out of it never shifts them. Its Inspector
 *  warns if it has been moved, with a button to put it back without moving its children.
 *
 *  Nothing runs at runtime: no Update, no other components. GameObject.Find still finds objects
 *  inside a folder by name.
 */

using UnityEngine;

[DisallowMultipleComponent]
[AddComponentMenu("Layout/Hierarchy Folder")]
public class HierarchyFolder : MonoBehaviour
{
    // When the component is added: start at the origin.
    private void Reset()
    {
        if (transform.childCount > 0) return;   // added to an existing parent: leave its children be
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;
        transform.localScale = Vector3.one;
    }
}

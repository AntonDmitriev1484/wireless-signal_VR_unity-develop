/*
 *  Editor side of HierarchyFolder:
 *    - a folder icon in the Hierarchy in place of the GameObject icon (empty / full, greyed out
 *      when inactive);
 *    - GameObject > Folder: a new folder under the clicked object (or at the scene root);
 *    - GameObject > Group Into Folder: the selected objects moved into a new folder, keeping
 *      their world positions;
 *    - the folder's Inspector: a note, and a warning with a fix if the folder has been moved.
 *
 *  Cost: the Hierarchy callback runs for each visible row on each repaint, so it only looks the
 *  row's object up and checks for the component. No asset loads, no searches.
 */

using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class HierarchyFolderGUI
{
    private const float ICON = 16f;

    private static readonly Color BG_DARK = new(0.219f, 0.219f, 0.219f);
    private static readonly Color BG_LIGHT = new(0.784f, 0.784f, 0.784f);
    private static readonly Color SELECTED_DARK = new(0.172f, 0.365f, 0.529f);
    private static readonly Color SELECTED_LIGHT = new(0.227f, 0.447f, 0.690f);

    private static GUIContent folderIcon, emptyIcon;

    static HierarchyFolderGUI()
    {
        EditorApplication.hierarchyWindowItemOnGUI += OnHierarchyItem;
    }

    private static void OnHierarchyItem(int instanceID, Rect row)
    {
        if (Event.current.type != EventType.Repaint) return;
        if (EditorUtility.InstanceIDToObject(instanceID) is not GameObject go) return;
        if (!go.TryGetComponent(out HierarchyFolder _)) return;

        folderIcon ??= EditorGUIUtility.IconContent("Folder Icon");
        emptyIcon ??= EditorGUIUtility.IconContent("FolderEmpty Icon");

        // Cover the GameObject icon with the row's background, then draw the folder over it.
        Rect icon = new Rect(row.x, row.y + (row.height - ICON) * 0.5f, ICON, ICON);
        bool selected = Selection.Contains(instanceID);
        bool dark = EditorGUIUtility.isProSkin;
        EditorGUI.DrawRect(icon, selected ? (dark ? SELECTED_DARK : SELECTED_LIGHT) : (dark ? BG_DARK : BG_LIGHT));

        Color previous = GUI.color;
        if (!go.activeInHierarchy) GUI.color = new Color(1f, 1f, 1f, 0.5f);
        GUI.DrawTexture(icon, (go.transform.childCount > 0 ? folderIcon : emptyIcon).image, ScaleMode.ScaleToFit);
        GUI.color = previous;
    }

    // ---- Menu items ------------------------------------------------------------------------------

    [MenuItem("GameObject/Folder", false, 0)]
    private static void CreateFolder(MenuCommand command)
    {
        // From the Hierarchy's context menu this runs once per selected object: make one folder.
        if (command.context != null && Selection.objects.Length > 1 && command.context != Selection.objects[0]) return;

        GameObject folder = NewFolder("Folder");
        if (command.context is GameObject parent)
            GameObjectUtility.SetParentAndAlign(folder, parent);
        Undo.RegisterCreatedObjectUndo(folder, "Create Folder");
        Selection.activeGameObject = folder;
    }

    [MenuItem("GameObject/Group Into Folder", false, 0)]
    private static void GroupIntoFolder(MenuCommand command)
    {
        // From the Hierarchy's context menu this runs once per selected object: act only once.
        if (command.context != null && Selection.objects.Length > 1 && command.context != Selection.objects[0]) return;

        Transform[] selected = Selection.GetTransforms(SelectionMode.TopLevel | SelectionMode.Editable);
        if (selected.Length == 0) return;

        // The folder goes where the first selected object (in Hierarchy order) was.
        Transform first = selected.OrderBy(t => t.GetSiblingIndex()).First();
        Transform parent = first.parent;
        int siblingIndex = first.GetSiblingIndex();

        GameObject folder = NewFolder("Folder");
        if (parent != null) folder.transform.SetParent(parent, false);
        else UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(folder, first.gameObject.scene);
        Undo.RegisterCreatedObjectUndo(folder, "Group Into Folder");
        folder.transform.SetSiblingIndex(siblingIndex);

        foreach (Transform t in selected.OrderBy(t => t.GetSiblingIndex()))
            Undo.SetTransformParent(t, folder.transform, "Group Into Folder");   // keeps world pose

        Selection.activeGameObject = folder;
        EditorGUIUtility.PingObject(folder);
    }

    [MenuItem("GameObject/Group Into Folder", true)]
    private static bool CanGroupIntoFolder() =>
        Selection.GetTransforms(SelectionMode.TopLevel | SelectionMode.Editable).Length > 0;

    private static GameObject NewFolder(string folderName)
    {
        GameObject folder = new GameObject(folderName);
        folder.AddComponent<HierarchyFolder>();
        return folder;
    }
}

[CustomEditor(typeof(HierarchyFolder))]
public class HierarchyFolderEditor : Editor
{
    public override void OnInspectorGUI()
    {
        HierarchyFolder folder = (HierarchyFolder)target;
        Transform t = folder.transform;

        EditorGUILayout.HelpBox("Folder for organising the Hierarchy. Put objects inside it; it has no effect in game.", MessageType.None);

        bool atOrigin = t.localPosition == Vector3.zero && t.localRotation == Quaternion.identity && t.localScale == Vector3.one;
        if (!atOrigin)
        {
            EditorGUILayout.HelpBox("This folder has been moved, rotated or scaled, so its contents are offset with it.", MessageType.Warning);
            if (GUILayout.Button("Reset folder (contents stay where they are)")) ResetKeepingChildren(t);
        }

        if (t.GetComponents<Component>().Length > 2)
            EditorGUILayout.HelpBox("A folder should hold no other components.", MessageType.Info);
    }

    private static void ResetKeepingChildren(Transform folder)
    {
        List<Transform> children = new();
        foreach (Transform child in folder) children.Add(child);

        Undo.RecordObjects(children.Cast<Object>().Append(folder).ToArray(), "Reset Folder");
        var poses = children.Select(c => (c.position, c.rotation, c.lossyScale)).ToList();

        folder.localPosition = Vector3.zero;
        folder.localRotation = Quaternion.identity;
        folder.localScale = Vector3.one;

        for (int i = 0; i < children.Count; i++)
        {
            children[i].SetPositionAndRotation(poses[i].position, poses[i].rotation);
            // Exact while the folder's parents are unscaled; otherwise as near as local scale allows.
            Vector3 parentScale = folder.lossyScale;
            children[i].localScale = new Vector3(
                poses[i].lossyScale.x / parentScale.x, poses[i].lossyScale.y / parentScale.y, poses[i].lossyScale.z / parentScale.z);
        }
    }
}

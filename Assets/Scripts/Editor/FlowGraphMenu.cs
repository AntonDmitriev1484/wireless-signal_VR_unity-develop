/*
 *  Tools > WiViz > Write Flow Graph: writes Assets/Scripts/FLOW_GRAPH.txt - every state id
 *  (the red number at the top right in Play mode) and what it shows - from the open scene's
 *  PlayManagers, without entering Play mode. Numbered as a run would number them: the chain
 *  Game's useDesignStudyManagers picks comes first.
 */

using System.IO;
using UnityEditor;
using UnityEngine;

public static class FlowGraphMenu
{
    private const string OUTPUT = "Assets/Scripts/FLOW_GRAPH.txt";

    [MenuItem("Tools/WiViz/Write Flow Graph")]
    private static void Write()
    {
        bool designFirst = false;
        Game game = Object.FindFirstObjectByType<Game>();
        if (game != null)
        {
            SerializedProperty p = new SerializedObject(game).FindProperty("useDesignStudyManagers");
            if (p != null) designFirst = p.boolValue;
        }
        else
        {
            Debug.LogWarning("FlowGraphMenu: no Game in the open scene; numbering the tutorial chain first.");
        }

        FlowGraph graph = Game.BuildFlowGraph(designFirst);
        File.WriteAllText(OUTPUT, graph.ToString());
        AssetDatabase.ImportAsset(OUTPUT);
        EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<TextAsset>(OUTPUT));
        Debug.Log($"Flow graph written to {OUTPUT} ({graph.Nodes.Count} states).");
    }
}

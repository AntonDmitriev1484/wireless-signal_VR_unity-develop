/*
 *  Inspector drawers for PlayManager:
 *    - the taskManager field: a dropdown of the task managers that define Play steps;
 *    - each GameplayStep: Play / Cutscene, then either a dropdown of that task manager's Play
 *      steps (with the member's [Tooltip] shown underneath) or the cutscene's own fields
 *      (steps, onFinish, finishTransition), drawn as on a CutsceneManager.
 *
 *  Editor only (an Editor folder, so it is left out of builds).
 */

using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

[CustomPropertyDrawer(typeof(PlayStepProviderAttribute))]
public class PlayStepProviderDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        string[] names = PlayManager.Providers().Select(t => t.Name).ToArray();
        int index = Array.IndexOf(names, property.stringValue);

        string[] shown = index >= 0 || string.IsNullOrEmpty(property.stringValue)
            ? names
            : names.Append($"{property.stringValue} (missing)").ToArray();
        if (index < 0 && !string.IsNullOrEmpty(property.stringValue)) index = shown.Length - 1;

        EditorGUI.BeginProperty(position, label, property);
        int chosen = EditorGUI.Popup(position, label.text, index, shown);
        if (chosen != index && chosen >= 0 && chosen < names.Length) property.stringValue = names[chosen];
        EditorGUI.EndProperty();
    }
}

[CustomPropertyDrawer(typeof(GameplayStep))]
public class GameplayStepDrawer : PropertyDrawer
{
    private static float Line => EditorGUIUtility.singleLineHeight;
    private static float Gap => EditorGUIUtility.standardVerticalSpacing;

    private static readonly string[] CUTSCENE_FIELDS =
    {
        nameof(GameplayStep.cutsceneSteps), nameof(GameplayStep.onFinish), nameof(GameplayStep.finishTransition),
    };

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        float h = Line * 2 + Gap * 2;   // header, kind
        if (IsPlay(property))
        {
            h += Line;
            if (Description(property) != null) h += Gap + HelpHeight(Description(property));
        }
        else
        {
            foreach (string field in CUTSCENE_FIELDS)
                h += EditorGUI.GetPropertyHeight(property.FindPropertyRelative(field), true) + Gap;
        }
        return h;
    }

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        EditorGUI.BeginProperty(position, label, property);

        Rect row = new Rect(position.x, position.y, position.width, Line);
        EditorGUI.LabelField(row, $"{label.text}: {Summary(property)}", EditorStyles.boldLabel);

        EditorGUI.indentLevel++;
        row.y += Line + Gap;
        EditorGUI.PropertyField(row, property.FindPropertyRelative(nameof(GameplayStep.kind)));

        row.y += Line + Gap;
        if (IsPlay(property))
        {
            DrawPlayPopup(row, property);

            string description = Description(property);
            if (description != null)
            {
                Rect help = new Rect(position.x, row.y + Line + Gap, position.width, HelpHeight(description));
                EditorGUI.HelpBox(EditorGUI.IndentedRect(help), description, MessageType.None);
            }
        }
        else
        {
            foreach (string field in CUTSCENE_FIELDS)
            {
                SerializedProperty child = property.FindPropertyRelative(field);
                row.height = EditorGUI.GetPropertyHeight(child, true);
                EditorGUI.PropertyField(row, child, true);
                row.y += row.height + Gap;
            }
        }
        EditorGUI.indentLevel--;

        EditorGUI.EndProperty();
    }

    private static void DrawPlayPopup(Rect row, SerializedProperty step)
    {
        SerializedProperty play = step.FindPropertyRelative(nameof(GameplayStep.play));
        Type playEnum = PlayEnum(step);
        if (playEnum == null)
        {
            EditorGUI.LabelField(row, "Play", "Pick a Task Manager with Play steps above");
            return;
        }

        string[] names = Enum.GetNames(playEnum);
        int index = Array.IndexOf(names, play.stringValue);
        string[] shown = names;
        if (index < 0)
        {
            shown = names.Append(string.IsNullOrEmpty(play.stringValue) ? "(choose)" : $"{play.stringValue} (missing)").ToArray();
            index = shown.Length - 1;
        }

        int chosen = EditorGUI.Popup(row, "Play", index, shown);
        if (chosen != index && chosen < names.Length) play.stringValue = names[chosen];
    }

    private static bool IsPlay(SerializedProperty step) =>
        step.FindPropertyRelative(nameof(GameplayStep.kind)).enumValueIndex == (int)GameplayStepKind.Play;

    private static Type PlayEnum(SerializedProperty step)
    {
        SerializedProperty taskManager = step.serializedObject.FindProperty(nameof(PlayManager.taskManager));
        return taskManager != null ? PlayManager.PlayStepEnum(taskManager.stringValue) : null;
    }

    // The [Tooltip] on the chosen PlayStep member, if any.
    private static string Description(SerializedProperty step)
    {
        Type playEnum = PlayEnum(step);
        string play = step.FindPropertyRelative(nameof(GameplayStep.play)).stringValue;
        if (playEnum == null || string.IsNullOrEmpty(play)) return null;

        FieldInfo member = playEnum.GetField(play, BindingFlags.Public | BindingFlags.Static);
        return member?.GetCustomAttribute<TooltipAttribute>()?.tooltip;
    }

    private static string Summary(SerializedProperty step)
    {
        if (IsPlay(step))
        {
            string play = step.FindPropertyRelative(nameof(GameplayStep.play)).stringValue;
            return string.IsNullOrEmpty(play) ? "Play" : $"Play - {play}";
        }
        int count = step.FindPropertyRelative(nameof(GameplayStep.cutsceneSteps)).arraySize;
        return $"Cutscene - {count} step{(count == 1 ? "" : "s")}";
    }

    private static float HelpHeight(string text) =>
        Mathf.Max(Line, EditorStyles.helpBox.CalcHeight(new GUIContent(text), EditorGUIUtility.currentViewWidth - 60));
}

/*
 *  Inspector drawers for PlayManager:
 *    - the taskManager field: a dropdown of the task managers that define Play steps, with a
 *      warning (and a fix button) when it does not match the task manager that will actually run
 *      this PlayManager - found from the GameObject's name (or a parent's) and the managers'
 *      GAMEPLAY_OBJECT constants;
 *    - each GameplayStep: a foldout titled with a summary ("Element 2: Play - FreeRoam"), then
 *      Play / Cutscene, Data, and either a dropdown of the task manager's Play steps (with the member's
 *      [Tooltip] underneath) or the cutscene's own fields (steps, onFinish, finishTransition),
 *      drawn as on a CutsceneManager.
 *
 *  Built with UI Toolkit (CreatePropertyGUI), not IMGUI: the elements are made once and only the
 *  ones whose values change are updated. An IMGUI drawer re-measured and redrew every step - and
 *  every nested cutscene step inside it - on each repaint, which made the editor crawl once a
 *  PlayManager held a few cutscenes. Changes are picked up with TrackPropertyValue on the few
 *  fields the layout depends on (kind, play, the cutscene's step count, the task manager).
 *
 *  The reflection lookups (task managers, their PlayStep enums, member tooltips) are cached in
 *  PlayStepCache; the answers only change when scripts recompile, which reloads the domain and so
 *  clears the cache.
 *
 *  Editor only (an Editor folder, so it is left out of builds).
 */

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

internal static class PlayStepCache
{
    private static string[] providerNames;
    private static readonly Dictionary<string, Type> enums = new();
    private static readonly Dictionary<Type, List<string>> names = new();
    private static readonly Dictionary<(Type, string), string> tooltips = new();

    public static string[] ProviderNames => providerNames ??= PlayManager.Providers().Select(t => t.Name).ToArray();

    // GAMEPLAY_OBJECT name -> the task manager that runs the PlayManager on (or under) it.
    private static Dictionary<string, string> runners;

    public static string RunnerFor(Transform transform)
    {
        runners ??= PlayManager.Providers()
            .Select(t => (t.Name, field: t.GetField("GAMEPLAY_OBJECT", BindingFlags.Public | BindingFlags.Static)))
            .Where(x => x.field != null && x.field.IsLiteral && x.field.FieldType == typeof(string))
            .GroupBy(x => (string)x.field.GetRawConstantValue())
            .ToDictionary(g => g.Key, g => g.First().Name);

        // The task managers find the object by name, then the PlayManager on it or under it.
        for (Transform t = transform; t != null; t = t.parent)
            if (runners.TryGetValue(t.name, out string runner)) return runner;
        return null;
    }

    public static Type PlayStepEnum(string taskManager)
    {
        taskManager ??= "";
        if (!enums.TryGetValue(taskManager, out Type type))
            enums[taskManager] = type = PlayManager.PlayStepEnum(taskManager);
        return type;
    }

    public static List<string> Names(Type playEnum)
    {
        if (playEnum == null) return new List<string>();
        if (!names.TryGetValue(playEnum, out List<string> list))
            names[playEnum] = list = Enum.GetNames(playEnum).ToList();
        return list;
    }

    private static readonly Dictionary<(Type, string), bool> editableText = new();

    // Whether the member is marked [EditableText], so its steps get a Text field.
    public static bool HasEditableText(Type playEnum, string member)
    {
        if (playEnum == null || string.IsNullOrEmpty(member)) return false;
        if (!editableText.TryGetValue((playEnum, member), out bool editable))
        {
            FieldInfo field = playEnum.GetField(member, BindingFlags.Public | BindingFlags.Static);
            editableText[(playEnum, member)] = editable = field != null && field.IsDefined(typeof(EditableTextAttribute));
        }
        return editable;
    }

    public static string Tooltip(Type playEnum, string member)
    {
        if (playEnum == null || string.IsNullOrEmpty(member)) return null;
        if (!tooltips.TryGetValue((playEnum, member), out string tooltip))
        {
            FieldInfo field = playEnum.GetField(member, BindingFlags.Public | BindingFlags.Static);
            tooltips[(playEnum, member)] = tooltip = field?.GetCustomAttribute<TooltipAttribute>()?.tooltip;
        }
        return tooltip;
    }
}

[CustomPropertyDrawer(typeof(PlayStepProviderAttribute))]
public class PlayStepProviderDrawer : PropertyDrawer
{
    public override VisualElement CreatePropertyGUI(SerializedProperty property)
    {
        SerializedProperty taskManager = property.Copy();
        VisualElement root = new VisualElement();

        DropdownField field = new DropdownField(property.displayName, PlayStepCache.ProviderNames.ToList(), property.stringValue)
        {
            bindingPath = property.propertyPath,
            tooltip = property.tooltip,
        };
        field.AddToClassList(BaseField<string>.alignedFieldUssClassName);
        root.Add(field);

        // Which task manager will run this PlayManager, from where it sits in the scene.
        Component owner = property.serializedObject.targetObject as Component;
        string runner = owner != null ? PlayStepCache.RunnerFor(owner.transform) : null;

        HelpBox mismatch = new HelpBox("", HelpBoxMessageType.Warning);
        Button fix = new Button(() =>
        {
            taskManager.stringValue = runner;
            taskManager.serializedObject.ApplyModifiedProperties();
        }) { text = $"Use {runner}" };
        mismatch.Add(fix);
        root.Add(mismatch);

        void Refresh()
        {
            bool wrong = runner != null && taskManager.stringValue != runner;
            mismatch.text = wrong
                ? $"{runner} runs this PlayManager (it is on '{owner.name}' or under it), but its steps are being picked from {taskManager.stringValue}. Steps that {runner} does not have are skipped."
                : "";
            mismatch.style.display = wrong ? DisplayStyle.Flex : DisplayStyle.None;
        }

        root.TrackPropertyValue(taskManager, _ => Refresh());
        Refresh();
        return root;
    }
}

[CustomPropertyDrawer(typeof(GameplayStep))]
public class GameplayStepDrawer : PropertyDrawer
{
    public override VisualElement CreatePropertyGUI(SerializedProperty property)
    {
        SerializedProperty step = property.Copy();
        SerializedProperty kind = property.FindPropertyRelative(nameof(GameplayStep.kind));
        SerializedProperty play = property.FindPropertyRelative(nameof(GameplayStep.play));
        SerializedProperty cutsceneSteps = property.FindPropertyRelative(nameof(GameplayStep.cutsceneSteps));
        SerializedProperty cutsceneCount = property.FindPropertyRelative(nameof(GameplayStep.cutsceneSteps) + ".Array.size");
        SerializedProperty taskManager = property.serializedObject.FindProperty(nameof(PlayManager.taskManager));
        string elementName = property.displayName;

        Foldout foldout = new Foldout { value = property.isExpanded };
        foldout.RegisterValueChangedCallback(e =>
        {
            if (e.target == foldout) step.isExpanded = e.newValue;   // ignore changes bubbling up from fields inside
        });

        foldout.Add(new PropertyField(kind));
        foldout.Add(new PropertyField(property.FindPropertyRelative(nameof(GameplayStep.data))));

        // ---- Play
        VisualElement playGroup = new VisualElement();
        DropdownField playField = new DropdownField("Play") { bindingPath = play.propertyPath, tooltip = play.tooltip };
        playField.AddToClassList(BaseField<string>.alignedFieldUssClassName);
        HelpBox description = new HelpBox("", HelpBoxMessageType.None);
        PropertyField textField = new PropertyField(property.FindPropertyRelative(nameof(GameplayStep.text)));
        playGroup.Add(playField);
        playGroup.Add(description);
        playGroup.Add(textField);
        foldout.Add(playGroup);

        // ---- Cutscene
        VisualElement cutsceneGroup = new VisualElement();
        cutsceneGroup.Add(new PropertyField(cutsceneSteps));
        cutsceneGroup.Add(new PropertyField(property.FindPropertyRelative(nameof(GameplayStep.onFinish))));
        cutsceneGroup.Add(new PropertyField(property.FindPropertyRelative(nameof(GameplayStep.finishTransition))));
        foldout.Add(cutsceneGroup);

        void Refresh()
        {
            bool isPlay = kind.enumValueIndex == (int)GameplayStepKind.Play;
            playGroup.style.display = isPlay ? DisplayStyle.Flex : DisplayStyle.None;
            cutsceneGroup.style.display = isPlay ? DisplayStyle.None : DisplayStyle.Flex;

            Type playEnum = PlayStepCache.PlayStepEnum(taskManager?.stringValue);
            List<string> choices = PlayStepCache.Names(playEnum);
            playField.choices = choices;

            string value = play.stringValue;
            string text = null;
            HelpBoxMessageType type = HelpBoxMessageType.None;
            if (playEnum == null)
            {
                text = "Pick a Task Manager with Play steps above.";
                type = HelpBoxMessageType.Warning;
            }
            else if (string.IsNullOrEmpty(value))
            {
                text = "Choose a Play step.";
                type = HelpBoxMessageType.Info;
            }
            else if (!choices.Contains(value))
            {
                text = $"'{value}' is not a Play step of {taskManager.stringValue}; this step will be skipped.";
                type = HelpBoxMessageType.Warning;
            }
            else
            {
                text = PlayStepCache.Tooltip(playEnum, value);
            }
            bool editable = PlayStepCache.HasEditableText(playEnum, value);
            textField.style.display = editable ? DisplayStyle.Flex : DisplayStyle.None;

            description.text = text ?? "";
            description.messageType = type;
            description.style.display = text != null ? DisplayStyle.Flex : DisplayStyle.None;

            int count = cutsceneCount.intValue;
            foldout.text = isPlay
                ? $"{elementName}: Play{(string.IsNullOrEmpty(value) ? "" : $" - {value}")}"
                : $"{elementName}: Cutscene - {count} step{(count == 1 ? "" : "s")}";
        }

        foldout.TrackPropertyValue(kind, _ => Refresh());
        foldout.TrackPropertyValue(play, _ => Refresh());
        foldout.TrackPropertyValue(cutsceneCount, _ => Refresh());
        if (taskManager != null) foldout.TrackPropertyValue(taskManager, _ => Refresh());
        Refresh();

        return foldout;
    }
}

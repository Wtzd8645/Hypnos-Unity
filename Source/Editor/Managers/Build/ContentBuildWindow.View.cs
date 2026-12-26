using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blanketmen.Hypnos.Editor.Build
{
    internal sealed partial class ContentBuildWindow
    {
        private const string VisualTreePath = "Packages/com.blanketmen.hypnos/Resource/Editor/ContentBuildWindow.uxml";

        private static Label CreateLabel(string name, string text)
        {
            return new Label(text) { name = name, enableRichText = false };
        }

        private Label editionTitle;
        private VisualElement actions;
        private VisualElement issues;
        private Foldout report;
        private Label heading;
        private VisualElement files;

        private void CreateView()
        {
            rootVisualElement.Clear();
            AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(VisualTreePath).CloneTree(rootVisualElement);
            editionTitle = rootVisualElement.Q<Label>("Title_Edition");
            editionTitle.enableRichText = false;
            actions = rootVisualElement.Q("Toolbar_Content");
            actions.Q<Button>("Button_Refresh").clicked += OnRefreshClick;
            actions.Q<Button>("Button_BuildContent").clicked += OnBuildClick;
            report = rootVisualElement.Q<Foldout>("Panel_Report");
            issues = rootVisualElement.Q("List_Issues");
            heading = rootVisualElement.Q<Label>("Heading_Files");
            files = rootVisualElement.Q("List_Files");
            ResetView();
        }

        private void ResetView()
        {
            editionTitle.text = edition == null ? "Select an edition in Build Editor." : $"{edition.id} · {edition.name} · {edition.platform}";
            actions.SetEnabled(edition != null);
            rootVisualElement.Q<ScrollView>("ScrollView_Content").scrollOffset = Vector2.zero;
            report.Clear();
            report.style.display = DisplayStyle.None;
            issues.Clear();
            heading.text = "";
            files.Clear();
        }

        private void ShowIssues(IReadOnlyList<ContentIssue> errors, IReadOnlyList<ContentIssue> warnings)
        {
            foreach (ContentIssue issue in errors)
            {
                AddIssue(issue.ToString(), HelpBoxMessageType.Error);
            }
            foreach (ContentIssue issue in warnings)
            {
                AddIssue(issue.ToString(), HelpBoxMessageType.Warning);
            }
        }

        private void ShowError(string message, Exception error)
        {
            AddIssue($"{message}\n{error.GetBaseException().Message}", HelpBoxMessageType.Error);
            Debug.LogException(error);
        }

        private void AddIssue(string message, HelpBoxMessageType type)
        {
            issues.Add(new HelpBox(message, type) { name = $"Message_{issues.childCount + 1}" });
        }

        private void ShowReport(string[] lines, bool isExpanded)
        {
            report.style.display = DisplayStyle.Flex;
            report.value = isExpanded;
            for (int i = 0; i < lines.Length; ++i)
            {
                report.Add(CreateLabel($"Value_{i + 1}", lines[i]));
            }
        }

        private void ShowFiles(ContentPlan plan)
        {
            heading.text = $"Planned files ({plan.Units.Count}) · Assets ({plan.Assets.Count})";
            foreach (BundlingUnit unit in plan.Units)
            {
                VisualElement item = new VisualElement { name = $"Item_{files.childCount + 1}" };
                string key = string.IsNullOrEmpty(unit.Key) ? unit.GroupName : $"{unit.GroupName}/{unit.Key}";
                Label file = CreateLabel("Heading_File", $"{key} · {unit.Kind}");
                file.AddToClassList("file-heading");
                item.Add(file);
                string tags = unit.Tags.Count == 0 ? "None" : string.Join(", ", unit.Tags);
                item.Add(CreateLabel("Value_Settings", $"Built in: {(unit.IsBuiltIn ? "Yes" : "No")}    Tags: {tags}"));
                for (int i = 0; i < unit.Assets.Count; ++i)
                {
                    item.Add(CreateLabel($"Value_AssetId{i + 1}", unit.Assets[i].AssetId));
                }
                files.Add(item);
            }
        }
    }
}

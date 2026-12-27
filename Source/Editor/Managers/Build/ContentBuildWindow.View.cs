using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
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

        private static VisualElement CreateProfileItem()
        {
            VisualElement item = new VisualElement();
            item.AddToClassList("profile");
            VisualElement header = new VisualElement { name = "Container_Header" };
            header.AddToClassList("row");
            Label name = CreateLabel("Value_Name", "");
            name.AddToClassList("fill");
            header.Add(name);
            header.Add(CreateLabel("Badge_Active", "Active"));
            item.Add(header);
            item.Add(CreateLabel("Value_Config", ""));
            return item;
        }

        private static void SetVisible(VisualElement element, bool isVisible)
        {
            element.style.display = isVisible ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private static void AddMessage(VisualElement list, string message, HelpBoxMessageType type)
        {
            list.Add(new HelpBox(message, type) { name = $"Message_{list.childCount + 1}" });
        }

        private static void AddIssues(VisualElement list, IReadOnlyList<ContentIssue> errors, IReadOnlyList<ContentIssue> warnings)
        {
            foreach (ContentIssue issue in errors)
            {
                AddMessage(list, issue.ToString(), HelpBoxMessageType.Error);
            }
            foreach (ContentIssue issue in warnings)
            {
                AddMessage(list, issue.ToString(), HelpBoxMessageType.Warning);
            }
        }

        private static void ShowError(VisualElement list, string message, Exception error)
        {
            AddMessage(list, $"{message}\n{error.GetBaseException().Message}", HelpBoxMessageType.Error);
            Debug.LogException(error);
        }

        private ListView profileList;

        private ScrollView scrollView;
        private Label profileTitle;
        private Label profilePath;

        private ObjectField configField;
        private Button removeConfigButton;
        private HelpBox sharedMessage;

        private VisualElement groupsPanel;
        private ListView groupList;
        private ContentBuildConfig shownConfig;

        private Label platform;
        private Button setActiveButton;
        private Button refreshButton;
        private Button buildButton;
        private Label buildHint;
        private VisualElement messages;

        private Foldout report;

        private VisualElement previewPanel;
        private VisualElement issues;
        private Label filesHeading;
        private VisualElement files;

        private void CreateView()
        {
            rootVisualElement.Clear();
            AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(VisualTreePath).CloneTree(rootVisualElement);
            shownConfig = null;

            profileList = rootVisualElement.Q<ListView>("List_BuildProfiles");
            profileList.makeItem = CreateProfileItem;
            profileList.bindItem = BindProfileItem;
            profileList.selectionChanged += OnProfileSelected;

            scrollView = rootVisualElement.Q<ScrollView>("ScrollView_BuildProfile");
            profileTitle = scrollView.Q<Label>("Title_BuildProfile");
            profileTitle.enableRichText = false;
            profilePath = scrollView.Q<Label>("Value_Path");
            profilePath.enableRichText = false;

            configField = scrollView.Q<ObjectField>("Input_Config");
            configField.objectType = typeof(ContentBuildConfig);
            configField.allowSceneObjects = false;
            configField.RegisterValueChangedCallback(OnConfigChanged);
            scrollView.Q<Button>("Button_CreateConfig").clicked += OnCreateConfigClick;
            removeConfigButton = scrollView.Q<Button>("Button_RemoveConfig");
            removeConfigButton.clicked += OnRemoveConfigClick;
            sharedMessage = scrollView.Q<HelpBox>("Message_SharedConfig");

            groupsPanel = scrollView.Q("Panel_Groups");
            groupList = groupsPanel.Q<ListView>("List_Groups");

            platform = scrollView.Q<Label>("Value_Platform");
            setActiveButton = scrollView.Q<Button>("Button_SetActive");
            setActiveButton.clicked += OnSetActiveClick;
            refreshButton = scrollView.Q<Button>("Button_Refresh");
            refreshButton.clicked += OnRefreshClick;
            buildButton = scrollView.Q<Button>("Button_BuildContent");
            buildButton.clicked += OnBuildClick;
            buildHint = scrollView.Q<Label>("Hint_Build");
            messages = scrollView.Q("List_Messages");

            report = scrollView.Q<Foldout>("Panel_Report");

            previewPanel = scrollView.Q("Panel_Preview");
            issues = previewPanel.Q("List_Issues");
            filesHeading = previewPanel.Q<Label>("Heading_Files");
            files = previewPanel.Q("List_Files");
        }

        private void BindProfileItem(VisualElement element, int index)
        {
            ProfileItem item = profiles[index];
            element.name = $"Item_{index + 1}";
            element.tooltip = item.Path;
            element.Q<Label>("Value_Name").text = item.Content.ProfileName;
            SetVisible(element.Q("Badge_Active"), item.IsActive);
            element.Q<Label>("Value_Config").text = item.Content.HasConfig ? item.Content.Config.name : "No content build config";
        }

        private void ShowProfiles()
        {
            SetVisible(profileList, profiles.Count != 0);
            SetVisible(rootVisualElement.Q("Hint_NoBuildProfiles"), profiles.Count == 0);
            profileList.itemsSource = profiles;
            profileList.RefreshItems();
            int index = profiles.FindIndex(item => item.Profile == selectedProfile);
            profileList.SetSelectionWithoutNotify(index < 0 ? Array.Empty<int>() : new[] { index });
        }

        private void ShowSelection()
        {
            ProfileItem item = Selected;
            SetVisible(scrollView, item != null);
            if (item == null)
            {
                ShowGroups(null);
                return;
            }

            ContentBuildConfig config = item.Content.Config;
            profileTitle.text = item.Content.ProfileName;
            profilePath.text = item.Path;
            configField.SetValueWithoutNotify(config);
            removeConfigButton.SetEnabled(item.Content.HasConfig);
            ShowSharing(item);
            ShowGroups(config);

            SetVisible(platform, item.IsActive);
            platform.text = $"Active platform: {EditorUserBuildSettings.activeBuildTarget}";
            SetVisible(setActiveButton, !item.IsActive);
            bool canBuild = item.IsActive && item.Content.HasConfig;
            refreshButton.SetEnabled(canBuild);
            buildButton.SetEnabled(canBuild);
            SetVisible(buildHint, !canBuild);
            buildHint.text = item.IsActive ? "Assign a content build config to preview and build content."
                : "Set this Build Profile as active to preview and build its content.";
            ShowReport();
            ShowPreview();
        }

        private void ShowSharing(ProfileItem item)
        {
            string[] others = profiles.Where(other => other != item && item.Content.HasConfig && other.Content.Config == item.Content.Config)
                .Select(other => other.Content.ProfileName).ToArray();
            SetVisible(sharedMessage, others.Length != 0);
            sharedMessage.text = $"Also used by: {string.Join(", ", others)}. Changes to the asset groups apply to them too.";
        }

        private void ShowGroups(ContentBuildConfig config)
        {
            SetVisible(groupsPanel, config != null);
            // Keeps the list state across refreshes.
            if (config != null && config == shownConfig)
            {
                return;
            }
            shownConfig = config;
            groupList.Unbind();
            if (config == null)
            {
                return;
            }

            SerializedObject source = new SerializedObject(config);
            SerializedProperty groups = source.FindProperty("groups");
            // By default, a new entry repeats the last one.
            groupList.onAdd = _ =>
            {
                source.Update();
                int index = groups.arraySize;
                groups.InsertArrayElementAtIndex(index);
                groups.GetArrayElementAtIndex(index).objectReferenceValue = null;
                source.ApplyModifiedProperties();
            };
            groupList.BindProperty(groups);
            groupList.TrackSerializedObjectValue(source, OnGroupsChanged);
        }

        private void ShowReport()
        {
            report.Clear();
            string[] lines = null;
            ProfileItem item = Selected;
            // Build Profiles with conflicting names must not read each other's output.
            if (item != null && item.IsActive && item.Content.HasConfig && item.Content.Error == null)
            {
                try
                {
                    lines = ContentBuildReport.Read(new ContentBuilder().GetOutputPath(item.Content.ProfileName));
                }
                catch (Exception error)
                {
                    lines = new[] { $"Cannot read the report. {error.Message}" };
                }
            }
            SetVisible(report, lines != null);
            for (int i = 0; lines != null && i < lines.Length; ++i)
            {
                report.Add(CreateLabel($"Value_{i + 1}", lines[i]));
            }
        }

        private void ShowPreview()
        {
            issues.Clear();
            files.Clear();
            ProfileItem item = Selected;
            bool canPreview = item != null && item.IsActive && item.Content.HasConfig;
            SetVisible(previewPanel, canPreview);
            if (!canPreview)
            {
                return;
            }

            filesHeading.text = "";
            if (item.Content.Error != null)
            {
                AddMessage(issues, item.Content.Error, HelpBoxMessageType.Error);
            }
            try
            {
                ContentPlan plan = new ContentBuilder().Check(item.Content.Config, EditorUserBuildSettings.activeBuildTarget);
                AddIssues(issues, plan.Errors, plan.Warnings);
                ShowFiles(plan);
            }
            catch (Exception error)
            {
                ShowError(issues, $"Could not preview '{item.Content.ProfileName}'.", error);
            }
        }

        private void ShowFiles(ContentPlan plan)
        {
            filesHeading.text = $"Planned files ({plan.Units.Count}) · Assets ({plan.Assets.Count})";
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

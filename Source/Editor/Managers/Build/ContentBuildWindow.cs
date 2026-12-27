using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blanketmen.Hypnos.Editor.Build
{
    internal sealed partial class ContentBuildWindow : EditorWindow
    {
        private const string EditorName = "Content Build";

        private sealed class ProfileItem
        {
            internal BuildProfile Profile { get; }
            internal string Path { get; }
            internal BuildProfileContent Content { get; }
            internal bool IsActive { get; }

            internal ProfileItem(BuildProfile profile, bool isActive)
            {
                Profile = profile;
                Path = AssetDatabase.GetAssetPath(profile);
                Content = BuildProfileContent.Resolve(profile);
                IsActive = isActive;
            }
        }

        [MenuItem(HypnosEditorConfig.ProjectDir + EditorName, false, (int)EditorId.Build)]
        private static void ShowWindow()
        {
            GetWindow<ContentBuildWindow>();
        }

        private static List<ProfileItem> FindProfiles()
        {
            BuildProfile active = BuildProfile.GetActiveBuildProfile();
            return AssetDatabase.FindAssets("t:BuildProfile").Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<BuildProfile>).Where(profile => profile != null)
                .Select(profile => new ProfileItem(profile, profile == active))
                .OrderBy(item => item.Content.ProfileName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.Path, StringComparer.Ordinal).ToList();
        }

        private static void AddConfig(BuildProfile profile, ContentBuildConfig config)
        {
            try
            {
                profile.AddComponent(config);
            }
            catch (ArgumentException)
            {
                // A reference to a deleted config is not returned by GetComponent but still blocks a new one.
                profile.RemoveComponent<ContentBuildConfig>();
                profile.AddComponent(config);
            }
        }

        // Serialized because activating a Build Profile can reload the domain.
        [SerializeField] private BuildProfile selectedProfile;

        private List<ProfileItem> profiles = new List<ProfileItem>();

        private ProfileItem Selected => profiles.Find(item => item.Profile == selectedProfile);

        private void OnEnable()
        {
            titleContent = new GUIContent(EditorName);
            minSize = new Vector2(680, 360);
            CreateView();
            BuildProfile.activeProfileChanged += OnActiveProfileChanged;
            Refresh();
        }

        private void OnFocus()
        {
            // Builds started outside the window also replace the report.
            ShowReport();
        }

        private void OnProjectChange()
        {
            Refresh();
        }

        private void OnDisable()
        {
            BuildProfile.activeProfileChanged -= OnActiveProfileChanged;
            EditorApplication.delayCall -= Refresh;
        }

        private void Refresh()
        {
            profiles = FindProfiles();
            if (Selected == null)
            {
                ProfileItem initial = profiles.Find(item => item.IsActive) ?? profiles.FirstOrDefault();
                selectedProfile = initial?.Profile;
                messages.Clear();
            }
            ShowProfiles();
            ShowSelection();
        }

        private void AssignConfig(ContentBuildConfig config)
        {
            messages.Clear();
            ContentBuildConfig previous = BuildProfileContent.Resolve(selectedProfile).Config;
            if (previous != null)
            {
                selectedProfile.RemoveComponent(previous);
            }
            if (config != null)
            {
                AddConfig(selectedProfile, config);
            }
            EditorUtility.SetDirty(selectedProfile);
            AssetDatabase.SaveAssetIfDirty(selectedProfile);
            Refresh();
        }

        private void CreateConfig(string path)
        {
            ContentBuildConfig config = CreateInstance<ContentBuildConfig>();
            AssetDatabase.CreateAsset(config, path);
            AssignConfig(config);
        }

        private void BuildContent()
        {
            messages.Clear();
            BuildProfileContent content = BuildProfileContent.ResolveActive();
            if (content.Error != null)
            {
                AddMessage(messages, $"Content build failed.\n{content.Error}", HelpBoxMessageType.Error);
                return;
            }
            if (!content.HasConfig)
            {
                Refresh();
                return;
            }

            ContentBuildResult result;
            try
            {
                result = new ContentBuilder().Build(content.Config, content.ProfileName, EditorUserBuildSettings.activeBuildTarget);
            }
            catch (Exception error)
            {
                ShowError(messages, $"Could not build '{content.ProfileName}'.", error);
                return;
            }

            if (result.IsSuccess)
            {
                AddMessage(messages, "Content build succeeded.", HelpBoxMessageType.Info);
                report.value = true;
            }
            else
            {
                AddMessage(messages, "Content build failed.", HelpBoxMessageType.Error);
            }
            AddIssues(messages, result.Errors, result.Warnings);
            // Content builds load scenes, which can unload the assets shown here.
            Refresh();
        }

        private void OnActiveProfileChanged(BuildProfile previous, BuildProfile current)
        {
            // The active platform may still be changing, and a player build may be starting.
            EditorApplication.delayCall -= Refresh;
            EditorApplication.delayCall += Refresh;
        }

        private void OnProfileSelected(IEnumerable<object> selection)
        {
            selectedProfile = selection.Cast<ProfileItem>().FirstOrDefault()?.Profile;
            messages.Clear();
            scrollView.scrollOffset = Vector2.zero;
            ShowSelection();
        }

        private void OnConfigChanged(ChangeEvent<UnityEngine.Object> evt)
        {
            ContentBuildConfig config = (ContentBuildConfig)evt.newValue;
            if (config != null && !EditorUtility.IsPersistent(config))
            {
                // Build Profiles hide unsaved objects as sub-assets.
                messages.Clear();
                AddMessage(messages, "Save the content build config as an asset before assigning it.", HelpBoxMessageType.Error);
                ShowSelection();
                return;
            }
            AssignConfig(config);
        }

        private void OnCreateConfigClick()
        {
            string path = EditorUtility.SaveFilePanelInProject("New Content Build Config", Selected.Content.ProfileName + " Content",
                "asset", "Choose where to save the content build config.", Path.GetDirectoryName(Selected.Path));
            if (!string.IsNullOrEmpty(path))
            {
                CreateConfig(path);
            }
        }

        private void OnRemoveConfigClick()
        {
            AssignConfig(null);
        }

        private void OnGroupsChanged(SerializedObject config)
        {
            AssetDatabase.SaveAssetIfDirty(config.targetObject);
            ShowPreview();
        }

        private void OnSetActiveClick()
        {
            BuildProfile.SetActiveBuildProfile(selectedProfile);
        }

        private void OnRefreshClick()
        {
            messages.Clear();
            Refresh();
        }

        private void OnBuildClick()
        {
            BuildContent();
        }
    }
}

using System;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using TreeViewState = UnityEditor.IMGUI.Controls.TreeViewState<int>;

namespace Blanketmen.Hypnos.Editor.Build
{
    internal partial class BuildConfigWindow : EditorWindow
    {
        private const string EditorName = "Build Editor";
        private const string VisualTreePath = "Packages/com.blanketmen.hypnos/Resource/Editor/BuildConfigWindow.uxml";

        [MenuItem(HypnosEditorConfig.ProjectDir + EditorName, false, (int)EditorId.Build)]
        private static void ShowWindow()
        {
            GetWindow<BuildConfigWindow>();
        }

        private IMGUIContainer editionListContainer;
        private EditionTreeView editionTreeView;

        private VisualElement editionConfigView;
        private IntegerField editionIdField;
        private TextField versionField;
        private IntegerField buildVersionField;
        private EnumField platformField;

        private VisualElement groups;
        private ObjectField addGroupField;

        private ContentBuildWindow contentWindow;

        private BuildConfig config;
        private EditionItem selectedEdition;

        private void OnEnable()
        {
            titleContent = new GUIContent(EditorName);
            minSize = new Vector2(600, 300);
            selectedEdition = null;
            rootVisualElement.Clear();
            try
            {
                config = LoadConfig();
            }
            catch (Exception error)
            {
                rootVisualElement.Add(new HelpBox(
                    $"Cannot read {GetBuildConfigPath()}\n{error.GetBaseException().Message}\nFix the file and reopen the window.",
                    HelpBoxMessageType.Error) { name = "Message_ConfigError" });
                return;
            }
            VisualTreeAsset visualTree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(VisualTreePath);
            if (visualTree == null)
            {
                throw new InvalidOperationException($"Cannot load {VisualTreePath}.");
            }

            visualTree.CloneTree(rootVisualElement);
            SetEditionListView();
            SetEditionOperationButtons();
            SetEditionConfigView();
            Refresh();
        }

        private void OnProjectChange()
        {
            if (selectedEdition != null)
            {
                RefreshGroups(selectedEdition.Data);
            }
        }

        private void OnDisable()
        {
            if (contentWindow != null)
            {
                contentWindow.ShowPreview(null);
            }
        }

        private bool SaveConfig()
        {
            try
            {
                // A file replaced while the window was open may no longer be readable.
                LoadConfig();
                config.editionConfigs = editionTreeView.FetchData();
                BuildConfigFile.Save(config, GetBuildConfigPath());
                return true;
            }
            catch (Exception error)
            {
                EditorUtility.DisplayDialog(EditorName,
                    $"Cannot save {GetBuildConfigPath()}\n{error.GetBaseException().Message}", "OK");
                return false;
            }
        }

        private void Refresh()
        {
            editionTreeView.Reload();
            editionConfigView.style.display = selectedEdition == null ? DisplayStyle.None : DisplayStyle.Flex;
            rootVisualElement.Q<Button>("Button_RemoveEdition").SetEnabled(selectedEdition != null);
            if (selectedEdition == null)
            {
                groups.Clear();
            }
            else
            {
                EditionConfig edition = selectedEdition.Data;
                editionIdField.SetValueWithoutNotify(edition.id);
                versionField.SetValueWithoutNotify(edition.version);
                buildVersionField.SetValueWithoutNotify(edition.buildVersion);
                platformField.SetValueWithoutNotify(edition.platform);
                RefreshGroups(edition);
            }
            RefreshPreview();
        }

        private void RefreshGroups(EditionConfig edition)
        {
            groups.Clear();
            for (int i = 0; i < edition.groupGuids.Count; ++i)
            {
                int index = i;
                string guid = edition.groupGuids[index];
                string path = string.IsNullOrEmpty(guid) ? "" : AssetDatabase.GUIDToAssetPath(guid);
                AssetGroupConfig group = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<AssetGroupConfig>(path);
                VisualElement item = new VisualElement { name = $"Item_{index + 1}" };
                VisualElement row = new VisualElement { name = "Container_Reference" };
                row.AddToClassList("row");
                ObjectField field = new ObjectField
                {
                    name = "Input_Group",
                    objectType = typeof(AssetGroupConfig),
                    allowSceneObjects = false,
                    value = group
                };
                field.AddToClassList("fill");
                field.RegisterValueChangedCallback(evt => OnGroupChanged(index, evt.newValue));
                row.Add(field);
                row.Add(new Button(() => OnGroupChanged(index, null)) { name = "Button_RemoveGroup", text = "Remove" });
                item.Add(row);
                if (group == null)
                {
                    item.Add(new HelpBox($"Missing group settings [{index}] {guid}", HelpBoxMessageType.Error)
                    {
                        name = "Message_MissingGroup"
                    });
                }
                groups.Add(item);
            }
        }

        private void RefreshPreview()
        {
            if (contentWindow != null)
            {
                contentWindow.ShowPreview(selectedEdition?.Data);
            }
        }

        private void OnPreviewClick()
        {
            contentWindow = GetWindow<ContentBuildWindow>();
            RefreshPreview();
        }

        private void OnBuildContentClick()
        {
            contentWindow = GetWindow<ContentBuildWindow>();
            contentWindow.Build(selectedEdition.Data);
        }

        private void SetEditionListView()
        {
            editionTreeView = new EditionTreeView(new TreeViewState(), this);
            editionTreeView.SetData(config);
            editionListContainer = rootVisualElement.Q<IMGUIContainer>("List_Editions");
            editionListContainer.onGUIHandler = OnEditionListContainerGui;
        }

        private void SetEditionOperationButtons()
        {
            rootVisualElement.Q<Button>("Button_Save").clicked += OnEditionSaveClick;
            rootVisualElement.Q<Button>("Button_AddEdition").clicked += OnEditionAddClick;
            rootVisualElement.Q<Button>("Button_RemoveEdition").clicked += OnEditionRemoveClick;
            rootVisualElement.Q<Button>("Button_Preview").clicked += OnPreviewClick;
            rootVisualElement.Q<Button>("Button_BuildContent").clicked += OnBuildContentClick;
            rootVisualElement.Q<Button>("Button_BuildPlayer").clicked += OnBuildClick;
        }

        private void SetEditionConfigView()
        {
            editionConfigView = rootVisualElement.Q("Panel_Configuration");
            // Unity moved these fields from UnityEditor.UIElements to UnityEngine.UIElements.
            editionIdField = new IntegerField("ID") { name = "Input_EditionId", isReadOnly = true };
            editionConfigView.Q("Container_EditionId").Add(editionIdField);
            versionField = editionConfigView.Q<TextField>("Input_Version");
            versionField.RegisterValueChangedCallback(OnCustomVersionChanged);
            VisualElement settings = editionConfigView.Q("Container_BuildSettings");
            buildVersionField = new IntegerField("Build Version") { name = "Input_BuildVersion" };
            buildVersionField.RegisterValueChangedCallback(OnBuildVersionChanged);
            settings.Add(buildVersionField);
            platformField = new EnumField("Platform", EditorUserBuildSettings.activeBuildTarget) { name = "Input_Platform" };
            platformField.RegisterValueChangedCallback(OnEditionPlatformChanged);
            settings.Add(platformField);

            groups = editionConfigView.Q("List_Groups");
            addGroupField = editionConfigView.Q<ObjectField>("Input_AddGroup");
            addGroupField.objectType = typeof(AssetGroupConfig);
            addGroupField.allowSceneObjects = false;
            addGroupField.RegisterValueChangedCallback(OnGroupAdded);
        }

        private void OnGroupAdded(ChangeEvent<UnityEngine.Object> evt)
        {
            if (evt.newValue == null || selectedEdition == null)
            {
                return;
            }
            addGroupField.SetValueWithoutNotify(null);
            OnGroupChanged(selectedEdition.Data.groupGuids.Count, evt.newValue);
        }

        private void OnGroupChanged(int index, UnityEngine.Object group)
        {
            EditionConfig edition = selectedEdition.Data;
            if (group == null)
            {
                edition.groupGuids.RemoveAt(index);
            }
            else
            {
                string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(group));
                if (index == edition.groupGuids.Count)
                {
                    edition.groupGuids.Add(guid);
                }
                else
                {
                    edition.groupGuids[index] = guid;
                }
            }
            RefreshGroups(edition);
            RefreshPreview();
        }

        private void OnEditionListContainerGui()
        {
            editionTreeView.OnGUI(editionListContainer.contentRect);
        }

        private void OnEditionSaveClick()
        {
            if (SaveConfig())
            {
                EditorUtility.DisplayDialog(EditorName, "Saved BuildConfig successfully.", "OK");
            }
        }

        private void OnEditionAddClick()
        {
            EditionConfig editionConfig = new EditionConfig()
            {
                id = GetUniqueEditionId(editionTreeView.FetchData())
            };

            editionTreeView.AddEditionItem(editionConfig);
            Refresh();
        }

        private void OnEditionRemoveClick()
        {
            if (selectedEdition == null)
            {
                return;
            }

            selectedEdition.parent.children.Remove(selectedEdition);
            selectedEdition = null;
            Refresh();
        }

        public void OnEditionItemSelected(EditionItem item)
        {
            selectedEdition = item;
            Refresh();
        }

        public void OnEditionItemRename(EditionItem item, string newName)
        {
            item.Rename(newName);
            RefreshPreview();
            SaveConfig();
        }

        private void OnCustomVersionChanged(ChangeEvent<string> evt)
        {
            if (selectedEdition == null)
            {
                return;
            }

            selectedEdition.Data.version = evt.newValue;
        }

        private void OnBuildVersionChanged(ChangeEvent<int> evt)
        {
            if (selectedEdition == null)
            {
                return;
            }

            selectedEdition.Data.buildVersion = evt.newValue;
        }

        private void OnEditionPlatformChanged(ChangeEvent<Enum> evt)
        {
            if (selectedEdition == null)
            {
                return;
            }

            selectedEdition.Data.platform = (BuildTarget)evt.newValue;
            RefreshPreview();
        }

        private void OnBuildClick()
        {
            if (selectedEdition == null)
            {
                return;
            }

            if (!BuildExecutable(selectedEdition.Data))
            {
                EditorUtility.DisplayDialog("[BuildConfigWindow]", "Build the executable failed.", "Confirm");
                return;
            }

            ++selectedEdition.Data.buildVersion;
            Refresh();
            if (SaveConfig())
            {
                EditorUtility.DisplayDialog(EditorName, "Built the executable successfully.", "OK");
            }
        }
    }
}

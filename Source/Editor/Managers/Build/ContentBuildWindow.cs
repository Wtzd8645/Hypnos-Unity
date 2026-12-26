using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Blanketmen.Hypnos.Editor.Build
{
    internal sealed partial class ContentBuildWindow : EditorWindow
    {
        private const string ReportFileName = "content-build-report.txt";

        private static IEnumerable<string> FormatReport(EditionConfig edition, ContentBuildResult result)
        {
            yield return $"{edition.name} · {edition.platform}";
            yield return $"Version: {result.VersionId}";
            yield return result.DirectoryPath;
            foreach (ContentIssue issue in result.Warnings)
            {
                yield return $"Warning: {issue}";
            }
            yield return $"Shared bundles ({result.SharedBundles.Count})";
            foreach (SharedBundle bundle in result.SharedBundles)
            {
                yield return $"{bundle.AssetPath} · {bundle.Hash}";
                foreach (string user in bundle.UserHashes)
                {
                    yield return $"    Used by {user}";
                }
            }
            yield return $"Published files ({result.AssetIdsByFile.Count})";
            foreach (KeyValuePair<string, string[]> file in result.AssetIdsByFile)
            {
                yield return file.Key;
                foreach (string id in file.Value)
                {
                    yield return $"    {id}";
                }
            }
        }

        [NonSerialized] private EditionConfig edition;

        private void OnEnable()
        {
            titleContent = new GUIContent("Content Build");
            minSize = new Vector2(440, 300);
            CreateView();
        }

        internal void ShowPreview(EditionConfig selection)
        {
            edition = selection;
            ResetView();
            if (edition == null)
            {
                return;
            }

            ContentBuilder builder = new ContentBuilder();
            try
            {
                ContentPlan plan = builder.Check(edition);
                ShowIssues(plan.Errors, plan.Warnings);
                ShowFiles(plan);
            }
            catch (Exception error)
            {
                ShowError($"Could not preview '{edition.name}'.", error);
            }
            LoadReport(builder);
        }

        internal void Build(EditionConfig selection)
        {
            edition = selection;
            ResetView();
            ContentBuilder builder = new ContentBuilder();
            ContentBuildResult result;
            try
            {
                result = builder.Build(edition);
            }
            catch (Exception error)
            {
                ShowError($"Could not build '{edition.name}'.", error);
                LoadReport(builder);
                return;
            }

            if (!result.IsSuccess)
            {
                AddIssue("Content build failed.", HelpBoxMessageType.Error);
                ShowIssues(result.Errors, result.Warnings);
                LoadReport(builder);
                return;
            }

            AddIssue("Content build succeeded.", HelpBoxMessageType.Info);
            string[] lines = FormatReport(edition, result).ToArray();
            ShowReport(lines, true);
            try
            {
                File.WriteAllLines(Path.Combine(builder.GetEditionPath(edition), ReportFileName), lines);
            }
            catch (Exception error)
            {
                AddIssue($"Content was published, but the report could not be saved. {error.Message}", HelpBoxMessageType.Warning);
            }
        }

        private void LoadReport(ContentBuilder builder)
        {
            try
            {
                string path = Path.Combine(builder.GetEditionPath(edition), ReportFileName);
                if (File.Exists(path))
                {
                    ShowReport(File.ReadAllLines(path), false);
                }
            }
            catch (Exception error)
            {
                AddIssue($"Cannot read the last report for '{edition.name}'. {error.Message}", HelpBoxMessageType.Warning);
            }
        }

        private void OnBuildClick()
        {
            Build(edition);
        }

        private void OnRefreshClick()
        {
            ShowPreview(edition);
        }
    }
}

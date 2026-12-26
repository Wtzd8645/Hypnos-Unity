using System.Collections.Generic;
using UnityEditor.IMGUI.Controls;
using TreeView = UnityEditor.IMGUI.Controls.TreeView<int>;
using TreeViewItem = UnityEditor.IMGUI.Controls.TreeViewItem<int>;
using TreeViewState = UnityEditor.IMGUI.Controls.TreeViewState<int>;

namespace Blanketmen.Hypnos.Editor.Build
{
    internal class EditionTreeView : TreeView
    {
        private BuildConfigWindow window;
        private int itemId;
        private TreeViewItem abRootItem;

        public EditionTreeView(TreeViewState state, BuildConfigWindow window) : base(state)
        {
            showBorder = true;
            abRootItem = new TreeViewItem()
            {
                id = FetchItemId(),
                displayName = "Root",
                depth = -1,
                parent = null
            };
            this.window = window;
        }

        public int FetchItemId()
        {
            return itemId++;
        }

        public List<EditionConfig> FetchData()
        {
            if (!abRootItem.hasChildren)
            {
                return null;
            }

            List<EditionConfig> editionConfigs = new List<EditionConfig>(abRootItem.children.Count);
            foreach (TreeViewItem child in abRootItem.children)
            {
                editionConfigs.Add((child as EditionItem).Data);
            }
            return editionConfigs;
        }

        public void SetData(BuildConfig config)
        {
            if (abRootItem.hasChildren)
            {
                abRootItem.children.Clear();
            }

            config ??= new BuildConfig();

            int childDepth = abRootItem.depth + 1;
            foreach (EditionConfig data in config.editionConfigs)
            {
                EditionItem item = new EditionItem(data, this)
                {
                    depth = childDepth
                };
                abRootItem.AddChild(item);
            }
            Reload();
        }

        protected override TreeViewItem BuildRoot()
        {
            return abRootItem;
        }

        protected override IList<TreeViewItem> BuildRows(TreeViewItem root)
        {
            return base.BuildRows(root);
        }

        protected override void RowGUI(RowGUIArgs args)
        {
            (args.item as EditionItem).OnGui(args.rowRect);
        }

        protected override bool CanRename(TreeViewItem item)
        {
            return (item as EditionItem) != null;
        }

        protected override void RenameEnded(RenameEndedArgs args)
        {
            if (FindItem(args.itemID, abRootItem) is EditionItem item)
            {
                window.OnEditionItemRename(item, args.newName);
            }
        }

        protected override bool CanMultiSelect(TreeViewItem item)
        {
            return false;
        }

        protected override void SelectionChanged(IList<int> selectedIds)
        {
            if (selectedIds == null || selectedIds.Count == 0)
            {
                window.OnEditionItemSelected(null);
                return;
            }

            EditionItem item = FindItem(selectedIds[0], abRootItem) as EditionItem;
            window.OnEditionItemSelected(item);
        }

        public void AddEditionItem(EditionConfig data)
        {
            EditionItem item = new EditionItem(data, this)
            {
                depth = abRootItem.depth + 1
            };
            abRootItem.AddChild(item);
        }
    }
}
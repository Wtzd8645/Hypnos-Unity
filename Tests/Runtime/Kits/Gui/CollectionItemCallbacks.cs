using System;
using UnityEngine;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Tests.Gui
{
    public sealed class CollectionItemCallbacks : MonoBehaviour, ILayoutSelfController
    {
        public Action ChildrenChanged;
        public Action Enabled;
        public Action Disabled;
        public Action Layout;

        private void OnTransformChildrenChanged() => ChildrenChanged?.Invoke();
        private void OnEnable() => Enabled?.Invoke();
        private void OnDisable() => Disabled?.Invoke();

        public void SetLayoutHorizontal() => Layout?.Invoke();
        public void SetLayoutVertical() { }
    }
}

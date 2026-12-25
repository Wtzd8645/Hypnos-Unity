using Blanketmen.Hypnos.UI;

namespace Blanketmen.Hypnos.Tests.Resource
{
    [BindingResource("UI/Panel.prefab", 0)]
    public sealed class TestPanel : UiBase
    {
        internal static System.Action<TestPanel> initializing;
        internal static System.Action destroying;

        private void OnDestroy() => destroying?.Invoke();

        public override void Initialize() => initializing?.Invoke(this);

        public override void Release() { }
    }
}

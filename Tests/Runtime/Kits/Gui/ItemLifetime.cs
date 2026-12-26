using UnityEngine;

namespace Blanketmen.Hypnos.Tests.Gui
{
    public sealed class ItemLifetime : MonoBehaviour
    {
        public Transform Content { get; private set; }
        public int Enables { get; private set; }

        private void Awake() => Content = transform.GetChild(0);

        private void OnEnable() => ++Enables;
    }
}

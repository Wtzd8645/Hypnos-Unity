using System;
using UnityEngine.Scripting;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Declares the content of a concrete interface. Only HUDs, screens and windows default to a single instance.</summary>
    [Preserve]
    [AttributeUsage(AttributeTargets.Class, Inherited = false)]
    public sealed class GuiContentAttribute : Attribute
    {
        public string Id { get; }
        [Preserve]
        public bool AllowsMultiple { get; set; }
        /// <summary>For a HUD, remain visible behind screens. Ownership still applies.</summary>
        [Preserve]
        public bool IsVisibleWithScreen { get; set; }

        [Preserve]
        public GuiContentAttribute(string id) => Id = id;
    }
}

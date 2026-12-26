namespace Blanketmen.Hypnos.Gui.Effects
{
    /// <summary>
    /// Hides descendants where the sprite is opaque. Clicks pass through the entire rectangle.
    /// At most eight shape masks can affect one graphic. Only the nearest eight are sampled.
    /// Add in the editor and save the scene or prefab. AddComponent in a player lacks
    /// the serialized defaults and reports an error once instead of rendering the effect.
    /// </summary>
    public sealed class UiInverseMask : UiShapeMask
    {
        internal override bool IsInverse => true;
    }
}

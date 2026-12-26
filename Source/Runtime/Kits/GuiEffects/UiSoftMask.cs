namespace Blanketmen.Hypnos.Gui.Effects
{
    /// <summary>
    /// Multiplies descendant opacity by the sprite alpha. Do not nest soft masks.
    /// At most eight shape masks can affect one graphic. Only the nearest eight are sampled.
    /// Add in the editor and save the scene or prefab. AddComponent in a player lacks
    /// the serialized defaults and reports an error once instead of rendering the effect.
    /// </summary>
    public sealed class UiSoftMask : UiShapeMask
    {
        internal override bool IsInverse => false;
    }
}

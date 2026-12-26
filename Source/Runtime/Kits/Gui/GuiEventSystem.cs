using UnityEngine.EventSystems;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Runs the GUI input pass around uGUI processing. Supply this EventSystem to GuiManager.</summary>
    public sealed class GuiEventSystem : EventSystem
    {
        internal GuiInput Input { get; set; }

        protected override void Update()
        {
            // A callback may detach the input while uGUI is processing a press.
            GuiInput input = Input;
            if (input == null)
            {
                base.Update();
                return;
            }

            try
            {
                input.BeforeInput();
                base.Update();
            }
            finally
            {
                input.RestoreNavigation();
            }
            input.AfterInput();
        }
    }
}

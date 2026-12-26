using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Maps a content identifier directly to an interface prefab.</summary>
    [Serializable]
    public sealed class GuiContentReference
    {
        public string id;
        public GuiInterface prefab;
    }

    /// <summary>Canvas, input, content and notification settings read when a GUI is created.</summary>
    [CreateAssetMenu(menuName = "Hypnos/GUI Config")]
    public sealed class GuiConfig : ScriptableObject
    {
        [field: SerializeField] public Vector2 ReferenceResolution { get; set; } = new Vector2(1920, 1080);
        [field: SerializeField] public CanvasScaler.ScaleMode ScaleMode { get; set; } = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        [field: SerializeField] public CanvasScaler.ScreenMatchMode ScreenMatchMode { get; set; }
        [field: SerializeField, Range(0, 1)] public float MatchWidthOrHeight { get; set; } = 0.5f;

        [field: SerializeField, Min(0)] public float RetentionSeconds { get; set; } = 30;
        [field: SerializeField] public GuiContentReference[] DirectReferences { get; set; } = Array.Empty<GuiContentReference>();
        /// <summary>Leave blank for the packaged Message Box, or supply a custom prefab identifier.</summary>
        [field: SerializeField] public string MessageBoxContentId { get; set; }

        [field: SerializeField, Min(0)] public float TooltipDelay { get; set; } = .5f;
        [field: SerializeField, Min(1)] public int ToastLimit { get; set; } = 3;
        [field: SerializeField, Min(1)] public int SnackbarLimit { get; set; } = 1;
        [field: SerializeField, Min(0)] public float ToastDuration { get; set; } = 2;
        [field: SerializeField, Min(0)] public float SnackbarDuration { get; set; } = 4;

        [field: SerializeField] public bool IsBackEnabled { get; set; } = true;
        [field: SerializeField] public bool IsNavigationEnabled { get; set; } = true;
        /// <summary>The GUI copies the bindings at startup. Defaults to the UI module's cancel action.</summary>
        [field: SerializeField] public InputActionReference BackAction { get; set; }
    }
}

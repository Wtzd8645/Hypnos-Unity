using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Blanketmen.Hypnos.Gui
{
    /// <summary>Pairs a tab with the page shown when it is selected.</summary>
    [Serializable]
    public struct GuiTabPage
    {
        public GuiTab tab;
        public GameObject page;
    }

    /// <summary>Shows one available page at a time and clears selection when its page is hidden.</summary>
    [DisallowMultipleComponent]
    public sealed class GuiTabBar : MonoBehaviour
    {
        public event Action<int> TabChanged;

        [SerializeField] private GuiTabPage[] pages = Array.Empty<GuiTabPage>();
        [SerializeField, Min(-1)] private int initialIndex = -1;

        private readonly Queue<(int index, bool shouldNotify)> pending = new();
        private bool isDisplaying;

        public int CurrentIndex { get; private set; } = -1;

        private void OnEnable()
        {
            Validate(pages);
            foreach (GuiTabPage pair in pages)
            {
                pair.tab.Triggered += OnTriggered;
            }
            if (CurrentIndex < 0 && pages.Length > 0)
            {
                int index = initialIndex;
                if (index < -1 || index >= pages.Length || (index >= 0 && !IsAvailable(pages[index].tab)))
                {
                    Logging.Record(LogLevel.Error, Logging.HypnosCategory, nameof(GuiTabBar),
                        "Initial tab is unavailable. Using the default tab.", ("Index", index.ToString()), ("Object", name));
                    index = -1;
                }
                if (index < 0)
                {
                    index = Array.FindIndex(pages, pair => IsAvailable(pair.tab));
                }
                Display(Math.Max(0, index));
            }
        }

        private void OnDisable()
        {
            foreach (GuiTabPage pair in pages)
            {
                if (pair.tab != null)
                {
                    pair.tab.Triggered -= OnTriggered;
                }
            }
        }

        /// <summary>Supply pairs before enabling the bar. An initial index of -1 chooses the first available tab.</summary>
        public void Configure(GuiTabPage[] pairs, int initial = -1)
        {
            if (isActiveAndEnabled)
            {
                throw new InvalidOperationException("Configure the tab bar before enabling it.");
            }
            Validate(pairs);
            if (initial < -1 || initial >= pairs.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(initial));
            }
            if (initial >= 0 && !IsAvailable(pairs[initial].tab))
            {
                throw new InvalidOperationException("Cannot select a disabled initial tab.");
            }
            pages = (GuiTabPage[])pairs.Clone();
            initialIndex = initial;
            CurrentIndex = -1;
        }

        /// <summary>Apply the opening choice silently, before showing the interface.</summary>
        public void SetInitialTab(int index)
        {
            CheckTab(index);
            initialIndex = index;
            if (isActiveAndEnabled)
            {
                Display(index);
            }
            else
            {
                CurrentIndex = -1;
            }
        }

        /// <summary>A selection requested inside a <see cref="TabChanged"/> handler takes effect after the handler returns.</summary>
        public void SelectTab(int index)
        {
            CheckTab(index);
            if (index != CurrentIndex)
            {
                Display(index, true);
            }
        }

        private void OnTriggered(GuiTab tab)
        {
            SelectTab(Array.FindIndex(pages, pair => pair.tab == tab));
        }

        private bool IsAvailable(GuiTab tab) => tab != null && tab.enabled && tab.gameObject.activeSelf &&
            (!isActiveAndEnabled || tab.gameObject.activeInHierarchy) && tab.IsInteractable();

        private void CheckTab(int index)
        {
            if (index < 0 || index >= pages.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }
            if (!IsAvailable(pages[index].tab))
            {
                throw new InvalidOperationException("Cannot select a disabled tab.");
            }
        }

        private void Validate(GuiTabPage[] pairs)
        {
            if (pairs == null)
            {
                throw new ArgumentNullException(nameof(pairs));
            }
            for (int i = 0; i < pairs.Length; ++i)
            {
                if (pairs[i].tab == null || pairs[i].page == null)
                {
                    throw new ArgumentException($"Missing tab or page at index {i}.");
                }
                for (int j = 0; j < i; ++j)
                {
                    if (pairs[i].tab == pairs[j].tab || pairs[i].page == pairs[j].page)
                    {
                        throw new ArgumentException($"Duplicate tab or page at index {i}.");
                    }
                }
            }
        }

        private void Display(int index, bool shouldNotify = false)
        {
            // Hiding the previous page can synchronously request a different tab.
            pending.Enqueue((index, shouldNotify));
            if (isDisplaying)
            {
                return;
            }

            isDisplaying = true;
            try
            {
                while (pending.Count > 0 && this != null)
                {
                    (int next, bool shouldRaise) = pending.Dequeue();
                    if (next == CurrentIndex)
                    {
                        continue;
                    }
                    ShowPage(next);
                    if (shouldRaise && this != null)
                    {
                        TabChanged?.Invoke(next);
                    }
                }
            }
            finally
            {
                pending.Clear();
                isDisplaying = false;
            }
        }

        private void ShowPage(int index)
        {
            CurrentIndex = index;
            EventSystem events = EventSystem.current;
            for (int i = 0; i < pages.Length; ++i)
            {
                if (i == index)
                {
                    continue;
                }
                GameObject page = pages[i].page;
                if (events != null && !events.alreadySelecting && events.currentSelectedGameObject != null &&
                    events.currentSelectedGameObject.transform.IsChildOf(page.transform))
                {
                    // Deselect while the input field is still active so it commits its text.
                    events.SetSelectedGameObject(null);
                }
                page.SetActive(false);
            }
            pages[index].page.SetActive(true);
        }
    }
}

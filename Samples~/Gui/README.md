# GUI Gallery

Open `Gallery.unity` and press Play. Enable the Input System and import TMP Essential
Resources first. The gallery uses the scene's `GuiEventSystem` and the prefabs in
`Gallery.asset`. No content service is needed.

Use a mouse or touch, the arrow keys and Enter, or the D-pad and A. Esc, B and
Android Back close the frontmost dialog, menu or window, or return from a screen.
Drag, use the wheel or navigate down to see all eleven demos.

- **Screen** slides and fades the gallery out as the Animator brings the second
  screen in. Activate the transparent region to increment the count. Return to
  watch both transitions in reverse.
- **Dialog** scales in and out. Confirm, decline or go back and check the result.
- **Message Box** uses the packaged appearance. To try a prefab variant, stop
  Play Mode, set **Message Box Content Id** on `Gallery.asset` to `Alternate`
  and play again. The panel turns purple. Clear the field to restore the default.
- **Long message** has twelve stops. Drag, scroll or navigate down to the last
  one. Select it and check that the gallery reports choice 12.
- **Windows & menus** opens two overlapping windows. Drag a title bar or use
  **Move**. Close both windows to return to the controls. Hover over **Menu**,
  hold it on a touchscreen or focus it to see the tooltip. Open **Menu** or
  pick a corner, then choose **Routes** and a destination. Back closes one
  menu at a time.
- **Notifications** follows a hiker in and out of view. **5 toasts** queues five
  downloads with room for three at once. **Archive** shows a snackbar. Tap its
  **Undo** action to see the result, or use the screen's **Undo** button with
  any input device.
- **Trail chat** recycles rows of different heights for 5,000 messages. Jump
  ahead 1,000 records, add a message after the top one or remove the top one.
  Drag the scrollbar from top to bottom to reach the last message, or select a message to center it.
- **Backpack** scrolls horizontally through categories. Pick one and move down
  through the grid to pack an item.
- **Field guide** snaps to the next or previous stop when you swipe. The dots
  track the current page. You can also use **Previous** and **Next**.
- **Settings** creates each setting on its first visit. Toggle a setting,
  switch tabs and return to see that the change persists.
- **Toggle time** pauses and resumes game time. Repeat the transitions with the
  HUD showing time scale 0.

Resize the Game view or rotate a device with auto-rotation enabled. The corner
marks and HUD follow the safe area. Notifications use the bottom edge in place
of the HUD. On a narrow screen, check the long message
again after rotating with it open.

To extend the gallery, register a prefab in `Gallery.asset` and add an
`AddDemo` call in `DemoScreen.OnInitialize`. The list scrolls as it grows.

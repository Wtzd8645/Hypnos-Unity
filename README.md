# Hypnos

Hypnos is a Unity package for games that need reusable [runtime code](Runtime/)
for GUI, input, networking, audio, local storage, resource loading, game flow,
logging, and time management. It also includes [Editor tools](Editor/).

## Install from a local checkout

Use a Unity project with an Editor version compatible with the `unity` field in
[package.json](package.json). Git must be on the system path for the Git URL below.

1. Provide UniTask 2.5.10 before installing Hypnos. Unity's default registry
   does not host it. In Package Manager, choose **Add package from git URL** and
   enter `https://github.com/Cysharp/UniTask.git?path=src/UniTask/Assets/Plugins/UniTask#2.5.10`.
   Confirm that UniTask (`com.cysharp.unitask`) appears in the project.
2. In Package Manager, choose the option to install a package from disk.
3. Select `package.json` at the root of this checkout. Package Manager should
   list Hypnos (`com.blanketmen.hypnos`) among the project's installed packages.

To try the GUI, enable the Input System in **Player Settings > Active Input Handling**
and import **TMP Essential Resources** from **Window > TextMeshPro** using the
project's current Unity version. Older TMP shaders can distort text after an
upgrade. In Package Manager, import **GUI Gallery** from Hypnos's **Samples** tab.
Open `Gallery.unity` in the imported sample and press Play. Select **Message Box**
and choose a route. The gallery shows the number of the selected choice.

The separate **GUI Effects** sample requires Unity 6000.3 or later and the Universal Render Pipeline (URP).

In your own scene, use one enabled `GuiEventSystem` with an
`InputSystemUIInputModule` for the lifetime of the GUI. Pass that event system
and a `GuiConfig` asset to `GuiManager` as in [GuiSample.cs](Samples~/Gui/GuiSample.cs).
The GUI uses that event system to keep navigation inside the focused interface.

## Engineering Standards

Apply the [engineering standards](Docs~/engineering-standards.yaml) to this
package's first-party runtime code, Editor tools, assets, and tests. They
also cover test evidence, related system design documents, the package
layout, and this README.

This scope excludes consuming projects and package dependencies.

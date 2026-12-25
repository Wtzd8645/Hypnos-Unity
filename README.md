# Hypnos

Hypnos is a Unity package for games that need reusable [runtime code](Runtime/)
for input, networking, audio, local storage, resource loading, game flow,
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

## Engineering Standards

Apply the [engineering standards](Docs~/engineering-standards.yaml) to this
package's first-party runtime code, Editor tools, assets, and tests. They
also cover test evidence, related system design documents, the package
layout, and this README.

This scope excludes consuming projects and package dependencies.

using System.Collections;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class GuiCalloutTests : OverlayFixture
    {
        private static void AssertProjection(Component view, Camera camera, Vector3 position)
        {
            Vector2 expected = camera.WorldToScreenPoint(position);
            Assert.Less(Vector2.Distance(expected, view.transform.position), .1f);
        }

        private Camera camera;
        private Transform target;

        [SetUp]
        public void PrepareWorld()
        {
            camera = Child<Camera>(Events, "Camera_World");
            target = Child<Transform>(Events, "Target_Hero");
            target.position = Vector3.forward * 10;
        }

        [UnityTest]
        public IEnumerator EveryCalloutUsesTheFinalCameraAndTargetPositionOfThisFrame()
        {
            Prefab<CalloutHint>("hint");
            Prefab<HudHints>("hints");
            StartGui();
            Gui.CalloutCamera = camera;
            Vector3 offset = Vector3.up;
            CalloutHint first = Success(Gui.OpenCalloutAsync<CalloutHint>(Gui, target, offset));
            CalloutHint second = Success(Gui.OpenCalloutAsync<CalloutHint>(Gui, target));
            HudHints hud = Success(Gui.OpenHudAsync<HudHints>(Gui));
            Assert.Less(Order(first), Order(hud));
            CameraMotion motion = camera.gameObject.AddComponent<CameraMotion>();
            motion.target = target;
            yield return null;
            Assert.IsTrue(motion.HasMoved);
            AssertProjection(first, camera, target.position + offset);
            AssertProjection(second, camera, target.position);
            Camera other = Child<Camera>(Events, "Camera_Other");
            other.transform.position = Vector3.left;
            Gui.CalloutCamera = other;
            yield return null;
            AssertProjection(first, other, target.position + offset);
            AssertProjection(second, other, target.position);
            UnityEngine.Object.Destroy(other);
            yield return Until(() => !first.GetComponent<Canvas>().enabled);
            Assert.IsFalse(second.GetComponent<Canvas>().enabled);
            Gui.CalloutCamera = camera;
            yield return Until(() => first.GetComponent<Canvas>().enabled);
            AssertProjection(first, camera, target.position + offset);
            Gui.CalloutCamera = null;
            yield return Until(() => !second.GetComponent<Canvas>().enabled);
        }

        [UnityTest]
        public IEnumerator HiddenWorldConditionsComposeWithOwnershipAndNeverReplayEntrance()
        {
            Prefab<CalloutHint>("hint").gameObject.AddComponent<ControlledTransition>();
            Prefab<ScreenMenu>("menu");
            Prefab<ScreenMap>("map");
            StartGui();
            Gui.CalloutCamera = camera;
            ScreenMenu owner = Success(Gui.OpenScreenAsync<ScreenMenu>());
            UniTask<GuiResult<CalloutHint>> opening = Gui.OpenCalloutAsync<CalloutHint>(owner, target);
            yield return Until(() => opening.Status.IsCompleted());
            CalloutHint hint = Success(opening);
            Canvas canvas = hint.GetComponent<Canvas>();
            foreach (Vector3 position in new[] { Vector3.back, new Vector3(100, 0, 10) })
            {
                target.position = position;
                yield return Until(() => !canvas.enabled);
                target.position = Vector3.forward * 10;
                yield return Until(() => canvas.enabled);
            }
            camera.enabled = false;
            yield return Until(() => !canvas.enabled);
            camera.enabled = true;
            yield return Until(() => canvas.enabled);
            target.gameObject.SetActive(false);
            yield return Until(() => !canvas.enabled);
            ScreenMap map = Success(Gui.OpenScreenAsync<ScreenMap, int>(1));
            target.gameObject.SetActive(true);
            yield return null;
            Assert.IsFalse(canvas.enabled);
            map.CloseAsync().Forget();
            yield return Until(() => canvas.enabled);
            Assert.AreEqual(1, hint.GetComponent<ControlledTransition>().Entrances);
            UnityEngine.Object.Destroy(target.gameObject);
            yield return Until(() => !hint);
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator MoveTransitionDoesNotSnapBackWhenProjectionIsRestored()
        {
            CalloutHint template = Prefab<CalloutHint>("hint");
            GuiMoveTransition move = template.gameObject.AddComponent<GuiMoveTransition>();
            using (UnityEditor.SerializedObject settings = new UnityEditor.SerializedObject(move))
            {
                settings.FindProperty("target").objectReferenceValue = template.transform;
                settings.ApplyModifiedPropertiesWithoutUndo();
            }
            StartGui();
            Gui.CalloutCamera = camera;
            UniTask<GuiResult<CalloutHint>> opening = Gui.OpenCalloutAsync<CalloutHint>(Gui, target);
            target.position += Vector3.right;
            yield return Until(() => opening.Status.IsCompleted());
            CalloutHint hint = Success(opening);
            AssertProjection(hint, camera, target.position);
            target.position += Vector3.right;
            yield return null;
            Gui.CalloutCamera = null;
            yield return Until(() => !hint.GetComponent<Canvas>().enabled);
            AssertProjection(hint, camera, target.position);
            Gui.CalloutCamera = camera;
            yield return Until(() => hint.GetComponent<Canvas>().enabled);
            AssertProjection(hint, camera, target.position);
        }
#endif
    }

    public sealed class CameraMotion : MonoBehaviour
    {
        public Transform target;
        public bool HasMoved { get; private set; }

        private void LateUpdate()
        {
            transform.position = new Vector3(0, Mathf.Sin(Time.frameCount), 0);
            target.position = new Vector3(Mathf.Cos(Time.frameCount), 0, 10);
            HasMoved = true;
        }
    }

    [GuiContent("hint")]
    public sealed class CalloutHint : CalloutBase { }
}

using System.Collections;
using System.Collections.Generic;
using Blanketmen.Hypnos.Gui;
using Cysharp.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace Blanketmen.Hypnos.Tests.Gui
{
    [Category("Behavior")]
    public sealed class GuiPointerTests : GuiFixture
    {
#if HYPNOS_TESTS_HAS_PHYSICS
        [UnityTest]
        public IEnumerator PhysicsRaycasterHitsDoNotCountAsGui()
        {
            Mouse mouse = AddDevice<Mouse>();
            Touchscreen screen = AddDevice<Touchscreen>();
            Vector2 center = new Vector2(Screen.width, Screen.height) * 0.5f;
            GameObject camera = new GameObject("Camera_World", typeof(Camera), typeof(PhysicsRaycaster));
            camera.transform.SetParent(Events.transform);
            camera.transform.position = Vector3.back * 10;
            GameObject world = new GameObject("World", typeof(BoxCollider));
            world.transform.SetParent(Events.transform);
            Physics.SyncTransforms();
            Prefab<HintsHud>("hints");
            StartGui();
            Success(Gui.OpenHudAsync<HintsHud>(Gui));
            InputSystem.QueueStateEvent(mouse, new MouseState { position = center });
            InputSystem.QueueStateEvent(screen, new TouchState { touchId = 11, position = center, phase = TouchPhase.Began });
            yield return null;
            List<RaycastResult> hits = new();
            Events.RaycastAll(new PointerEventData(Events) { position = center }, hits);
            Assert.IsTrue(hits.Exists(hit => hit.gameObject == world && hit.module is PhysicsRaycaster));
            Assert.IsFalse(Gui.IsMouseOverGui);
            Assert.IsFalse(Gui.IsTouchOverGui(11));
        }
#endif

        [UnityTest]
        public IEnumerator MouseAndTouchCountVisibleWindowDuringBothTransitions()
        {
            Mouse mouse = AddDevice<Mouse>();
            Touchscreen touch = AddDevice<Touchscreen>();
            Vector2 center = new Vector2(Screen.width, Screen.height) * .5f;
            ControlledTransition motion = Prefab<PanelWindow>("panel").gameObject.AddComponent<ControlledTransition>();
            motion.shouldHoldEntrance = motion.shouldHoldExit = true;
            StartGui();
            UniTask<GuiResult<PanelWindow>> opening = Gui.OpenWindowAsync<PanelWindow>(Gui);
            InputSystem.QueueStateEvent(mouse, new MouseState { position = center });
            InputSystem.QueueStateEvent(touch, new TouchState { touchId = 7, position = center, phase = TouchPhase.Began });
            yield return null;
            yield return null;
            Assert.IsFalse(opening.Status.IsCompleted());
            Assert.IsTrue(Gui.IsMouseOverGui && Gui.IsTouchOverGui(7));
            Instances<PanelWindow>()[0].GetComponent<ControlledTransition>().Complete();
            yield return Until(() => opening.Status.IsCompleted());
            UniTask closing = Success(opening).CloseAsync();
            yield return null;
            Assert.IsFalse(closing.Status.IsCompleted());
            Assert.IsTrue(Gui.IsMouseOverGui && Gui.IsTouchOverGui(7));
            Instances<PanelWindow>()[0].GetComponent<ControlledTransition>().Complete();
            yield return Until(() => closing.Status.IsCompleted());
            yield return null;
            Assert.IsFalse(Gui.IsMouseOverGui || Gui.IsTouchOverGui(7));
        }

        [UnityTest]
        public IEnumerator MouseAndIndividualTouchesCountOnlyGuiHitsAndUseLastInputPass()
        {
            Mouse mouse = AddDevice<Mouse>();
            Touchscreen screen = AddDevice<Touchscreen>();
            Vector2 center = new Vector2(Screen.width, Screen.height) * 0.5f;
            Vector2 corner = Vector2.one * 5;
            Button(Prefab<HintsHud>("hints"));
            Prefab<MenuScreen>("menu");
            StartGui();

            void Move(Vector2 position, Vector2 other, TouchPhase phase)
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = position });
                InputSystem.QueueStateEvent(screen, new TouchState { touchId = 11, position = position, phase = phase });
                InputSystem.QueueStateEvent(screen, new TouchState { touchId = 22, position = other, phase = phase });
            }
            void Check(bool isPrimaryOverGui, bool isOtherOverGui)
            {
                Assert.AreEqual(isPrimaryOverGui, Gui.IsMouseOverGui, "mouse");
                Assert.AreEqual(isPrimaryOverGui, Gui.IsTouchOverGui(11), "first touch");
                Assert.AreEqual(isOtherOverGui, Gui.IsTouchOverGui(22), "second touch");
            }

            Move(center, corner, TouchPhase.Began);
            yield return null;
            Check(false, false);
            HintsHud hud = Success(Gui.OpenHudAsync<HintsHud>(Gui));
            Canvas.ForceUpdateCanvases();
            yield return null;
            Check(true, false);
            Move(corner, center, TouchPhase.Moved);
            yield return null;
            Check(false, true);
            MenuScreen menu = Success(Gui.OpenScreenAsync<MenuScreen>());
            Assert.IsTrue(Gui.IsBlocking);
            Check(false, true);
            Assert.IsFalse(hud.GetComponent<Canvas>().enabled);
            yield return null;
            Check(true, true);
            Move(center, corner, TouchPhase.Moved);
            yield return null;
            Check(true, true);
            UniTask closing = menu.CloseAsync();
            Assert.IsFalse(Gui.IsBlocking);
            Check(true, true);
            yield return Until(() => closing.Status.IsCompleted());
            Check(true, false);
            Move(center, corner, TouchPhase.Ended);
            yield return null;
            Assert.IsFalse(Gui.IsTouchOverGui(11));
            Assert.IsFalse(Gui.IsTouchOverGui(22));
        }
    }
}

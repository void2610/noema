using System;
using System.Reflection;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Void2610.Noema.Tests
{
    /// <summary>
    /// 操作の合間にウィンドウが前面から外れても、次の操作がゲームの読む入力アクションに届くかを確かめる。
    /// Input System は前面から外れたときに仮想デバイスも止めるので、そのまま送るとイベントが捨てられ、押せたことだけが返る
    /// </summary>
    public sealed class VirtualDeviceFocusTests : InputTestFixture
    {
        private static readonly Vector2 Target = new(100f, 50f);

        private CancellationTokenSource _cancellation;

        public override void Setup()
        {
            base.Setup();
            _cancellation = new CancellationTokenSource();
            // Editor の既定ではゲームパッドだけ止まらないので、実機と同じくすべてのデバイスを止めさせる
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDevicesRespectGameViewFocus;
        }

        public override void TearDown()
        {
            _cancellation.Cancel();
            _cancellation.Dispose();
            base.TearDown();
        }

        [Test]
        public void 前面から外れた後も仮想マウスの押下が届く()
        {
            var driver = new InputSystemPointerDriver();
            using var click = Listen("<Mouse>/leftButton");
            _ = driver.DropAsync(Vector2.one, _cancellation.Token);
            InputSystem.Update();
            driver.Release();

            LoseFocus(Mouse.current);
            _ = driver.HoldAsync(Target, _cancellation.Token);
            InputSystem.Update();

            Assert.That(click.IsPressed(), Is.True);
            driver.Leave();
        }

        [Test]
        public void 前面から外れた後も仮想ゲームパッドの押下が届く()
        {
            var driver = new InputSystemNavigationDriver();
            using var submit = Listen("<Gamepad>/buttonSouth");
            _ = driver.PressAsync(UiNavigateDirection.Up, _cancellation.Token);
            InputSystem.Update();
            driver.Release();

            LoseFocus(Gamepad.current);
            _ = driver.PressButtonAsync(UiPadButton.South, _cancellation.Token);
            InputSystem.Update();

            Assert.That(submit.IsPressed(), Is.True);
            driver.Release();
        }

        [Test]
        public void 前面から外れた後も仮想キーボードの押下が届く()
        {
            var driver = new InputSystemNavigationDriver();
            using var submit = Listen("<Keyboard>/enter");
            _ = driver.PressKeyAsync("Space", _cancellation.Token);
            InputSystem.Update();
            driver.Release();

            LoseFocus(Keyboard.current);
            _ = driver.PressKeyAsync("Enter", _cancellation.Token);
            InputSystem.Update();

            Assert.That(submit.IsPressed(), Is.True);
            driver.Release();
        }

        private static InputAction Listen(string binding)
        {
            var action = new InputAction(type: InputActionType.Button, binding: binding);
            action.Enable();
            return action;
        }

        // テストの土台が持つ、前面から外れたことを知らせる口は公開されていない
        private void LoseFocus(InputDevice device)
        {
            var runtime = typeof(InputTestFixture).GetProperty("runtime", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(this);
            runtime.GetType().GetMethod("PlayerFocusLost").Invoke(runtime, Array.Empty<object>());
            Assert.That(device.enabled, Is.False, "前提: 前面から外れると、仮想デバイスが止まる");
        }
    }
}

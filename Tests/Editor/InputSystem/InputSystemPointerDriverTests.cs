using System.Reflection;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Void2610.Noema.Tests
{
    /// <summary>
    /// 仮想マウスの位置が、ゲームの読む入力アクションに届くかを確かめる。
    /// コマンドは Editor の更新の中で走ることがあり、そこではデバイスを読むと Editor 側の値が返る
    /// </summary>
    public sealed class InputSystemPointerDriverTests : InputTestFixture
    {
        private static readonly Vector2 Target = new(100f, 50f);
        // 左の別ディスプレイにあるカーソル。位置の大きさが Target より大きい
        private static readonly Vector2 RealPosition = new(-1752f, 364f);

        private InputSystemPointerDriver _driver;
        private CancellationTokenSource _cancellation;
        private InputAction _position;

        public override void Setup()
        {
            base.Setup();
            _driver = new InputSystemPointerDriver();
            _cancellation = new CancellationTokenSource();
            _position = new InputAction(type: InputActionType.Value, binding: "<Mouse>/position");
            _position.Enable();
        }

        public override void TearDown()
        {
            _cancellation.Cancel();
            _cancellation.Dispose();
            _driver.Leave();
            _position.Dispose();
            base.TearDown();
        }

        [Test]
        public void 実マウスが遠くにあっても仮想マウスの位置が届き離すと元の状態に戻る([Values] bool realMouseIsEnabled)
        {
            var real = InputSystem.AddDevice<Mouse>();
            Set(real.position, RealPosition);
            InputState.Change(real.position, RealPosition, InputUpdateType.Editor);
            if (!realMouseIsEnabled) InputSystem.DisableDevice(real);

            UpdateEditor();
            _ = _driver.MoveAsync(Target, _cancellation.Token);
            InputSystem.Update();

            // 作った直後は 1 px ずらした位置を先に読ませる
            Assert.That(_position.ReadValue<Vector2>(), Is.EqualTo(Target + Vector2.right));
            _driver.Release();
            Assert.That(real.enabled, Is.EqualTo(realMouseIsEnabled));
        }

        [Test]
        public void 同じ位置へ動かすときは一度ずらして動いたと読ませる()
        {
            _ = _driver.DropAsync(Target, _cancellation.Token);
            InputSystem.Update();

            UpdateEditor();
            _ = _driver.MoveAsync(Target, _cancellation.Token);
            InputSystem.Update();

            Assert.That(_position.ReadValue<Vector2>(), Is.EqualTo(Target + Vector2.right));
        }

        // 更新の種類を選んで走らせる口は公開されていない
        private static void UpdateEditor()
        {
            var update = typeof(InputSystem).GetMethod("Update", BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(InputUpdateType) }, null);
            update.Invoke(null, new object[] { InputUpdateType.Editor });
        }
    }
}

using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Void2610.Noema
{
    /// <summary>
    /// 仮想マウスを追加し、状態イベントを Input System へ流して実入力と同じ経路でゲームへ届けるドライバ。
    /// 操作中は実マウスを無効化する (位置が Value 型アクションの場合、複数デバイスでは値の大きい側が勝ち、仮想側の位置が無視されうるため)
    /// </summary>
    public sealed class InputSystemPointerDriver : IUiPointerDragDriver
    {
        private const string DEVICE_NAME = "NoemaVirtualMouse";
        // 状態イベントは次の Input System 更新で処理され、それを読む Update / アクションのコールバックはさらに後になる
        private const int FRAMES_PER_STEP = 2;
        private const float SAME_POSITION_EPSILON = 0.5f;

        private static InputSystemPointerDriver _installed;

        // 位置を 0 に戻した実マウス。値はこちらで止めたか (元から止まっていたものは、片付けで有効にしない)
        private readonly Dictionary<InputDevice, bool> _silencedMice = new();
        private Mouse _mouse;
        // 最後に送った位置。デバイスから読むと、Editor の更新の中では Editor 側の古い値が返る
        private Vector2 _position;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Install()
        {
            // Domain Reload 無効時は前回の Play の購読が残るため外してから付け直す
            if (_installed != null) Application.quitting -= _installed.Dispose;
            _installed = new InputSystemPointerDriver();
            UiWorldPointer.Driver = _installed;
            // Play を抜けたら実マウスを戻し、仮想マウスを消す (Editor で人の操作を奪ったままにしない)
            Application.quitting += _installed.Dispose;
        }

        public async Awaitable MoveAsync(Vector2 screenPosition, CancellationToken cancellationToken)
        {
            var created = _mouse == null || !_mouse.added;
            var mouse = Acquire();
            // 位置の値が変わらないとアクションの performed が出ず、ゲームは直前に実マウスが残した位置を持ち続けるため、同じ位置へは一度ずらしてから戻す
            if (!created && Vector2.Distance(_position, screenPosition) < SAME_POSITION_EPSILON)
            {
                Send(mouse, screenPosition + Vector2.right);
                await Awaitable.NextFrameAsync(cancellationToken);
            }
            // 実マウスの無い環境では、作った直後の位置が最初に観測される位置になり、位置の変化で判定するホバー選択が動いたと見なさないため、ずらした位置を先に読ませる
            else if (created)
            {
                Send(mouse, screenPosition + Vector2.right);
                await WaitFramesAsync(cancellationToken);
            }
            Send(mouse, screenPosition);
            await WaitFramesAsync(cancellationToken);
        }

        public async Awaitable ClickAsync(Vector2 screenPosition, CancellationToken cancellationToken)
        {
            await MoveAsync(screenPosition, cancellationToken);
            await PressAsync(screenPosition, cancellationToken);
        }

        public async Awaitable PressAsync(Vector2 screenPosition, CancellationToken cancellationToken)
        {
            Send(Acquire(), screenPosition, true);
            await WaitFramesAsync(cancellationToken);
            Send(_mouse, screenPosition);
            await WaitFramesAsync(cancellationToken);
        }

        public async Awaitable HoldAsync(Vector2 screenPosition, CancellationToken cancellationToken)
        {
            Send(Acquire(), screenPosition, true);
            await WaitFramesAsync(cancellationToken);
        }

        public async Awaitable DropAsync(Vector2 screenPosition, CancellationToken cancellationToken)
        {
            Send(Acquire(), screenPosition);
            await WaitFramesAsync(cancellationToken);
        }

        public void Release()
        {
            GameInputRouting.Release(this);
            foreach (var (device, disabledHere) in _silencedMice)
            {
                if (disabledHere && device.added) InputSystem.EnableDevice(device);
            }
            _silencedMice.Clear();
        }

        public void Leave()
        {
            Release();
            if (_mouse != null && _mouse.added) InputSystem.RemoveDevice(_mouse);
            _mouse = null;
        }

        private Mouse Acquire()
        {
            GameInputRouting.Acquire(this);
            if (_mouse == null || !_mouse.added) _mouse = InputSystem.AddDevice<Mouse>(DEVICE_NAME);
            foreach (var device in InputSystem.devices)
            {
                if (device is not Mouse || device == _mouse) continue;
                var known = _silencedMice.TryGetValue(device, out var disabledHere);
                if (known && !device.enabled) continue;
                // Value 型アクションは位置の大きい側を使うので、実マウスの位置も 0 に戻す。無効化は位置を残し、Editor の更新の中では Editor 側の古い位置を書き戻すので、戻すのは止めた後にする
                _silencedMice[device] = disabledHere || device.enabled;
                if (device.enabled) InputSystem.DisableDevice(device);
                InputSystem.ResetDevice(device, alsoResetDontResetControls: true);
            }
            _mouse.MakeCurrent();
            return _mouse;
        }

        private void Send(Mouse mouse, Vector2 screenPosition, bool pressed = false)
        {
            _position = screenPosition;
            InputSystem.QueueStateEvent(mouse, new MouseState { position = screenPosition }.WithButton(MouseButton.Left, pressed));
        }

        private void Dispose() => Leave();

        private static async Awaitable WaitFramesAsync(CancellationToken cancellationToken)
        {
            for (var i = 0; i < FRAMES_PER_STEP; i++) await Awaitable.NextFrameAsync(cancellationToken);
        }
    }
}

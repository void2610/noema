using System.Threading;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace Void2610.Noema
{
    /// <summary>
    /// 仮想ゲームパッドと仮想キーボードを追加し、十字キー・ボタン・キーの状態イベントを Input System へ流して実入力と同じ経路でゲームへ届けるドライバ。
    /// 実ゲームパッドは止めない (十字キーは離していれば 0 で、押した仮想側の値が勝つため)
    /// </summary>
    public sealed class InputSystemNavigationDriver : IUiNavigationDriver, IUiPadButtonDriver, IUiPadHoldDriver, IUiKeyDriver
    {
        private const string DEVICE_NAME = "NoemaVirtualGamepad";
        private const string KEYBOARD_DEVICE_NAME = "NoemaVirtualKeyboard";
        // 状態イベントは次の Input System 更新で処理され、それを読む Update / アクションのコールバックはさらに後になる
        private const int FRAMES_PER_STEP = 2;
        // 押した状態を読ませるのは 1 フレームだけにする。2 フレーム見せると、そのフレームが重いときに押しっぱなしのリピート (実時間) が出て二度動く
        private const int PRESSED_FRAMES = 1;

        private static InputSystemNavigationDriver _installed;

        // 押したままのボタンが残っている間は、コマンドの合間も入力をゲームへ回し続ける (離したときに設定を戻す)
        private readonly object _holdOwner = new();
        private readonly System.Collections.Generic.HashSet<GamepadButton> _held = new();
        private Gamepad _gamepad;
        private Keyboard _keyboard;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Install()
        {
            // Domain Reload 無効時は前回の Play の購読が残るため外してから付け直す
            if (_installed != null) Application.quitting -= _installed.Dispose;
            _installed = new InputSystemNavigationDriver();
            UiNavigation.Driver = _installed;
            Application.quitting += _installed.Dispose;
        }

        public Awaitable PressAsync(UiNavigateDirection direction, CancellationToken cancellationToken) => PressAsync(ToButtons(direction), cancellationToken);

        public Awaitable PressButtonAsync(UiPadButton button, CancellationToken cancellationToken) => PressAsync(new[] { ToButton(button) }, cancellationToken);

        public async Awaitable HoldButtonAsync(UiPadButton button, CancellationToken cancellationToken)
        {
            var gamepad = Acquire();
            GameInputRouting.Acquire(_holdOwner);
            _held.Add(ToButton(button));
            InputSystem.QueueStateEvent(gamepad, HeldState());
            await WaitFramesAsync(cancellationToken);
            Release();
        }

        public async Awaitable ReleaseButtonAsync(UiPadButton button, CancellationToken cancellationToken)
        {
            if (!_held.Remove(ToButton(button))) return;
            var gamepad = Acquire();
            InputSystem.QueueStateEvent(gamepad, HeldState());
            await WaitFramesAsync(cancellationToken);
            Release();
            if (_held.Count == 0) GameInputRouting.Release(_holdOwner);
        }

        // 数値の文字列 ("27" 等) は Key の値として解釈されてしまうため受け付けない
        public bool IsKnownKey(string key) => !char.IsDigit(key[0]) && System.Enum.TryParse<Key>(key, true, out var parsed) && parsed != Key.None && System.Enum.IsDefined(typeof(Key), parsed);

        public async Awaitable PressKeyAsync(string key, CancellationToken cancellationToken)
        {
            var keyboard = AcquireKeyboard();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(System.Enum.Parse<Key>(key, true)));
            await WaitFramesAsync(PRESSED_FRAMES, cancellationToken);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            await WaitFramesAsync(cancellationToken);
        }

        private async Awaitable PressAsync(GamepadButton[] buttons, CancellationToken cancellationToken)
        {
            var gamepad = Acquire();
            var pressed = HeldState();
            foreach (var button in buttons) pressed = WithPressed(pressed, button);
            InputSystem.QueueStateEvent(gamepad, pressed);
            await WaitFramesAsync(PRESSED_FRAMES, cancellationToken);
            // 離しを届けないと、次の押下が同じ向きのときに新しい押下として扱われない
            InputSystem.QueueStateEvent(gamepad, HeldState());
            await WaitFramesAsync(cancellationToken);
        }

        public void Release() => GameInputRouting.Release(this);

        private Gamepad Acquire()
        {
            GameInputRouting.Acquire(this);
            if (_gamepad == null || !_gamepad.added) _gamepad = InputSystem.AddDevice<Gamepad>(DEVICE_NAME);
            // Gamepad.current で修飾ボタン (LB など) を見るゲームが、仮想側の状態を読むようにする
            _gamepad.MakeCurrent();
            return _gamepad;
        }

        private GamepadState HeldState()
        {
            var state = new GamepadState();
            foreach (var held in _held) state = WithPressed(state, held);
            return state;
        }

        // トリガーはビットのボタンでなくアナログ値なので WithButton では押せず、引き切った値にする
        private static GamepadState WithPressed(GamepadState state, GamepadButton button)
        {
            switch (button)
            {
                case GamepadButton.LeftTrigger:
                    state.leftTrigger = 1f;
                    return state;
                case GamepadButton.RightTrigger:
                    state.rightTrigger = 1f;
                    return state;
                default:
                    return state.WithButton(button);
            }
        }

        private Keyboard AcquireKeyboard()
        {
            GameInputRouting.Acquire(this);
            if (_keyboard == null || !_keyboard.added) _keyboard = InputSystem.AddDevice<Keyboard>(KEYBOARD_DEVICE_NAME);
            // Keyboard.current でキーを見るゲームが、仮想側の状態を読むようにする
            _keyboard.MakeCurrent();
            return _keyboard;
        }

        private void Dispose()
        {
            Release();
            _held.Clear();
            GameInputRouting.Release(_holdOwner);
            if (_gamepad != null && _gamepad.added) InputSystem.RemoveDevice(_gamepad);
            _gamepad = null;
            if (_keyboard != null && _keyboard.added) InputSystem.RemoveDevice(_keyboard);
            _keyboard = null;
        }

        private static GamepadButton[] ToButtons(UiNavigateDirection direction) => direction switch
        {
            UiNavigateDirection.Up => new[] { GamepadButton.DpadUp },
            UiNavigateDirection.Down => new[] { GamepadButton.DpadDown },
            UiNavigateDirection.Left => new[] { GamepadButton.DpadLeft },
            UiNavigateDirection.Right => new[] { GamepadButton.DpadRight },
            UiNavigateDirection.UpLeft => new[] { GamepadButton.DpadUp, GamepadButton.DpadLeft },
            UiNavigateDirection.UpRight => new[] { GamepadButton.DpadUp, GamepadButton.DpadRight },
            UiNavigateDirection.DownLeft => new[] { GamepadButton.DpadDown, GamepadButton.DpadLeft },
            _ => new[] { GamepadButton.DpadDown, GamepadButton.DpadRight },
        };

        private static GamepadButton ToButton(UiPadButton button) => button switch
        {
            UiPadButton.South => GamepadButton.South,
            UiPadButton.East => GamepadButton.East,
            UiPadButton.West => GamepadButton.West,
            UiPadButton.North => GamepadButton.North,
            UiPadButton.LeftShoulder => GamepadButton.LeftShoulder,
            UiPadButton.RightShoulder => GamepadButton.RightShoulder,
            UiPadButton.Start => GamepadButton.Start,
            UiPadButton.DpadUp => GamepadButton.DpadUp,
            UiPadButton.DpadDown => GamepadButton.DpadDown,
            UiPadButton.DpadLeft => GamepadButton.DpadLeft,
            UiPadButton.DpadRight => GamepadButton.DpadRight,
            UiPadButton.LeftStickPress => GamepadButton.LeftStick,
            UiPadButton.RightStickPress => GamepadButton.RightStick,
            UiPadButton.LeftTrigger => GamepadButton.LeftTrigger,
            UiPadButton.RightTrigger => GamepadButton.RightTrigger,
            _ => GamepadButton.Select,
        };

        private static Awaitable WaitFramesAsync(CancellationToken cancellationToken) => WaitFramesAsync(FRAMES_PER_STEP, cancellationToken);

        private static async Awaitable WaitFramesAsync(int frames, CancellationToken cancellationToken)
        {
            for (var i = 0; i < frames; i++) await Awaitable.NextFrameAsync(cancellationToken);
        }
    }
}

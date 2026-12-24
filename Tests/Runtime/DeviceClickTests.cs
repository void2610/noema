using System;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Void2610.Noema.Tests
{
    /// <summary>
    /// 仮想マウスで押した uGUI のボタンに、実際の EventSystem がクリックを届けるかを確かめる。
    /// 利用側のシナリオと同じ Play の中で続けて走るため、残っている画面や EventSystem に左右されないようにする
    /// </summary>
    public sealed class DeviceClickTests
    {
        private const string TEST_ASSEMBLY = "Void2610.Noema.PlayMode.Tests";
        private const string BUTTON_ID = "NoemaTestCanvas/Button";
        private const float BUTTON_SIZE = 200f;

        private IDisposable _prefixScope;
        private EventSystem[] _otherEventSystems;
        private GameObject _eventSystem;
        private GameObject _canvas;
        private RectTransform _button;
        private int _clicks;

        [SetUp]
        public void SetUp()
        {
            // 選択中の要素を追う利用側の部品がボタンを指すと、ID がその部品のものに変わる
            _prefixScope = NoemaConfig.PushProjectAssemblyPrefix(TEST_ASSEMBLY);
            _otherEventSystems = Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None);
            foreach (var other in _otherEventSystems) other.enabled = false;
            _eventSystem = new GameObject("NoemaTestEventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            _eventSystem.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            _canvas = new GameObject("NoemaTestCanvas", typeof(Canvas), typeof(GraphicRaycaster));
            var canvas = _canvas.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            var button = new GameObject("Button", typeof(Image), typeof(Button));
            _button = (RectTransform)button.transform;
            _button.SetParent(_canvas.transform, false);
            _button.sizeDelta = new Vector2(BUTTON_SIZE, BUTTON_SIZE);
            _clicks = 0;
            button.GetComponent<Button>().onClick.AddListener(() => _clicks++);
        }

        [TearDown]
        public void TearDown()
        {
            UiWorldPointer.Driver.Leave();
            Object.DestroyImmediate(_canvas);
            Object.DestroyImmediate(_eventSystem);
            foreach (var other in _otherEventSystems.Where(other => other)) other.enabled = true;
            _prefixScope.Dispose();
        }

        [Test]
        public async Task 押してから離すまでに要素がポインタの下から外れたら_いまの位置で押し直す()
        {
            _button.gameObject.AddComponent<EscapeOnFirstPress>();
            await WaitForLayoutAsync();

            var result = await UiWorldPointer.DeviceClickAsync(UiQuery.FindById(BUTTON_ID));

            Assert.That(result.Success, Is.True, result.Message);
            Assert.That(_clicks, Is.EqualTo(1));
        }

        [Test]
        public async Task 中心が画面の外にあるときは_見えている点のうち中心に近い点を押す()
        {
            _button.anchorMin = _button.anchorMax = new Vector2(0.5f, 0f);
            _button.anchoredPosition = new Vector2(0f, -10f);
            await WaitForLayoutAsync();
            var node = UiQuery.FindById(BUTTON_ID);

            Assert.That(UiPointer.TryFindReachablePoint(node, out var point, out var failure), Is.True, failure.Message);
            Assert.That(point.x, Is.EqualTo(node.ScreenBounds.center.x).Within(1f));
        }

        // Raycast に当たるのは Canvas が一度更新された後。EndOfFrameAsync は batchmode で返らないので、次のフレームを 2 回待つ
        private static async Awaitable WaitForLayoutAsync()
        {
            await Awaitable.NextFrameAsync();
            await Awaitable.NextFrameAsync();
        }

        /// <summary>最初に押されたときだけ、ポインタの下から逃げる</summary>
        private sealed class EscapeOnFirstPress : MonoBehaviour, IPointerDownHandler
        {
            private bool _escaped;

            public void OnPointerDown(PointerEventData eventData)
            {
                if (_escaped) return;
                _escaped = true;
                ((RectTransform)transform).anchoredPosition += new Vector2(BUTTON_SIZE * 1.5f, 0f);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using UnityEngine;

namespace Void2610.Noema
{
    /// <summary>
    /// ワールド要素を実入力デバイス経由で操作するドライバ。デバイス層 (Input System 等) の実装を差し込む
    /// </summary>
    public interface IUiPointerDriver
    {
        /// <summary>ポインタを screenPosition へ動かし、ゲーム側が位置を読むまで待つ。他のポインタは操作が終わるまで止める</summary>
        Awaitable MoveAsync(Vector2 screenPosition, CancellationToken cancellationToken);

        /// <summary>screenPosition へ動かして左ボタンを押して離し、ゲーム側が押下を読むまで待つ</summary>
        Awaitable ClickAsync(Vector2 screenPosition, CancellationToken cancellationToken);

        /// <summary>ポインタを screenPosition に置いたまま左ボタンを押して離し、ゲーム側が押下を読むまで待つ (MoveAsync の後に使う)</summary>
        Awaitable PressAsync(Vector2 screenPosition, CancellationToken cancellationToken);

        /// <summary>止めていた他のポインタを戻し、操作用のポインタを片付ける</summary>
        void Release();

        /// <summary>操作用のポインタを画面から取り除き、ゲーム側のホバーを解く (次に動かすときに付け直す)</summary>
        void Leave();
    }

    /// <summary>
    /// 左ボタンを押したままポインタを動かせるドライバ。<see cref="UiWorldPointer.DeviceDragAsync"/> が使う
    /// </summary>
    public interface IUiPointerDragDriver : IUiPointerDriver
    {
        /// <summary>左ボタンを押したままポインタを screenPosition へ動かし、ゲーム側が読むまで待つ。押していなければその位置で押し始める</summary>
        Awaitable HoldAsync(Vector2 screenPosition, CancellationToken cancellationToken);

        /// <summary>screenPosition で左ボタンを離し、ゲーム側が読むまで待つ</summary>
        Awaitable DropAsync(Vector2 screenPosition, CancellationToken cancellationToken);
    }

    /// <summary>
    /// <see cref="IUiNodeProvider"/> が供給したワールド要素への操作。EventSystem ではなく入力デバイスへ入力を流すため、
    /// ゲームが読む入力アクション (クリック・ポインタ位置) の配線まで含めて検証される
    /// </summary>
    public static class UiWorldPointer
    {
        /// <summary>デバイス層の実装。noema の Input System 連携 asmdef が起動時に設定する</summary>
        public static IUiPointerDriver Driver;

        public static UiPointer.ClickResult Probe(UiNode node)
        {
            if (node == null) return new UiPointer.ClickResult(false, "node not found");
            if (!node.IsWorld) return UiPointer.Probe(node);
            if (!node.Visible) return new UiPointer.ClickResult(false, $"'{node.Id}' is not visible");
            if (!node.Interactable) return new UiPointer.ClickResult(false, $"'{node.Id}' is not interactable");
            // 画面外かどうかは描画カメラを知っているプロバイダが判定する (Editor 非フォーカス時の Screen サイズは Game View と一致しない)
            var reason = node.Provider.Probe(node, node.ScreenBounds.center);
            return reason == null ? new UiPointer.ClickResult(true, node.Id) : new UiPointer.ClickResult(false, reason);
        }

        // ポインタを動かしている間に要素が動いたとみなす距離 (ピクセル)
        private const float SETTLED_DISTANCE = 1f;
        // 動く要素を追いかけ直す長さ (実時間の秒)。フレームレートが高いと回数はすぐ尽き、低いと 1 回で時間が尽きるので、回数の下限も持つ
        private const float FOLLOW_SECONDS = 2f;
        private const int MIN_FOLLOW_ATTEMPTS = 10;

        public static async Awaitable<UiPointer.ClickResult> ClickAsync(UiNode node, CancellationToken cancellationToken = default)
        {
            if (node != null && !node.IsWorld) return UiPointer.Click(node);
            var probe = Probe(node);
            if (!probe.Success) return probe;
            if (Driver == null) return new UiPointer.ClickResult(false, "IUiPointerDriver が未設定 (Input System 連携が無効)");
            try
            {
                // ポインタを動かす数フレームの間にカメラの追従等で要素が動くと、押した瞬間には別の要素を押してしまう。
                // 動かした後に位置を取り直し、止まっていてそこで届くことを確かめてから押す
                var current = node;
                var startedAt = Time.realtimeSinceStartup;
                for (var attempt = 0; CanFollow(attempt, startedAt); attempt++)
                {
                    var point = current.ScreenBounds.center;
                    await Driver.MoveAsync(point, cancellationToken);
                    var refreshed = UiQuery.FindById(current.Id);
                    if (refreshed == null) return new UiPointer.ClickResult(false, $"'{current.Id}' disappeared while moving the pointer");
                    var settled = (refreshed.ScreenBounds.center - point).sqrMagnitude <= SETTLED_DISTANCE * SETTLED_DISTANCE;
                    probe = Probe(refreshed);
                    if (settled && probe.Success)
                    {
                        await Driver.PressAsync(point, cancellationToken);
                        return new UiPointer.ClickResult(true, node.Id);
                    }
                    if (!probe.Success && settled) return probe;
                    current = refreshed;
                }
                return new UiPointer.ClickResult(false, $"'{node.Id}' kept moving on screen ({FOLLOW_SECONDS} seconds)");
            }
            finally
            {
                Driver.Release();
            }
        }

        /// <summary>
        /// uGUI の要素でも EventSystem へ直接イベントを送らず、見えている点を入力デバイス (仮想マウス) で押す。
        /// ゲームが EventSystem ではなく入力アクション (Click / Submit) を購読している UI (全画面のオーバーレイ等) を操作するため
        /// </summary>
        public static async Awaitable<UiPointer.ClickResult> DeviceClickAsync(UiNode node, CancellationToken cancellationToken = default)
        {
            if (node == null) return new UiPointer.ClickResult(false, "node not found");
            if (node.IsWorld) return await ClickAsync(node, cancellationToken);
            if (!node.Visible) return new UiPointer.ClickResult(false, $"'{node.Id}' is not visible");
            if (!TryFindDevicePressPoint(node, out var point, out var failure)) return failure;
            if (Driver == null) return new UiPointer.ClickResult(false, "IUiPointerDriver が未設定 (Input System 連携が無効)");
            try
            {
                // 入場演出などで要素が動いている間に押すと空振りするため、動かした後に押す点を取り直し、止まってから押す
                var startedAt = Time.realtimeSinceStartup;
                for (var attempt = 0; CanFollow(attempt, startedAt); attempt++)
                {
                    await Driver.MoveAsync(point, cancellationToken);
                    var refreshed = UiQuery.FindById(node.Id);
                    if (refreshed == null) return new UiPointer.ClickResult(false, $"'{node.Id}' disappeared while moving the pointer");
                    if (!refreshed.Visible) return new UiPointer.ClickResult(false, $"'{node.Id}' is not visible");
                    if (!TryFindDevicePressPoint(refreshed, out var refreshedPoint, out failure)) return failure;
                    var settled = (refreshedPoint - point).sqrMagnitude <= SETTLED_DISTANCE * SETTLED_DISTANCE;
                    if (settled && await TryPressAsync(refreshed, point, cancellationToken)) return new UiPointer.ClickResult(true, node.Id);
                    point = refreshedPoint;
                }
                return new UiPointer.ClickResult(false, $"'{node.Id}' kept moving on screen ({FOLLOW_SECONDS} seconds)");
            }
            finally
            {
                Driver.Release();
            }
        }

        /// <summary>
        /// node の point を押して離す。押してから離すまでに要素がポインタの下から外れ、EventSystem がクリックを届けなかったときだけ false。
        /// 押したことで消えた要素や、EventSystem を通さず入力アクションで受ける要素は、押せたとみなす
        /// </summary>
        private static async Awaitable<bool> TryPressAsync(UiNode node, Vector2 point, CancellationToken cancellationToken)
        {
            if (!IsPressable(node))
            {
                await Driver.PressAsync(point, cancellationToken);
                return true;
            }
            var handler = UiPointer.FindClickHandler(point);
            if (handler == null) return false;
            var receipt = handler.AddComponent<UiClickReceipt>();
            try
            {
                await Driver.PressAsync(point, cancellationToken);
            }
            finally
            {
                if (receipt) UnityEngine.Object.Destroy(receipt);
            }
            if (receipt.Received) return true;
            var current = UiQuery.FindById(node.Id);
            return current is not { Visible: true } || UiPointer.IsClickHandledBy(point, current.GameObject) || !TryFindDevicePressPoint(current, out _, out _);
        }

        /// <summary>
        /// from を入力デバイス (仮想マウス) で掴み、via を順に通って to の上で離す。uGUI の要素とワールド要素のどちらへも運べる。
        /// 途中と離す位置は要素の矩形の中心で、動かしている間に要素が動いたら追いかけ直す。離した先が受け取ったかは利用側の状態で確かめる
        /// </summary>
        public static async Awaitable<UiPointer.ClickResult> DeviceDragAsync(UiNode from, UiNode to, IReadOnlyList<UiNode> via = null, CancellationToken cancellationToken = default)
        {
            if (from == null) return new UiPointer.ClickResult(false, "drag source not found");
            if (to == null) return new UiPointer.ClickResult(false, "drop target not found");
            var grab = ProbeGrab(from, out var held);
            if (!grab.Success) return grab;
            if (Driver is not IUiPointerDragDriver driver) return new UiPointer.ClickResult(false, "IUiPointerDragDriver が未設定 (Input System 連携が無効)");
            var holding = false;
            try
            {
                // 掴む要素が入場演出などで動いている間は掴まず、止まってから掴む
                var startedAt = Time.realtimeSinceStartup;
                for (var attempt = 0; !holding; attempt++)
                {
                    if (!CanFollow(attempt, startedAt)) return new UiPointer.ClickResult(false, $"'{from.Id}' kept moving on screen ({FOLLOW_SECONDS} seconds)");
                    var aimed = held;
                    await driver.MoveAsync(aimed, cancellationToken);
                    grab = ProbeGrab(UiQuery.FindById(from.Id), out held);
                    if (!grab.Success) return grab;
                    holding = (held - aimed).sqrMagnitude <= SETTLED_DISTANCE * SETTLED_DISTANCE;
                }
                await driver.HoldAsync(held, cancellationToken);
                foreach (var stop in (via ?? Array.Empty<UiNode>()).Append(to))
                {
                    var settled = false;
                    startedAt = Time.realtimeSinceStartup;
                    for (var attempt = 0; !settled && CanFollow(attempt, startedAt); attempt++)
                    {
                        var current = UiQuery.FindById(stop.Id);
                        if (current is not { Visible: true }) return new UiPointer.ClickResult(false, $"'{stop.Id}' is not visible while dragging");
                        held = current.ScreenBounds.center;
                        await driver.HoldAsync(held, cancellationToken);
                        var refreshed = UiQuery.FindById(stop.Id);
                        settled = refreshed != null && (refreshed.ScreenBounds.center - held).sqrMagnitude <= SETTLED_DISTANCE * SETTLED_DISTANCE;
                    }
                    if (!settled) return new UiPointer.ClickResult(false, $"'{stop.Id}' kept moving on screen ({FOLLOW_SECONDS} seconds)");
                }
                holding = false;
                await driver.DropAsync(held, cancellationToken);
                return new UiPointer.ClickResult(true, $"{from.Id} -> {to.Id}");
            }
            finally
            {
                // 途中で打ち切っても、ボタンを押したままの仮想マウスを残さない
                if (holding) await driver.DropAsync(held, CancellationToken.None);
                driver.Release();
            }
        }

        /// <summary>いま掴めるか (見えていて、掴む点に届くか) を、何も押さずに調べる</summary>
        public static UiPointer.ClickResult ProbeGrab(UiNode node, out Vector2 point)
        {
            point = default;
            if (node == null) return new UiPointer.ClickResult(false, "drag source not found");
            if (!node.Visible) return new UiPointer.ClickResult(false, $"'{node.Id}' is not visible");
            return TryFindDevicePressPoint(node, out point, out var failure) ? new UiPointer.ClickResult(true, node.Id) : failure;
        }

        private static bool CanFollow(int attempt, float startedAt) => attempt < MIN_FOLLOW_ATTEMPTS || Time.realtimeSinceStartup - startedAt < FOLLOW_SECONDS;

        // EventSystem からクリックを受ける要素か
        private static bool IsPressable(UiNode node) => node.Role is UiRole.Button or UiRole.Checkbox or UiRole.Clickable;

        // 押す位置は実 Raycast で届く点にする。クリックハンドラを持たない要素は矩形の中心を押す
        private static bool TryFindDevicePressPoint(UiNode node, out Vector2 point, out UiPointer.ClickResult failure)
        {
            if (IsPressable(node)) return UiPointer.TryFindReachablePoint(node, out point, out failure);
            point = node.ScreenBounds.center;
            failure = default;
            return true;
        }

        /// <summary>ポインタを node に乗せたままにする (ホバー表示の観測用)。外すときは <see cref="Unhover"/></summary>
        public static async Awaitable<UiPointer.ClickResult> HoverAsync(UiNode node, CancellationToken cancellationToken = default)
        {
            if (node != null && !node.IsWorld) return UiPointer.Hover(node);
            if (node == null) return new UiPointer.ClickResult(false, "node not found");
            if (!node.Visible) return new UiPointer.ClickResult(false, $"'{node.Id}' is not visible");
            var reason = node.Provider.Probe(node, node.ScreenBounds.center);
            if (reason != null) return new UiPointer.ClickResult(false, reason);
            if (Driver == null) return new UiPointer.ClickResult(false, "IUiPointerDriver が未設定 (Input System 連携が無効)");
            // クリックと同じく、ポインタを動かしている間に要素が動いたら追いかけ直す
            var current = node;
            var startedAt = Time.realtimeSinceStartup;
            for (var attempt = 0; CanFollow(attempt, startedAt); attempt++)
            {
                var point = current.ScreenBounds.center;
                await Driver.MoveAsync(point, cancellationToken);
                var refreshed = UiQuery.FindById(current.Id);
                if (refreshed == null) return new UiPointer.ClickResult(false, $"'{current.Id}' disappeared while moving the pointer");
                if ((refreshed.ScreenBounds.center - point).sqrMagnitude <= SETTLED_DISTANCE * SETTLED_DISTANCE) return new UiPointer.ClickResult(true, node.Id);
                current = refreshed;
            }
            return new UiPointer.ClickResult(false, $"'{node.Id}' kept moving on screen ({FOLLOW_SECONDS} seconds)");
        }

        /// <summary>
        /// uGUI の要素でも EventSystem へ直接イベントを送らず、要素の上へ入力デバイス (仮想マウス) を動かして乗せたままにする。
        /// ポインタの位置を入力デバイスから読むホバー選択 (arinn など) を操作するため。押せる要素は実 Raycast で届く点へ、届く点が無ければ矩形の中心へ動かす (背面へのホバーが無視されることの確認に使う)。外すときは <see cref="Unhover"/>
        /// </summary>
        public static async Awaitable<UiPointer.ClickResult> DeviceHoverAsync(UiNode node, CancellationToken cancellationToken = default)
        {
            if (node == null) return new UiPointer.ClickResult(false, "node not found");
            if (node.IsWorld) return await HoverAsync(node, cancellationToken);
            if (!node.Visible) return new UiPointer.ClickResult(false, $"'{node.Id}' is not visible");
            if (Driver == null) return new UiPointer.ClickResult(false, "IUiPointerDriver が未設定 (Input System 連携が無効)");
            var point = IsPressable(node) && UiPointer.TryFindReachablePoint(node, out var reachable, out _)
                ? reachable
                : node.ScreenBounds.center;
            await Driver.MoveAsync(point, cancellationToken);
            return new UiPointer.ClickResult(true, node.Id);
        }

        /// <summary>uGUI のホバーを外し、ワールド側で止めていた実ポインタも戻す</summary>
        public static UiPointer.ClickResult Unhover()
        {
            Driver?.Release();
            return UiPointer.Unhover();
        }
    }
}

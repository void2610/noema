# Changelog

## [Unreleased]

### Added
- LiminalPalette コマンド `Ui/SameAlpha`: 2 つのノードの実効 alpha を同じ呼び出しの中で読んで比べる。一緒にフェードするはずの 2 つを、別々に読む間にフレームが進むことなく比べられる
- `UiNavigation.NavigateAsync` / `IUiNavigationDriver` / `InputSystemNavigationDriver`: 仮想ゲームパッドの十字キーを実入力の経路で押す。EventSystem の move を止めて自前でナビゲーションを解決するライブラリ (arinn など) でも、ゲーム側の配線まで含めて検証できる
- LiminalPalette コマンド `Ui/Navigate`
- `UiNavigation.PressAsync` / `IUiPadButtonDriver` / `UiPadButton`: 仮想ゲームパッドのボタン (決定の South、Cancel の East など) を実入力の経路で押す。Graphic を持たない要素 (仮想カーソルのアンカーなど) の決定や、入力アクションを購読する Cancel まで検証できる
- LiminalPalette コマンド `Ui/Press`
- `UiNavigation.PressKeyAsync` / `IUiKeyDriver`: 仮想キーボードのキーを実入力の経路で押す。キーボードのデバイスを見て分岐する処理 (ESC でポーズを開く等) まで検証できる
- LiminalPalette コマンド `Ui/PressKey` `Ui/Alpha` (実効 alpha を小数 2 桁で返し、フェードの途中と完了を観測する)
- `UiNavigation.HoldButtonAsync` / `ReleaseButtonAsync` / `IUiPadHoldDriver`: 仮想ゲームパッドのボタンを押したままにし、その間の十字キーやボタンの押下を同時押しとして届ける (LB を押しながらの十字キーなど)
- LiminalPalette コマンド `Ui/PadHold` `Ui/PadRelease`
- `UiWorldPointer.DeviceHoverAsync`: uGUI の要素の上へ仮想マウスを動かして乗せたままにする (押せる要素は実 Raycast で届く点、届かなければ矩形の中心)。ポインタの位置を入力デバイスから読むホバー選択 (arinn など) を検証できる
- LiminalPalette コマンド `Ui/DeviceHover`、`Ui/Reachable` (`Ui/Probe` の真偽版)
- `UiNavigateDirection` の斜め (`UpLeft` / `UpRight` / `DownLeft` / `DownRight`): 十字キーの 2 つの向きを同時に押し、8 方向で動くカーソルの斜めの移動を検証できる
- `UiPadButton` の十字キー (`DpadUp` / `DpadDown` / `DpadLeft` / `DpadRight`): `Ui/PadHold` で押したままにし、押し続けたときのリピートの有無を検証できる
- LiminalPalette コマンド `Ui/Scale` (localScale.x を小数 2 桁で返し、選択やホバーで拡大・縮小する演出を観測する)
- LiminalPalette コマンド `Ui/Click` `Ui/ClickWithin` `Ui/DeviceClick` の引数 `timeoutSeconds`: 正の値を渡すと、押せるようになるまでその秒数だけ毎フレーム試し直し、1 回だけ押す。操作のコマンドを利用側がポーリングせずに、演出の終わりや入力の受付を待てる (既定の 0 は従来どおり 1 回だけ試す)
- `UiQuery.FindPressable` / LiminalPalette コマンド `Ui/Pressable`: いま実入力で押せるノード (表示中・操作可能で遮られていないボタン / トグル / クリック要素、ワールド要素を含む) を返す
- `UiMonkey.RunAsync` / LiminalPalette コマンド `Ui/Monkey`: いま押せる要素からシード付きの乱数で選んで実入力で押し続ける探索 (モンキーテスト)。例外のログ・押せる要素が出ない行き詰まり・利用側の不変条件 (`UiMonkeyOptions.CheckInvariant`) の破れを失敗として、押した ID の列と一緒に返す。押すのは候補の顔ぶれと位置が止まってからで、利用側は処理中の間は待たせる条件 (`IsBusy`) と打ち切る条件 (`ShouldStop`) を渡せる
- `UiWorldPointer.DeviceDragAsync` / `IUiPointerDragDriver` / LiminalPalette コマンド `Ui/DeviceDrag`: 仮想マウスで uGUI の要素を掴み、別の要素やワールド要素 (マップのマスなど) の上で離す。途中で通る要素も指定でき、手札のカードを盤面へ運んで使う操作や、運んでから元へ戻す取り消しを実入力の経路で検証できる
- `UiMonkey.ReplayAsync` / LiminalPalette コマンド `Ui/MonkeyReplay`: 探索が返した ID の列を、押せるようになるのを待ちながら押し直す (失敗の再現用)

### Changed
- 仮想マウスと仮想ゲームパッドが入力の設定 (バックグラウンドの扱い・Game View への回し方) を共有し、両方が操作を終えたときに元へ戻すようになった

### Fixed
- `Ui/Navigate` / `Ui/Press` / `Ui/PressKey` が押した状態を 2 フレーム読ませていたため、その間のフレームが十字キーのリピートの待ち (実時間) より長いと、1 回の押下がリピートとして二度届いていた。押した状態は 1 フレームだけ読ませる
- 実マウスの無い環境で、作ったばかりの仮想マウスで `Ui/DeviceHover` すると、位置の変化で判定するホバー選択 (arinn など) が選択を移さなかった。作った直後は、ずらした位置を先に読ませてから目的の位置へ動かす
- uGUI の `DeviceClickAsync` (`Ui/DeviceClick`) が、仮想マウスを動かす間に入場演出などで要素が動くと空振りしていた。ワールド要素のクリックと同じく、動かした後に押す点を取り直し、止まってから押す
- `Ui/Tree` などの操作可否が、レイキャストを止めて入力を止めたクリック要素 (自身と子のグラフィックがどれも `raycastTarget` を切っている) を操作可能とみなしていた。グラフィックを持つ独自の要素は、どれかがレイキャストを受けるときだけ操作可能とする
- `Ui/Tree` などの操作可否と、`Ui/Click` / `Ui/Submit` の操作不可の判定が、コンポーネントが無効な Selectable を操作可能とみなしていた (`Selectable.IsInteractable` はコンポーネントの有効状態を見ない)。無効なボタンへのクリックは "is not interactable" で失敗するようにした
- 動いている要素を追いかけて押す・掴む・乗せる操作 (`Ui/Click` のワールド要素・`Ui/DeviceClick` / `Ui/DeviceDrag` など) が、フレームレートの高い環境で、止まる前に回数の上限へ達して失敗していた。回数ではなく 2 秒まで追いかける
- 中心が画面の外や別の要素の後ろにあるときに押す点 (`Ui/Click` / `Ui/DeviceClick` など) が、矩形の左下から順に試して最初に届いた端の点になっていた。見えている点のうち中心に近いものを押す。端の点は、縮む演出の途中では押してから離すまでに外れる
- `Ui/DeviceClick` が、押してから離すまでに要素がポインタの下から外れてクリックにならなくても `clicked` を返していた。EventSystem がクリックを届けたかを確かめ、届いていなければいまの位置で押し直す
- 操作の合間にウィンドウが前面から外れると、以後の `Ui/DeviceClick` / `Ui/Press` / `Ui/PressKey` などが成功を返すのにゲームへ届かなかった。Input System が前面から外れたときに仮想デバイスも止めるためで、操作のたびに動く状態へ戻す
- `Ui/VisualAssert`: フレームの重い環境で、演出が動き出す前の画面を静止と取り違えて比べていた。撮り直しの間に少なくとも 3 フレームは空ける
- `Ui/VisualAssert`: 止まっているカメラや RT へ描くカメラ (オフスクリーン描画用) の Canvas を UI カメラとして撮ることがあった。画面へ描いているカメラだけを撮るようにした

## [0.3.0] - 2026-09-28

### Added
- `UiInspect`: スプライト名 (`SpriteName`)・色 (`ColorHex`)・実効 alpha (`EffectiveAlpha`)・コレクション直下の要素数 (`CountItems`) の観測
- `UiStability.IsStableAsync`: ノードの矩形と実効 alpha が指定フレーム数変わらないかで演出の静止を待つ
- `UiLinkPointer.ClickLinkAsync` / `ClickLinkWithinAsync`: TMP テキスト内の `<link>` を、位置でリンクに当たることを確かめてから実入力で押す。テキスト (の行) 自身がクリックを受けるなら EventSystem で押し、手前の別要素がデバイスのポインタ位置で判定する構成 (全画面の送りボタン等) のときだけ仮想マウスで押す。行が入力を止めている間 (フェード中等) は失敗を返す
- LiminalPalette コマンド `Ui/CountItems` `Ui/TextContains` `Ui/Sprite` `Ui/Color` `Ui/Stable` `Ui/ClickLink` `Ui/ClickLinkWithin`

### Changed
- Clickable / Draggable / DropTarget の `Interactable` が、祖先 `CanvasGroup` の `interactable` / `blocksRaycasts` を反映するようになった。Clickable へのクリックと Draggable のドラッグは、操作不可なら失敗を返す (成功待ちのポーリングが入力解禁の待ちになる)
- `UiPointer.Drag` は、`OnBeginDrag` が `pointerDrag` を外した (掴めなかった) とき、および指定した受け皿以外に落ちたときに失敗を返す。以前はどちらも成功扱いで、人間には不可能な操作をテストが通していた

## [0.2.0]

### Added
- 同梱の LiminalPalette ブリッジ (`NoemaCommands`)。`Ui/Probe` `Ui/Hover` `Ui/Submit` `Ui/DeviceClick` `Ui/Exists` `Ui/Count` などを含む
- ワールド要素 (`IUiNodeProvider`)、Input System の仮想マウス (`UiWorldPointer` / `InputSystemPointerDriver`)
- コレクション要素 View の ID 合成、`UiQuery.FindWithin` / `DescribeNotFound`、`Element` role、ビジュアル回帰の静止待ちとマスク

### Changed (0.1.0 からの移行)
- 利用側で自前の LP ブリッジを持っていた場合は削除して同梱版へ移る。コマンド名 (`Ui/SetSliderValue` → `Ui/SetSlider`、`Ui/CountByRole` → `Ui/Count` 等)、bool の表記 (`True` → `true`)、`Ui/Text` のタグ除去、`Ui/Drag` の引数名 (`from` / `to`) が変わる

using System.IO;
using UnityEngine;

namespace Void2610.Noema
{
    /// <summary>
    /// スクリーンショットのベースライン比較によるビジュアル回帰検証
    /// キャプチャは UI カメラを固定解像度の RenderTexture へ手動描画する方式で、フレーム末イベントに依存しないため
    /// batchmode CI でも実行でき、マシンの Game View 解像度にも左右されない (ScreenSpaceCamera の Canvas は RT サイズへレイアウトされる)。
    /// 制約: ScreenSpaceOverlay の Canvas と UI Toolkit はカメラ描画に乗らないため写らない
    /// </summary>
    public static class UiVisualRegression
    {
        public const float DEFAULT_THRESHOLD = 0.005f;

        // フレームが重いと 1 枚ごとに間隔の秒数を使い切り、演出が動き出す前の 2 枚を静止と取り違える
        private const int MIN_FRAMES_BETWEEN_CAPTURES = 3;

        private static int CaptureWidth => NoemaConfig.VisualCaptureWidth;
        private static int CaptureHeight => NoemaConfig.VisualCaptureHeight;

        /// <summary>masks は比較から外す正規化矩形 (左下原点、0-1)</summary>
        public static string Assert(string name, float threshold = DEFAULT_THRESHOLD, Rect[] masks = null)
        {
            ValidateName(name);
            var actual = Capture();
            try
            {
                return CompareWithBaseline(name, actual, threshold, masks);
            }
            finally
            {
                Object.Destroy(actual);
            }
        }

        /// <summary>
        /// 描画が落ち着くのを待ってから比較する。interval 秒 (実時間) ごと、少なくとも数フレームは空けて撮り直し、連続する 2 枚が一致した時点の画を使う。
        /// 実時間で動く Animator や Selectable の色遷移はフレーム数では完了時点が決まらない (マシンのフレームレートで変わる) ため。
        /// timeout までに落ち着かない (ループ演出が映っている) ときは最後の画で比較する。そうした領域は masks で外す
        /// </summary>
        public static async Awaitable<string> AssertWhenStableAsync(string name, float threshold = DEFAULT_THRESHOLD, Rect[] masks = null,
            float interval = 0.1f, float timeout = 5f, System.Threading.CancellationToken cancellationToken = default)
        {
            ValidateName(name);
            var deadline = Time.realtimeSinceStartup + timeout;
            var previous = Capture();
            try
            {
                while (Time.realtimeSinceStartup < deadline)
                {
                    var next = Time.realtimeSinceStartup + interval;
                    var nextFrame = Time.frameCount + MIN_FRAMES_BETWEEN_CAPTURES;
                    while (Time.realtimeSinceStartup < next || Time.frameCount < nextFrame) await Awaitable.NextFrameAsync(cancellationToken);
                    var current = Capture();
                    var stable = IsSame(previous, current, masks);
                    Object.Destroy(previous);
                    previous = current;
                    if (stable) break;
                }
                return CompareWithBaseline(name, previous, threshold, masks);
            }
            finally
            {
                Object.Destroy(previous);
            }
        }

        private static bool IsSame(Texture2D a, Texture2D b, Rect[] masks)
        {
            var aPixels = a.GetPixels32();
            var bPixels = b.GetPixels32();
            UiVisualDiff.ApplyMasks(aPixels, bPixels, b.width, b.height, masks);
            return UiVisualDiff.Compare(aPixels, bPixels).DiffPixels == 0;
        }

        private static string CompareWithBaseline(string name, Texture2D actual, float threshold, Rect[] masks)
        {
            var baselinePath = BaselinePath(name);
            // 新規作成を OK にすると「一度も比較されないまま緑」が起こるため、意図的に非 OK を返してコミットを促す
            if (!File.Exists(baselinePath))
            {
                WritePng(baselinePath, actual);
                return $"baseline created: {baselinePath} (コミットして再実行する)";
            }

            var baseline = LoadPng(baselinePath);
            try
            {
                var result = CompareAndArtifact(name, baseline, actual, threshold, masks, out var detail);
                return result ? "OK" : detail;
            }
            finally
            {
                Object.Destroy(baseline);
            }
        }

        public static string UpdateBaseline(string name)
        {
            ValidateName(name);
            var actual = Capture();
            try
            {
                var path = BaselinePath(name);
                WritePng(path, actual);
                return $"updated {path}";
            }
            finally
            {
                Object.Destroy(actual);
            }
        }

        /// <summary>"x,y,w,h;x,y,w,h" 形式 (正規化、左下原点) の文字列をマスク矩形へ変換する。空なら null</summary>
        public static Rect[] ParseMasks(string masks)
        {
            if (string.IsNullOrWhiteSpace(masks)) return null;
            var rects = new System.Collections.Generic.List<Rect>();
            foreach (var part in masks.Split(';', System.StringSplitOptions.RemoveEmptyEntries))
            {
                var values = part.Split(',');
                if (values.Length != 4) throw new System.ArgumentException($"マスクは x,y,w,h の 4 値で指定する: '{part}'");
                var parsed = new float[4];
                for (var i = 0; i < 4; i++)
                {
                    if (!float.TryParse(values[i].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out parsed[i]))
                        throw new System.ArgumentException($"マスクの数値が不正: '{part}'");
                }
                rects.Add(new Rect(parsed[0], parsed[1], parsed[2], parsed[3]));
            }
            return rects.ToArray();
        }

        private static bool CompareAndArtifact(string name, Texture2D baseline, Texture2D actual, float threshold, Rect[] masks, out string detail)
        {
            var baselinePixels = baseline.GetPixels32();
            var actualPixels = actual.GetPixels32();
            UiVisualDiff.ApplyMasks(baselinePixels, actualPixels, actual.width, actual.height, masks);
            var diffPixels = new Color32[actualPixels.Length];
            var result = UiVisualDiff.Compare(baselinePixels, actualPixels, diffPixels);
            if (result.DiffRatio <= threshold)
            {
                detail = null;
                return true;
            }
            var actualPath = ArtifactPath(name, "actual");
            var diffPath = ArtifactPath(name, "diff");
            WritePng(actualPath, actual);
            WriteDiffPng(diffPath, diffPixels, actual.width, actual.height);
            detail = $"diff {result.DiffRatio:P2} > {threshold:P2} (baseline={BaselinePath(name)} actual={actualPath} diff={diffPath})";
            return false;
        }

        // UI を描画しているカメラ (ScreenSpaceCamera Canvas の worldCamera) を固定解像度 RT へ手動描画する
        private static Texture2D Capture()
        {
            var camera = FindUiCamera();
            if (camera == null) throw new System.InvalidOperationException("UI カメラが見つからない (ScreenSpaceCamera の Canvas と worldCamera が必要)");
            var rt = RenderTexture.GetTemporary(CaptureWidth, CaptureHeight, 24);
            var prevTarget = camera.targetTexture;
            var prevActive = RenderTexture.active;
            var prevRect = camera.rect;
            try
            {
                // レターボックス調整済みの camera.rect は実スクリーン基準のため、RT へは全面で描く (CI の Screen サイズに影響されない)
                camera.rect = new Rect(0f, 0f, 1f, 1f);
                camera.targetTexture = rt;
                // Camera Sorting Layer Texture 等は描画の副産物のため、1 回目は前の描画の状態が混ざる (捨て描画で揃える)
                camera.Render();
                camera.Render();
                RenderTexture.active = rt;
                var texture = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGBA32, false);
                texture.ReadPixels(new Rect(0, 0, CaptureWidth, CaptureHeight), 0, 0);
                texture.Apply();
                return texture;
            }
            finally
            {
                camera.rect = prevRect;
                camera.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        private static Camera FindUiCamera()
        {
            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (!canvas.isActiveAndEnabled || canvas.renderMode != RenderMode.ScreenSpaceCamera) continue;
                // 止まっているカメラや RT へ描くカメラ (一部の UI だけをぼかす等のオフスクリーン描画) は画面そのものではないので撮らない
                var camera = canvas.worldCamera;
                if (camera != null && camera.isActiveAndEnabled && camera.targetTexture == null) return camera;
            }
            // フォールバックしない: Camera.main で撮るとワールド描画混じりの誤ったベースラインを作りやすい
            return null;
        }

        private static string BaselinePath(string name)
        {
            return Path.Combine(NoemaConfig.VisualBaselineDirectory, $"{name}@{CaptureWidth}x{CaptureHeight}.png");
        }

        private static string ArtifactPath(string name, string kind)
        {
            return Path.Combine(NoemaConfig.VisualArtifactDirectory, $"{name}-{kind}.png");
        }

        // name はコマンド引数として外部から渡るため、パス区切りや ../ による意図外パスへの書き込みを拒否する
        private static void ValidateName(string name)
        {
            if (string.IsNullOrEmpty(name) || !System.Text.RegularExpressions.Regex.IsMatch(name, "^[A-Za-z0-9_-]+$")) throw new System.ArgumentException($"name はファイル名安全な文字 (A-Za-z0-9_-) のみ許可: '{name}'");
        }

        private static void WritePng(string path, Texture2D texture)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, texture.EncodeToPNG());
        }

        private static void WriteDiffPng(string path, Color32[] pixels, int width, int height)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                texture.SetPixels32(pixels);
                texture.Apply();
                WritePng(path, texture);
            }
            finally
            {
                Object.Destroy(texture);
            }
        }

        private static Texture2D LoadPng(string path)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!texture.LoadImage(File.ReadAllBytes(path)))
            {
                Object.Destroy(texture);
                throw new System.InvalidOperationException($"baseline PNG の読込に失敗 (破損の可能性): {path}");
            }
            if (texture.width != CaptureWidth || texture.height != CaptureHeight)
            {
                var actualSize = $"{texture.width}x{texture.height}";
                Object.Destroy(texture);
                throw new System.InvalidOperationException($"baseline PNG のサイズが不正: {path} 実サイズ={actualSize} (期待 {CaptureWidth}x{CaptureHeight})");
            }
            return texture;
        }
    }
}

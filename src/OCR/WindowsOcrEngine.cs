using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.Extensions.Logging;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

// CA1416: all callers guard with OS build >= 17763
#pragma warning disable CA1416

namespace RuneshapePriceChecker.OCR;

internal sealed class WindowsOcrEngine
{
    private readonly OcrEngine _engine;
    private readonly List<OcrEngine> _enginePool;
    private readonly string? _resolvedLangTag;
    internal string RequestedLanguageTag { get; }
    internal string ActualLanguageTag { get; }
    internal bool IsExactLanguageMatch { get; }
    private static readonly Dictionary<string, string> AppToWindowsLang = new(StringComparer.OrdinalIgnoreCase)
    {
        ["eng"] = "en-US",
        ["fra"] = "fr-FR",
        ["deu"] = "de-DE",
        ["spa"] = "es-ES",
        ["por"] = "pt-BR",
        ["rus"] = "ru-RU",
        ["tha"] = "th-TH",
        ["chi_tra"] = "zh-TW",
        ["kor"] = "ko-KR",
        ["jpn"] = "ja-JP",
    };
    public static string LanguageSettingsUri => "ms-settings:regionlanguage-adddisplaylanguage";
    public static void OpenLanguageSettings()
    {
        _ = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(LanguageSettingsUri)
        { UseShellExecute = true });
    }

    public WindowsOcrEngine(string? appLanguage, ILogger? logger = null)
    {
        RequestedLanguageTag = appLanguage is not null && AppToWindowsLang.TryGetValue(appLanguage, out var requested)
            ? requested : "user-profile";
        if (appLanguage is not null && AppToWindowsLang.TryGetValue(appLanguage, out var winLang))
        {
            var selection = TryCreateFromLanguageOrFamily(winLang, appLanguage, logger);
            if (selection is not null)
            {
                _engine = selection.Value.Engine;
                ActualLanguageTag = selection.Value.ActualLanguageTag;
                IsExactLanguageMatch = selection.Value.IsExact;
                _resolvedLangTag = ActualLanguageTag == "user-profile" ? null : ActualLanguageTag;
                _enginePool = [_engine];
                return;
            }

            _engine = OcrEngine.TryCreateFromUserProfileLanguages()
                      ?? throw new InvalidOperationException("Windows OCR engine not available on this system.");
            ActualLanguageTag = "user-profile";
            _enginePool = [_engine];
        }
        else
        {
            _engine = OcrEngine.TryCreateFromUserProfileLanguages()
                ?? throw new InvalidOperationException("No Windows OCR language available.");
            ActualLanguageTag = "user-profile";
            _enginePool = [_engine];
        }
    }

    private OcrEngine CreateAdditionalEngine() =>
        (_resolvedLangTag is not null ? OcrEngine.TryCreateFromLanguage(new Language(_resolvedLangTag)) : null)
        ?? OcrEngine.TryCreateFromUserProfileLanguages()
        ?? _engine;

    private void EnsurePoolSize(int count)
    {
        var target = Math.Min(count, 8);
        while (_enginePool.Count < target)
            _enginePool.Add(CreateAdditionalEngine());
    }

    internal static bool IsExactLanguageAvailable(string? appLanguage)
    {
        return appLanguage is not null && AppToWindowsLang.TryGetValue(appLanguage, out var winLang) &&
            OcrEngine.AvailableRecognizerLanguages.Any(language =>
                string.Equals(language.LanguageTag, winLang, StringComparison.OrdinalIgnoreCase));
    }

    private static (OcrEngine Engine, string ActualLanguageTag, bool IsExact)? TryCreateFromLanguageOrFamily(string winLang, string appLang, ILogger? logger)
    {
        // Try the exact regional variant first
        var lang = new Language(winLang);
        var engine = OcrEngine.TryCreateFromLanguage(lang);
        if (engine is not null)
        {
            logger?.LogInformation("Windows OCR language pack for '{AppLang}' ({WinLang}) loaded successfully.",
                appLang, winLang);
            return (engine, winLang, true);
        }

        // Exact variant not installed — try to find any installed pack matching the language family
        var familyPrefix = winLang[..2]; // "en", "fr", "de", etc.
        foreach (var available in OcrEngine.AvailableRecognizerLanguages)
        {
            var tag = available.LanguageTag;
            if (tag.StartsWith(familyPrefix, StringComparison.OrdinalIgnoreCase) && !string.Equals(tag, winLang, StringComparison.OrdinalIgnoreCase))
            {
                engine = OcrEngine.TryCreateFromLanguage(available);
                if (engine is not null)
                {
                    logger?.LogWarning(
                        "Windows OCR language pack for '{AppLang}' ({WinLang}) is not installed. " +
                        "Using '{Fallback}' ({FallbackTag}) as a compatible fallback. " +
                        "Consider installing the exact pack for best accuracy.",
                        appLang, winLang, available.NativeName, tag);
                    return (engine, tag, false);
                }
            }
        }

        // No matching language pack found at all — fall back to user profile languages
        logger?.LogWarning(
            "Windows OCR language pack for '{AppLang}' ({WinLang}) is not installed. " +
            "Falling back to user profile languages. Install the language pack to improve OCR accuracy. " +
            "Press ⊞ Win and search for \"Language & region\" to install it.",
            appLang, winLang);
        var profileEngine = OcrEngine.TryCreateFromUserProfileLanguages();
        return profileEngine is null ? null : (profileEngine, "user-profile", false);
    }

    private static SoftwareBitmap ToSoftwareBitmap(Bitmap bitmap)
    {
        var width = bitmap.Width;
        var height = bitmap.Height;
        var rect = new Rectangle(0, 0, width, height);
        var data = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
        try
        {
            var rowBytes = width * 4;
            var pixels = new byte[rowBytes * height];
            if (data.Stride == rowBytes)
            {
                Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            }
            else
            {
                for (var y = 0; y < height; y++)
                    Marshal.Copy(data.Scan0 + y * data.Stride, pixels, y * rowBytes, rowBytes);
            }
            return SoftwareBitmap.CreateCopyFromBuffer(
                pixels.AsBuffer(), BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Premultiplied);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    /// <summary>
    /// Builds 3x upscaled + 2px white-bordered Bgra8 SoftwareBitmaps straight from a 1bpp-as-byte binary mask
    /// (zero GDI+ Bitmaps, zero Clone/Upscale/LockBits) and recognizes all rows concurrently across the engine pool.
    /// </summary>
    public string[] RecognizeRowsFromBinary(byte[] binary, int srcWidth, int srcHeight, Rectangle? contentCrop, int[] rowYs, int[] rowHeights)
    {
        var count = rowYs.Length;
        if (count == 0) return [];
        EnsurePoolSize(count);

        const int scale = 3;
        const int border = 2;
        var cropX = contentCrop?.X ?? 0;
        var cropW = contentCrop?.Width > 0 ? Math.Min(contentCrop.Value.Width, srcWidth - cropX) : srcWidth;
        if (cropW <= 0) cropW = Math.Min(200, srcWidth);
        var padX = Math.Max(0, cropX - 4);
        var padW = Math.Min(cropW + 8, srcWidth - padX);
        var dstW = (padW * scale) + (border * 2);

        var softwareBitmaps = new SoftwareBitmap[count];
        var output = new string[count];
        try
        {
            for (var i = 0; i < count; i++)
            {
                var rowY = Math.Clamp(rowYs[i], 0, Math.Max(0, srcHeight - 1));
                var rowH = Math.Clamp(rowHeights[i], 1, srcHeight - rowY);
                var dstH = (rowH * scale) + (border * 2);
                var bgra = new byte[dstW * dstH * 4];
                Array.Fill(bgra, (byte)255);

                for (var sy = 0; sy < rowH; sy++)
                {
                    var srcRow = (rowY + sy) * srcWidth + padX;
                    for (var sx = 0; sx < padW; sx++)
                    {
                        if (binary[srcRow + sx] >= 128) continue;
                        var baseDx = border + (sx * scale);
                        var baseDy = border + (sy * scale);
                        for (var dy = 0; dy < scale; dy++)
                        {
                            var dstOff = ((baseDy + dy) * dstW + baseDx) * 4;
                            for (var dx = 0; dx < scale; dx++)
                            {
                                bgra[dstOff] = 0;
                                bgra[dstOff + 1] = 0;
                                bgra[dstOff + 2] = 0;
                                bgra[dstOff + 3] = 255;
                                dstOff += 4;
                            }
                        }
                    }
                }

                softwareBitmaps[i] = SoftwareBitmap.CreateCopyFromBuffer(
                    bgra.AsBuffer(), BitmapPixelFormat.Bgra8, dstW, dstH, BitmapAlphaMode.Premultiplied);
            }

            var poolCount = _enginePool.Count;
            for (var offset = 0; offset < count; offset += poolCount)
            {
                var batch = Math.Min(poolCount, count - offset);
                var tasks = new Task<OcrResult>[batch];
                for (var j = 0; j < batch; j++)
                    tasks[j] = _enginePool[j].RecognizeAsync(softwareBitmaps[offset + j]).AsTask();
                var ocrResults = Task.WhenAll(tasks).GetAwaiter().GetResult();
                for (var j = 0; j < batch; j++)
                {
                    var lines = ocrResults[j].Lines;
                    if (lines.Count == 0) { output[offset + j] = string.Empty; continue; }
                    var lineTexts = new string[lines.Count];
                    for (var l = 0; l < lines.Count; l++)
                    {
                        var words = lines[l].Words;
                        var ws = new string[words.Count];
                        for (var w = 0; w < words.Count; w++) ws[w] = words[w].Text;
                        lineTexts[l] = string.Join(" ", ws);
                    }
                    output[offset + j] = string.Join("\n", lineTexts);
                }
            }
            return output;
        }
        finally
        {
            for (var i = 0; i < count; i++) softwareBitmaps[i]?.Dispose();
        }
    }

    public string[] RecognizeBatch(IReadOnlyList<Bitmap> bitmaps)
    {
        var count = bitmaps.Count;
        if (count == 0) return [];
        EnsurePoolSize(count);
        var softwareBitmaps = new SoftwareBitmap[count];
        var output = new string[count];
        try
        {
            for (var i = 0; i < count; i++)
                softwareBitmaps[i] = ToSoftwareBitmap(bitmaps[i]);

            // Each OcrEngine COM instance handles one RecognizeAsync call at a time;
            // fan out across independent pooled engines in chunks of pool size.
            var poolCount = _enginePool.Count;
            for (var offset = 0; offset < count; offset += poolCount)
            {
                var batch = Math.Min(poolCount, count - offset);
                var tasks = new Task<OcrResult>[batch];
                for (var j = 0; j < batch; j++)
                    tasks[j] = _enginePool[j].RecognizeAsync(softwareBitmaps[offset + j]).AsTask();
                var ocrResults = Task.WhenAll(tasks).GetAwaiter().GetResult();
                for (var j = 0; j < batch; j++)
                {
                    var lines = ocrResults[j].Lines;
                    if (lines.Count == 0) { output[offset + j] = string.Empty; continue; }
                    var lineTexts = new string[lines.Count];
                    for (var l = 0; l < lines.Count; l++)
                    {
                        var words = lines[l].Words;
                        var ws = new string[words.Count];
                        for (var w = 0; w < words.Count; w++) ws[w] = words[w].Text;
                        lineTexts[l] = string.Join(" ", ws);
                    }
                    output[offset + j] = string.Join("\n", lineTexts);
                }
            }
            return output;
        }
        finally
        {
            for (var i = 0; i < count; i++) softwareBitmaps[i]?.Dispose();
        }
    }

    public string Recognize(Bitmap bitmap, out int[] wordYPositions, int upscaleFactor, OcrPerfTiming? perf = null)
    {
        long? sw = perf is not null ? OcrPerfTiming.RecordStart(OcrPerfTiming.Slot.Recognize) : null;

        try
        {
            using var softwareBitmap = ToSoftwareBitmap(bitmap);

            var result = _engine.RecognizeAsync(softwareBitmap).GetAwaiter().GetResult();
            var positions = new List<int>(result.Lines.Count);
            var lineTexts = new string[result.Lines.Count];
            for (var i = 0; i < result.Lines.Count; i++)
            {
                var line = result.Lines[i];
                var words = new string[line.Words.Count];
                var ySum = 0.0;
                for (var w = 0; w < line.Words.Count; w++)
                {
                    words[w] = line.Words[w].Text;
                    ySum += line.Words[w].BoundingRect.Y;
                }
                lineTexts[i] = string.Join(" ", words);

                var yTop = line.Words.Count > 0
                    ? (int)(((ySum / line.Words.Count) - 6) / upscaleFactor)
                    : 0;
                positions.Add(yTop);
            }

            wordYPositions = [.. positions];
            return string.Join("\n", lineTexts);
        }
        finally
        {
            if (perf is not null && sw.HasValue)
                perf.RecordEnd(OcrPerfTiming.Slot.Recognize, sw.Value);
        }
    }
}
#pragma warning restore CA1416

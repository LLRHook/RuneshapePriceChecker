namespace RuneshapePriceChecker.Runes;

public sealed class RuneTileLocator(RuneGlyphMatcher? matcher = null)
{
    private readonly RuneGlyphMatcher _matcher = matcher ?? new();
    private long _lastFrameHash;
    private string? _lastGeometry;
    private IReadOnlyList<RowRuneScanResult>? _cachedRows;
    private static bool HasTileEvidence(RunePixels pixels, Rectangle b, double reference, bool partialFrame = false)
    {
        // A dense, cheap contrast pass avoids expensive template matching on blank
        // slots while retaining small cursor strokes, dark tooltips, and the thin tile frame.
        var background = pixels.BackgroundColor(b);
        var luminance = Math.Max(reference, (background.R + background.G + background.B) / 3.0);
        var occluded = 0; var sampled = 0;
        var step = Math.Max(1, b.Width / 22);
        for (var y = b.Top; y < b.Bottom; y += step)
            for (var x = b.Left; x < b.Right; x += step)
            {
                sampled++;
                var c = pixels.ColorAt(x, y); var value = (c.R + c.G + c.B) / 3;
                if (value <= luminance * .3 || (Math.Abs(c.R - c.B) < value * .07 && value < 235)) occluded++;
            }
        if (occluded > sampled / 4) return true;
        // Brackets are about two thirds of the interior parchment luminance.
        // A ratio survives brightness shifts; bright exterior debug strokes cannot qualify.
        var frameCutoff = luminance * .64;
        var sides = new int[4];
        var radius = Math.Max(2, (int)Math.Ceiling(b.Width * .12));
        for (var i = 0; i < 24; i++)
        {
            var t = .15 + .7 * i / 23;
            for (var side = 0; side < 4; side++)
                for (var offset = -radius; offset <= radius; offset++)
                {
                    var x = side < 2 ? b.X + (int)(t * b.Width) : side == 2 ? b.Left + offset : b.Right + offset;
                    var y = side >= 2 ? b.Y + (int)(t * b.Height) : side == 0 ? b.Top + offset : b.Bottom + offset;
                    var c = pixels.ColorAt(x, y);
                    if ((c.R + c.G + c.B) / 3 < frameCutoff) { sides[side]++; break; }
                }
        }
        var verticalThreshold = partialFrame ? 14 : 18;
        return (sides[2] >= verticalThreshold || sides[3] >= verticalThreshold) && (sides[0] >= 15 || sides[1] >= 15);
    }
    public static long ComputeDenseFrameHash(Bitmap bitmap) => new RunePixels(bitmap).DenseHash();
    public IReadOnlyList<RowRuneScanResult> Locate(Bitmap bitmap, IReadOnlyList<int> rowTextCenters,
        int clientHeight, int regionOffsetX, bool controllerLayout = false)
    {
        var pixels = new RunePixels(bitmap); var u = clientHeight / 1080.0;
        var frameHash = pixels.DenseHash();
        var geometry = $"{clientHeight}/{regionOffsetX}/{controllerLayout}/{bitmap.Width}/{bitmap.Height}/" + string.Join(",", rowTextCenters);
        if (_cachedRows is not null && frameHash == _lastFrameHash && geometry == _lastGeometry) return _cachedRows;
        _lastFrameHash = frameHash; _lastGeometry = geometry;
        var size = Math.Max(8, (int)Math.Round(33 * u)); var rows = new List<RowRuneScanResult>();
        var samples = new List<double>();
        foreach (var center in rowTextCenters)
            for (var col = 0; col < 10; col++)
            {
                var slot = new Rectangle((int)Math.Round((57 + col * 40.4) * u - regionOffsetX), (int)Math.Round(center - (controllerLayout ? 53 : 16.5) * u), size, size);
                if (slot.X < 0 || slot.Y < 0 || slot.Right > pixels.Width || slot.Bottom > pixels.Height) continue;
                var c = pixels.BackgroundColor(slot); samples.Add((c.R + c.G + c.B) / 3.0);
            }
        samples.Sort();
        var reference = samples.Count == 0 ? 0 : samples[^1] * .95;
        for (var row = 0; row < rowTextCenters.Count; row++)
        {
            var firstX = (int)Math.Round(57 * u - regionOffsetX);
            var firstY = (int)Math.Round(rowTextCenters[row] - (controllerLayout ? 53 : 16.5) * u);
            var tiles = ScanRow(pixels, firstX, firstY, size, u, reference, false);
            if (!controllerLayout && !tiles.Any(t => t.MatchKind == RuneMatchKind.Recognized))
            {
                // 5+ rune rows in mouse mode stack the rune strip above the reward text.
                var aboveY = (int)Math.Round(rowTextCenters[row] - 57 * u);
                if (aboveY < 0 && aboveY >= -size / 4) aboveY = 0;
                if (aboveY >= 0)
                {
                    var above = ScanRow(pixels, firstX, aboveY, size, u, reference, true);
                    if (above.Any(t => t.MatchKind == RuneMatchKind.Recognized)) tiles = above;
                }
            }
            rows.Add(new(row, tiles.AsReadOnly()));
        }
        _cachedRows = rows.AsReadOnly();
        return _cachedRows;
    }
    private List<RuneTileScanResult> ScanRow(RunePixels pixels, int firstX, int firstY, int size, double u, double reference, bool quickBlankCheck)
    {
        var tiles = new List<RuneTileScanResult>();
        var dx = 0; var dy = 0; var rightmost = -1; var aligned = false;
        for (var col = 0; col < 10; col++)
        {
            var x = firstX + (int)Math.Round(col * 40.4 * u) + dx; var y = firstY + dy;
            var nominal = new Rectangle(x, y, size, size);
            if (nominal.X < 0 || nominal.Y < 0 || nominal.Right > pixels.Width || nominal.Bottom > pixels.Height) break;
            // Uniform parchment cannot contain a glyph. Dark/neutral occlusions still
            // count as occupied even when correlation cannot identify their contents.
            var evidence = HasTileEvidence(pixels, nominal, reference);
            var partialFrame = !evidence && size < 33 && HasTileEvidence(pixels, nominal, reference, true);
            var nominalMatch = !evidence ? _matcher.Match(pixels, nominal) : null;
            if (!evidence && !partialFrame && nominalMatch?.Kind != RuneMatchKind.Recognized)
            {
                tiles.Add(new(nominal, null, 0, 0, RuneMatchKind.Unknown));
                if (quickBlankCheck && col == 1 && rightmost < 0) return [];
                continue;
            }
            var radius = Math.Max(1, (int)Math.Round((!aligned ? 4 : 1) * u));
            RuneGlyphMatch? best = null; Rectangle bestBounds = default;
            var offsets = new[] { 0 }.Concat(Enumerable.Range(1, radius).SelectMany(i => new[] { -i, i })).ToArray();
            foreach (var sy in offsets)
            {
                foreach (var sx in offsets)
                {
                    var bounds = new Rectangle(x + sx, y + sy, size, size);
                    if (bounds.X < 0 || bounds.Y < 0 || bounds.Right > pixels.Width || bounds.Bottom > pixels.Height) continue;
                    var match = _matcher.Match(pixels, bounds);
                    if (best is null || match.Score > best.Score) { best = match; bestBounds = bounds; }
                    if (best.Score >= .85f && best.Score - best.SecondBestScore >= .3f) break;
                }
                if (best is not null && best.Score >= .85f && best.Score - best.SecondBestScore >= .3f) break;
            }
            if (best is null) break;
            // A later ambiguous alignment must never override a readable nominal glyph.
            if (best.Kind != RuneMatchKind.Recognized && nominalMatch?.Kind == RuneMatchKind.Recognized)
            { best = nominalMatch; bestBounds = nominal; }
            // At sub-1080p sizes antialiasing can erase a bracket. Require a
            // confident glyph for partial frames so reward lettering is not a tile.
            if (!evidence && best.Kind != RuneMatchKind.Recognized)
            {
                tiles.Add(new(nominal, null, 0, 0, RuneMatchKind.Unknown));
                if (quickBlankCheck && col == 1 && rightmost < 0) return [];
                continue;
            }
            rightmost = col;
            if (!aligned && best.Kind == RuneMatchKind.Recognized) { dx += bestBounds.X - x; dy += bestBounds.Y - y; aligned = true; }
            tiles.Add(new(bestBounds, best.RuneName, best.Score, best.SecondBestScore, best.Kind == RuneMatchKind.Blank ? RuneMatchKind.Unknown : best.Kind));
        }
        if (tiles.Count > rightmost + 1) tiles.RemoveRange(rightmost + 1, tiles.Count - rightmost - 1);
        return tiles;
    }
}

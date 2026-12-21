namespace RuneshapePriceChecker.Runes;

public sealed class RuneTileLocator(RuneGlyphMatcher? matcher = null)
{
    private readonly RuneGlyphMatcher _matcher = matcher ?? new();
    private long _lastFrameHash;
    private string? _lastGeometry;
    private IReadOnlyList<RowRuneScanResult>? _cachedRows;
    private static bool HasTileEvidence(RunePixels pixels, Rectangle b, double reference, bool partialFrame = false, bool aligned = false)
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
        // Once aligned to col 0, keep outward search tight so an adjacent tile's gold border
        // cannot bleed into an empty neighbor slot; before alignment, search full radius.
        var frameCutoff = luminance * .64;
        Span<int> sides = stackalloc int[4];
        var inRadius = Math.Max(2, (int)Math.Ceiling(b.Width * .12));
        var outRadius = aligned ? Math.Max(1, (int)Math.Floor(b.Width * .05)) : inRadius;
        for (var i = 0; i < 24; i++)
        {
            var t = .15 + .7 * i / 23;
            var tx = b.X + (int)(t * b.Width);
            var ty = b.Y + (int)(t * b.Height);
            for (var o = -outRadius; o <= inRadius; o++)
                if (pixels.LumAt(tx, b.Top + o) < frameCutoff) { sides[0]++; break; }
            for (var o = -inRadius; o <= outRadius; o++)
                if (pixels.LumAt(tx, b.Bottom - 1 + o) < frameCutoff) { sides[1]++; break; }
            for (var o = -outRadius; o <= inRadius; o++)
                if (pixels.LumAt(b.Left + o, ty) < frameCutoff) { sides[2]++; break; }
            for (var o = -inRadius; o <= outRadius; o++)
                if (pixels.LumAt(b.Right - 1 + o, ty) < frameCutoff) { sides[3]++; break; }
        }
        var vt = partialFrame ? 14 : 18;
        const int ht = 15;
        return (sides[2] >= vt || sides[3] >= vt) && (sides[0] >= ht || sides[1] >= ht);
    }
    public static long ComputeDenseFrameHash(Bitmap bitmap) => new RunePixels(bitmap).DenseHash();
    public IReadOnlyList<RowRuneScanResult> Locate(Bitmap bitmap, IReadOnlyList<int> rowTextCenters,
        int clientHeight, int regionOffsetX, bool controllerLayout = false) =>
        Locate(new RunePixels(bitmap), rowTextCenters, clientHeight, regionOffsetX, controllerLayout);

    internal IReadOnlyList<RowRuneScanResult> Locate(RunePixels pixels, IReadOnlyList<int> rowTextCenters,
        int clientHeight, int regionOffsetX, bool controllerLayout = false)
    {
        var u = clientHeight / 1080.0;
        var frameHash = pixels.DenseHash();
        var geometry = $"{clientHeight}/{regionOffsetX}/{controllerLayout}/{pixels.Width}/{pixels.Height}/" + string.Join(",", rowTextCenters);
        if (_cachedRows is not null && frameHash == _lastFrameHash && geometry == _lastGeometry) return _cachedRows;
        _lastFrameHash = frameHash; _lastGeometry = geometry;
        var size = Math.Max(8, (int)Math.Round(33 * u));
        var maxSampleCols = controllerLayout ? 10 : 5;
        double maxSampleLum = 0;
        foreach (var center in rowTextCenters)
            for (var col = 0; col < maxSampleCols; col++)
            {
                var slot = new Rectangle((int)Math.Round((57 + col * 40.4) * u - regionOffsetX), (int)Math.Round(center - (controllerLayout ? 53 : 16.5) * u), size, size);
                if (slot.X < 0 || slot.Y < 0 || slot.Right > pixels.Width || slot.Bottom > pixels.Height) continue;
                var c = pixels.BackgroundColor(slot);
                var lum = (c.R + c.G + c.B) / 3.0;
                if (lum > maxSampleLum) maxSampleLum = lum;
            }
        var reference = maxSampleLum * .95;
        var rows = new RowRuneScanResult[rowTextCenters.Count];
        var firstX = (int)Math.Round(57 * u - regionOffsetX);
        void ScanRowAt(int row)
        {
            var firstY = (int)Math.Round(rowTextCenters[row] - (controllerLayout ? 53 : 16.5) * u);
            // Inline mouse-mode rows hold 1-5 runes (col 5+ is the reward item text);
            // 6+ rune rows stack above the reward text with up to 10 slots.
            var tiles = ScanRow(pixels, firstX, firstY, size, u, reference, false, controllerLayout ? 10 : 5);
            if (!controllerLayout && !tiles.Any(t => t.MatchKind == RuneMatchKind.Recognized))
            {
                var aboveY = (int)Math.Round(rowTextCenters[row] - 57 * u);
                if (aboveY < 0 && aboveY >= -size / 4) aboveY = 0;
                if (aboveY >= 0)
                {
                    var above = ScanRow(pixels, firstX, aboveY, size, u, reference, true, 10);
                    if (above.Any(t => t.MatchKind == RuneMatchKind.Recognized)) tiles = above;
                }
            }
            rows[row] = new(row, tiles.AsReadOnly());
        }
        if (rowTextCenters.Count >= 2) Parallel.For(0, rowTextCenters.Count, ScanRowAt);
        else for (var row = 0; row < rowTextCenters.Count; row++) ScanRowAt(row);
        _cachedRows = Array.AsReadOnly(rows);
        return _cachedRows;
    }
    private List<RuneTileScanResult> ScanRow(RunePixels pixels, int firstX, int firstY, int size, double u, double reference, bool quickBlankCheck, int maxCols)
    {
        var tiles = new List<RuneTileScanResult>();
        var dx = 0; var dy = 0; var rightmost = -1; var aligned = false;
        for (var col = 0; col < maxCols; col++)
        {
            var x = firstX + (int)Math.Round(col * 40.4 * u) + dx; var y = firstY + dy;
            var nominal = new Rectangle(x, y, size, size);
            if (nominal.X < 0 || nominal.Y < 0 || nominal.Right > pixels.Width || nominal.Bottom > pixels.Height) break;
            // Uniform parchment cannot contain a glyph. Dark/neutral occlusions still
            // count as occupied even when correlation cannot identify their contents.
            var evidence = HasTileEvidence(pixels, nominal, reference, false, aligned);
            var partialFrame = !evidence && size < 33 && HasTileEvidence(pixels, nominal, reference, true, aligned);
            var nominalMatch = !evidence && (partialFrame || pixels.HasInteriorContrast(nominal, 18)) ? _matcher.Match(pixels, nominal) : null;
            if (!evidence && !partialFrame && nominalMatch?.Kind != RuneMatchKind.Recognized)
            {
                tiles.Add(new(nominal, null, 0, 0, RuneMatchKind.Unknown));
                if (quickBlankCheck && col == 1 && rightmost < 0) return [];
                continue;
            }
            var radius = Math.Max(1, (int)Math.Round((!aligned ? 4 : 1) * u));
            RuneGlyphMatch? best = nominalMatch; Rectangle bestBounds = nominalMatch is not null ? nominal : default;
            if (best is null || best.Score < .85f || best.Score - best.SecondBestScore < .3f)
            {
                Span<int> offsets = stackalloc int[1 + radius * 2];
                offsets[0] = 0;
                for (var i = 1; i <= radius; i++) { offsets[i * 2 - 1] = -i; offsets[i * 2] = i; }
                for (var yi = 0; yi < offsets.Length; yi++)
                {
                    var sy = offsets[yi];
                    for (var xi = 0; xi < offsets.Length; xi++)
                    {
                        var sx = offsets[xi];
                        if (sx == 0 && sy == 0 && nominalMatch is not null) continue;
                        var bounds = new Rectangle(x + sx, y + sy, size, size);
                        if (bounds.X < 0 || bounds.Y < 0 || bounds.Right > pixels.Width || bounds.Bottom > pixels.Height) continue;
                        var match = _matcher.Match(pixels, bounds);
                        if (best is null || match.Score > best.Score) { best = match; bestBounds = bounds; }
                        if (best.Score >= .85f && best.Score - best.SecondBestScore >= .3f) break;
                    }
                    if (best is not null && best.Score >= .85f && best.Score - best.SecondBestScore >= .3f) break;
                }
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

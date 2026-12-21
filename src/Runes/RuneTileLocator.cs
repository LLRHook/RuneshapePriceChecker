namespace RuneshapePriceChecker.Runes;

public sealed class RuneTileLocator(RuneGlyphMatcher? matcher = null)
{
    private readonly RuneGlyphMatcher _matcher = matcher ?? new();
    private long _lastFrameHash;
    private string? _lastGeometry;
    private IReadOnlyList<RowRuneScanResult>? _cachedRows;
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
        for (var row = 0; row < rowTextCenters.Count; row++)
        {
            var tiles = new List<RuneTileScanResult>();
            var firstX = (int)Math.Round(57 * u - regionOffsetX);
            var firstY = (int)Math.Round(rowTextCenters[row] - (controllerLayout ? 53 : 16.5) * u);
            var dx = 0; var dy = 0;
            for (var col = 0; col < 10; col++)
            {
                var x = firstX + (int)Math.Round(col * 40.4 * u) + dx; var y = firstY + dy;
                var radius = Math.Max(1, (int)Math.Round((col == 0 ? 4 : 1) * u));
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
                if (best is null || best.Kind == RuneMatchKind.Blank) break;
                if (col == 0) { dx = bestBounds.X - firstX; dy = bestBounds.Y - firstY; }
                tiles.Add(new(bestBounds, best.RuneName, best.Score, best.SecondBestScore, best.Kind));
            }
            rows.Add(new(row, tiles.AsReadOnly()));
        }
        _cachedRows = rows.AsReadOnly();
        return _cachedRows;
    }
}

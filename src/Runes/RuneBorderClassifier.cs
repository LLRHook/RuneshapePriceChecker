namespace RuneshapePriceChecker.Runes;

/// <summary>Conservative provisional gold classifier. Multiple rows must agree on a column.</summary>
public sealed class RuneBorderClassifier
{
    public IReadOnlyList<RowRuneScanResult> Classify(Bitmap bitmap, IReadOnlyList<RowRuneScanResult> rows, bool experimental = true)
    {
        var pixels = new RunePixels(bitmap);
        var colors = rows.Select(row => row.Tiles.Select(tile => Ring(pixels, tile.Bounds)).ToArray()).ToArray();
        var blueColumns = Enumerable.Range(0, 10).Where(c =>
            colors.Count(row => row.Length > c && row[c].R - row[c].B < 26) >= Math.Max(2, rows.Count / 2 + 1)).ToHashSet();
        var candidates = new HashSet<(int Row, int Col)>();
        for (var r = 0; r < rows.Count; r++)
        {
            var cs = colors[r];
            var plain = cs.Where(c => c.R - c.B >= 26).ToArray();
            var baseline = plain.Select(c => (int)Math.Max(c.R, Math.Max(c.G, c.B))).DefaultIfEmpty(255).Min();
            if (plain.Length == 1)
            {
                var onlyColumn = Array.FindIndex(cs, c => c.R - c.B >= 26);
                var siblings = colors.Where((_, row) => row != r)
                    .SelectMany(row => row.Where((c, col) => col != onlyColumn && c.R - c.B >= 26))
                    .Select(c => (int)Math.Max(c.R, Math.Max(c.G, c.B))).Order().ToArray();
                // Plain brackets are darker than their local parchment. Use that
                // relative reference when the panel has no independent sibling column.
                baseline = siblings.Length > 0 ? siblings[siblings.Length / 2] : (int)(pixels.BackgroundColor(rows[r].Tiles[onlyColumn].Bounds).R * .82);
            }
            for (var c = 0; c < cs.Length; c++)
                if (cs[c].R - cs[c].B >= 45 && cs[c].R >= 165 && cs[c].G >= 135 && cs[c].R >= baseline + 22) candidates.Add((r, c));
        }
        var columns = candidates.GroupBy(c => c.Col).Where(group =>
        {
            var eligible = rows.Count(row => row.Tiles.Count > group.Key);
            return eligible >= 2 && group.Count() == eligible;
        }).Select(group => group.Key).ToHashSet();
        if (columns.Count > 2) columns.Clear();
        var result = new List<RowRuneScanResult>();
        for (var r = 0; r < rows.Count; r++)
        {
            var tiles = rows[r].Tiles.Select((tile, c) =>
            {
                var color = colors[r][c]; var delta = color.R - color.B;
                var kind = delta < 26 || blueColumns.Contains(c) ? RuneBorderKind.BlueInscribed : experimental && columns.Contains(c) ? RuneBorderKind.GoldCarry : RuneBorderKind.Plain;
                return tile with { BorderKind = kind, RedMinusBlue = delta, MaxChannel = Math.Max(color.R, Math.Max(color.G, color.B)) };
            }).ToArray();
            var confidence = !experimental ? GoldDetectionConfidence.Uncertain : columns.Count > 0 ? GoldDetectionConfidence.Confirmed : candidates.Count > 0 ? GoldDetectionConfidence.Uncertain : GoldDetectionConfidence.None;
            result.Add(rows[r] with { Tiles = Array.AsReadOnly(tiles), GoldConfidence = confidence });
        }
        return result.AsReadOnly();
    }
    private static Color Ring(RunePixels pixels, Rectangle b)
    {
        Color best = default; var lowest = int.MaxValue;
        // Search the narrow outer ring: glyph matching can land a pixel inside the brackets.
        foreach (var inset in new[] { -.03, 0, .015, .03, .045 })
        {
            var red = new List<int>(); var green = new List<int>(); var blue = new List<int>();
            for (var i = 0; i < 40; i++)
            {
                var t = .2 + .6 * i / 39;
                foreach (var (x, y) in new[] { (t, inset), (t, 1 - inset), (inset, t), (1 - inset, t) })
                {
                    var c = pixels.ColorAt((int)Math.Round(b.X + x * b.Width), (int)Math.Round(b.Y + y * b.Height));
                    red.Add(c.R); green.Add(c.G); blue.Add(c.B);
                }
            }
            red.Sort(); green.Sort(); blue.Sort();
            var color = Color.FromArgb(red[80], green[80], blue[80]);
            if (color.R + color.G + color.B < lowest) { best = color; lowest = color.R + color.G + color.B; }
        }
        return best;
    }
}

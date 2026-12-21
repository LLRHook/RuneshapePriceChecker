namespace RuneshapePriceChecker.Runes;

/// <summary>Conservative provisional gold classifier. Multiple rows must agree on a column.</summary>
public sealed class RuneBorderClassifier
{
    public IReadOnlyList<RowRuneScanResult> Classify(Bitmap bitmap, IReadOnlyList<RowRuneScanResult> rows, bool experimental = true)
    {
        var pixels = new RunePixels(bitmap);
        var colors = rows.Select(row => row.Tiles.Select(tile => Ring(pixels, tile.Bounds)).ToArray()).ToArray();
        var outerColors = rows.Select(row => row.Tiles.Select(tile => OuterGoldRing(pixels, tile.Bounds)).ToArray()).ToArray();
        var blueColumns = Enumerable.Range(0, 10).Where(c =>
            colors.Count(row => row.Length > c && row[c].R - row[c].B < 26) >= Math.Max(2, rows.Count / 2 + 1)).ToHashSet();
        var candidates = new HashSet<(int Row, int Col)>();
        var outerHits = new HashSet<(int Row, int Col)>();
        for (var r = 0; r < rows.Count; r++)
        {
            var cs = colors[r];
            var ocs = outerColors[r];
            var plain = cs.Where(c => c.R - c.B >= 26).ToArray();
            var baseline = plain.Select(c => (int)Math.Max(c.R, Math.Max(c.G, c.B))).DefaultIfEmpty(255).Min();
            var outerPlainGb = Enumerable.Range(0, cs.Length).Where(c => cs[c].R - cs[c].B >= 26 && !blueColumns.Contains(c))
                .Select(c => ocs[c].G - ocs[c].B).DefaultIfEmpty(30).Min();
            if (plain.Length == 1)
            {
                var onlyColumn = Array.FindIndex(cs, c => c.R - c.B >= 26);
                var siblings = colors.Where((_, row) => row != r)
                    .SelectMany(row => row.Where((c, col) => col != onlyColumn && c.R - c.B >= 26))
                    .Select(c => (int)Math.Max(c.R, Math.Max(c.G, c.B))).Order().ToArray();
                // Plain brackets are darker than their local parchment. Use that
                // relative reference when the panel has no independent sibling column.
                baseline = siblings.Length > 0 ? siblings[siblings.Length / 2] : (int)(pixels.BackgroundColor(rows[r].Tiles[onlyColumn].Bounds).R * .82);
                var outerSiblings = Enumerable.Range(0, rows.Count).Where(row => row != r)
                    .SelectMany(row => Enumerable.Range(0, colors[row].Length)
                        .Where(col => col != onlyColumn && colors[row][col].R - colors[row][col].B >= 26 && !blueColumns.Contains(col))
                        .Select(col => outerColors[row][col].G - outerColors[row][col].B)).Order().ToArray();
                outerPlainGb = outerSiblings.Length > 0 ? outerSiblings[outerSiblings.Length / 2] : 30;
            }
            for (var c = 0; c < cs.Length; c++)
            {
                if (cs[c].R - cs[c].B < 26 || blueColumns.Contains(c)) continue;
                var innerGold = cs[c].R - cs[c].B >= 45 && cs[c].R >= 165 && cs[c].G >= 135 && cs[c].R >= baseline + 22;
                var oc = ocs[c];
                // Real PoE2 carry-forward gold is bright yellow (high G-B), separating cleanly
                // from brown tile frames (high R-B, low G-B), parchment, and pale hover outlines.
                var outerGold = oc.R - oc.B >= 80 && oc.G - oc.B >= 55 && oc.R >= 165 && oc.G >= 150 && oc.G - oc.B >= outerPlainGb + 35;
                if (innerGold || outerGold) candidates.Add((r, c));
                if (outerGold) outerHits.Add((r, c));
            }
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
                var color = colors[r][c];
                var delta = color.R - color.B;
                var kind = delta < 26 || blueColumns.Contains(c) ? RuneBorderKind.BlueInscribed : experimental && columns.Contains(c) ? RuneBorderKind.GoldCarry : RuneBorderKind.Plain;
                var metricColor = kind == RuneBorderKind.GoldCarry && outerHits.Contains((r, c)) ? outerColors[r][c] : color;
                return tile with { BorderKind = kind, RedMinusBlue = metricColor.R - metricColor.B, MaxChannel = Math.Max(metricColor.R, Math.Max(metricColor.G, metricColor.B)) };
            }).ToArray();
            var confidence = !experimental ? GoldDetectionConfidence.Uncertain : columns.Count > 0 ? GoldDetectionConfidence.Confirmed : candidates.Count > 0 ? GoldDetectionConfidence.Uncertain : GoldDetectionConfidence.None;
            result.Add(rows[r] with { Tiles = Array.AsReadOnly(tiles), GoldConfidence = confidence });
        }
        return result.AsReadOnly();
    }
    private static Color OuterGoldRing(RunePixels pixels, Rectangle b)
    {
        // Real PoE2 carry-forward gold wraps outside the dark brown inner tile border.
        // Glyph alignment can shift bounds by 2-3 px, so find the gold band on each
        // side independently and take the 2nd-lowest side (requiring >= 3 gold sides).
        var sideBest = new Color[4];
        for (var side = 0; side < 4; side++)
        {
            Color best = default; var bestScore = int.MinValue;
            foreach (var inset in new[] { -.11, -.09, -.07, -.05, -.03, -.01 })
            {
                var red = new List<int>(); var green = new List<int>(); var blue = new List<int>();
                for (var i = 0; i < 30; i++)
                {
                    var t = .2 + .6 * i / 29;
                    var (x, y) = side switch { 0 => (t, inset), 1 => (t, 1 - inset), 2 => (inset, t), _ => (1 - inset, t) };
                    var c = pixels.ColorAt((int)Math.Round(b.X + x * b.Width), (int)Math.Round(b.Y + y * b.Height));
                    red.Add(c.R); green.Add(c.G); blue.Add(c.B);
                }
                red.Sort(); green.Sort(); blue.Sort();
                var color = Color.FromArgb(red[15], green[15], blue[15]);
                var score = color.G - color.B;
                if (score > bestScore) { best = color; bestScore = score; }
            }
            sideBest[side] = best;
        }
        Array.Sort(sideBest, (a, c) => (a.G - a.B).CompareTo(c.G - c.B));
        return sideBest[1];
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

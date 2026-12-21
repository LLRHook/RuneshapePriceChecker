# Rune recognition data

The catalog was derived from PoE2DB's Verisium Remnant page and its recipe list (324 recipes, retrieved 2026-12-21). The 33 glyph masks exclude Bait, whose icon duplicates Power. The source list retains the special Bait recipe for completeness; it is never used as a recognition fallback.

Each 1024-value mask is a 32 by 32, row-major, zero-mean unit-normalized vector. Generation: green times alpha; clamp `(value - 110) / 110` to [0,1]; area resize to 45 by 45; center crop to 32 by 32; Gaussian blur sigma 0.8; normalize. Original game artwork is not embedded.

Recipe keys preserve level annotations and separate trailing `xN` quantities from reward names. Keep those annotations: different gem levels can have different recipes. Confident visual glyphs take precedence over recipes, and partial fallback preserves every confident glyph.

Gold detection is provisional. It requires warm, bright borders relative to plain siblings and agreement across at least two eligible rows in one or two columns. A single row or a hovered row cannot confirm carry. The Advisor experimental option disables all confirmed carry claims. A real in-game gold capture is still needed for calibration.

The read-side snapshot exposes immutable row/tile records with original row indices, bounds, glyph scores, and border telemetry. `RemnantAdvisor.Evaluate(snapshot, options, chaosPricesByRowIndex)` returns row advice, the optional remnant warning, and the best-pick row index. Display switches are provided for the overlay consumer; the engine retains complete safety analysis while enabled.

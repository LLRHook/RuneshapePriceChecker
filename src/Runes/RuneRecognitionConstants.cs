namespace RuneshapePriceChecker.Runes;

public static class RuneRecognitionConstants
{
    public const int MaskSize = 32;
    public const float AcceptScore = 0.50f;
    public const float MinimumLead = 0.15f;
    public const float BlankScore = 0.40f;
}

public enum RuneMatchKind { Blank, Unknown, Recognized }
public enum RuneBorderKind { Plain, BlueInscribed, GoldCarry }
public enum GoldDetectionConfidence { None, Uncertain, Confirmed }
public sealed record RuneGlyphMatch(string? RuneName, float Score, float SecondBestScore, RuneMatchKind Kind);
public sealed record RuneTileScanResult(Rectangle Bounds, string? RuneName, float Score, float SecondBestScore,
    RuneMatchKind MatchKind, RuneBorderKind BorderKind = RuneBorderKind.Plain, int RedMinusBlue = 0, int MaxChannel = 0);
public sealed record RowRuneScanResult(int RowIndex, IReadOnlyList<RuneTileScanResult> Tiles,
    GoldDetectionConfidence GoldConfidence = GoldDetectionConfidence.None, bool FromRecipe = false);

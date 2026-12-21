using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using RuneshapePriceChecker.App.Dashboard;
using RuneshapePriceChecker.Configuration;
using RuneshapePriceChecker.Contracts;
using RuneshapePriceChecker.OCR;
using RuneshapePriceChecker.Overlay;
using RuneshapePriceChecker.Runes;
using Xunit;
using Xunit.Abstractions;
namespace RuneshapePriceChecker.Tests.Runes;
public class BrightnessSafetyRegressionTests(ITestOutputHelper output)
{
    private static readonly int[] Centers = Enumerable.Range(0,8).Select(i => (int)Math.Round(17.5+i*47.2)).ToArray();
    private static Bitmap Example() { using var s=typeof(RuneCatalog).Assembly.GetManifestResourceStream("RuneshapePriceChecker.img.example.png")!; using var b=new Bitmap(s); return b.Clone(new Rectangle(49,117,497,536),PixelFormat.Format24bppRgb); }
    private static Bitmap Transform(Bitmap src,int h,int brightness)
    {
        var u=h/1080.0; var b=new Bitmap((int)Math.Round(src.Width*u),(int)Math.Round(src.Height*u));
        using var g=Graphics.FromImage(b); using var a=new ImageAttributes();
        var factor=1+brightness/100f;
        a.SetColorMatrix(new ColorMatrix(new[] {new[]{factor,0f,0f,0f,0f},new[]{0f,factor,0f,0f,0f},new[]{0f,0f,factor,0f,0f},new[]{0f,0f,0f,1f,0f},new[]{0f,0f,0f,0f,1f}}));
        g.DrawImage(src,new Rectangle(0,0,b.Width,b.Height),0,0,src.Width,src.Height,GraphicsUnit.Pixel,a); return b;
    }
    private static IReadOnlyList<RowRuneScanResult> Locate(Bitmap b,int h) => new RuneTileLocator().Locate(b,Centers.Select(y=>(int)Math.Round(y*h/1080.0)).ToArray(),h,(int)Math.Round(49*h/1080.0));
    [Theory] [InlineData(900)] [InlineData(1080)] [InlineData(1200)] [InlineData(1440)] [InlineData(1600)] [InlineData(2160)]
    public void BrightnessNeverDropsVisibleAvoidOrInventsBlankTiles(int h)
    {
        using var src=Example(); var original=Locate(src,1080);
        using var safe=Example();
        using var opulent=src.Clone(original[4].Tiles[3].Bounds,src.PixelFormat);
        using var avoid=src.Clone(original[4].Tiles[1].Bounds,src.PixelFormat);
        foreach(var brightness in new[]{-30,-20,0,10,20,30,40})
        {
            using var image=Transform(src,h,brightness); var rows=Locate(image,h);
            Assert.True(rows.Sum(r=>r.Tiles.Count)==26,$"{h}/{brightness}: "+string.Join(";",rows.Select(r=>string.Join(",",r.Tiles.Select(t=>t.RuneName??"?")))));
            Assert.All(new RemnantAdvisor().Evaluate(new(Enumerable.Repeat("unmatched",8).ToArray(),DateTimeOffset.UtcNow,RowRunes:rows),new()).Rows,r=>Assert.Equal(RowVerdict.AvoidRed,r.Verdict));
            for(var col=0;col<4;col++)
            {
                using(var g=Graphics.FromImage(safe)) for(var c=0;c<4;c++) g.DrawImage(c==col?avoid:opulent,original[4].Tiles[c].Bounds);
                using var transformed=Transform(safe,h,brightness); var row=Locate(transformed,h)[4] with {RowIndex=0};
                var advice=new RemnantAdvisor().Evaluate(new(["unmatched"],DateTimeOffset.UtcNow,RowRunes:[row]),new());
                Assert.Equal(RowVerdict.AvoidRed,advice.Rows[0].Verdict); Assert.Contains("Bloodletting",advice.Rows[0].Text);
            }
            using var blank=new Bitmap(src.Width,src.Height); using(var g=Graphics.FromImage(blank)) g.Clear(Color.FromArgb(160,140,100));
            using var scaledBlank=Transform(blank,h,brightness); Assert.All(Locate(scaledBlank,h),r=>Assert.Empty(r.Tiles));
        }
    }
    [Theory] [InlineData(false)] [InlineData(true)]
    public void CoveredFirstTileDoesNotMisalignBloodletting(bool cursor)
    {
        using var image=Example(); var b=Locate(image,1080)[4].Tiles[0].Bounds;
        using(var g=Graphics.FromImage(image))
        {
            if(!cursor) g.FillRectangle(Brushes.Black,b);
            else { var p=new[]{new Point(b.X+6,b.Y+3),new Point(b.X+6,b.Y+30),new Point(b.X+14,b.Y+23),new Point(b.X+28,b.Y+23)}; g.FillPolygon(Brushes.Gainsboro,p); using var pen=new Pen(Color.Black,2);g.DrawPolygon(pen,p); }
        }
        var row=Locate(image,1080)[4] with {RowIndex=0}; Assert.Equal(RuneMatchKind.Recognized,row.Tiles[1].MatchKind);Assert.Equal("Bloodletting",row.Tiles[1].RuneName);
        var advice=new RemnantAdvisor().Evaluate(new(["unmatched"],DateTimeOffset.UtcNow,RowRunes:[row]),new()); Assert.Equal(RowVerdict.AvoidRed,advice.Rows[0].Verdict);Assert.Contains("Bloodletting",advice.Rows[0].Text);
    }
    [Theory] [InlineData(1080)] [InlineData(1440)] [InlineData(2160)]
    public void FiveDebugRecapturesKeepExactly26TilesAndBorders(int h)
    {
        using var src=Example();using var image=Transform(src,h,0);
        var before=new RuneBorderClassifier().Classify(image,Locate(image,h)); var rows=before;
        for(var cycle=0;cycle<5;cycle++)
        {
            using(var g=Graphics.FromImage(image)) { g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;g.PixelOffsetMode=System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;foreach(var entry in DebugOverlayService.BuildRuneDebugEntries(rows,true)){using var p=new Pen(entry.Color,1);g.DrawRectangle(p,entry.Bounds);} }
            rows=new RuneBorderClassifier().Classify(image,Locate(image,h)); Assert.Equal(26,rows.Sum(r=>r.Tiles.Count)); Assert.Equal(before.SelectMany(r=>r.Tiles).Select(t=>t.BorderKind),rows.SelectMany(r=>r.Tiles).Select(t=>t.BorderKind));
        }
    }
    [Theory] [InlineData(0)] [InlineData(30)] [InlineData(40)]
    public void TwoTilePlainPanelsNeverConfirmGold(int brightness)
    {
        using var src=Example();using var image=Transform(src,1080,brightness);var rows=Locate(image,1080).Skip(5).ToArray();
        Assert.All(new RuneBorderClassifier().Classify(image,rows),r=>{Assert.Equal(GoldDetectionConfidence.None,r.GoldConfidence);Assert.DoesNotContain(r.Tiles,t=>t.BorderKind==RuneBorderKind.GoldCarry);});
        using(var g=Graphics.FromImage(image)) using(var p=new Pen(Color.FromArgb(222,182,90),4)) foreach(var row in rows) {var b=row.Tiles[1].Bounds;g.DrawRectangle(p,b.X+1,b.Y+1,b.Width-3,b.Height-3);}
        // Drawn gold is tested at its native brightness; the no-gold case above covers bright parchment.
        if(brightness==0) Assert.All(new RuneBorderClassifier().Classify(image,rows),r=>{Assert.Equal(GoldDetectionConfidence.Confirmed,r.GoldConfidence);Assert.Equal(RuneBorderKind.GoldCarry,r.Tiles[1].BorderKind);});
    }
    [Theory] [InlineData(1080)] [InlineData(1440)] [InlineData(2160)]
    public void BlankScanMedianStaysBelow30Milliseconds(int h)
    {
        using var src=new Bitmap(497,536);using(var g=Graphics.FromImage(src))g.Clear(Color.FromArgb(160,140,100));using var image=Transform(src,h,0);
        Locate(image,h);var times=new List<double>();for(var i=0;i<7;i++){var w=Stopwatch.StartNew();Assert.All(Locate(image,h),r=>Assert.Empty(r.Tiles));times.Add(w.Elapsed.TotalMilliseconds);}var median=times.Order().ElementAt(3);output.WriteLine($"{h}: blank median {median:F2} ms");Assert.True(median<30,$"{h}: {median:F2} ms");
    }
    [Fact]
    public void RecognitionPipelinePreservesUnreadableRuneRowInSnapshot()
    {
        var reader=(OcrLeagueWindowReader)RuntimeHelpers.GetUninitializedObject(typeof(OcrLeagueWindowReader));var type=typeof(OcrLeagueWindowReader);
        void Set(string n,object v)=>type.GetField(n,BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(reader,v);
        Set("_appOptions",new StaticOptionsMonitor<AppOptions>(new(){LogLevel=LogLevel.Information}));
        Set("_retryRegions",new List<Rectangle>());Set("_rejectedRegions",new List<Rectangle>());
        Set("_lastRowTexts",new[]{"Mind Rune","12"});Set("_lastOcrRowYPositions",new[]{10,57});Set("_lastOcrRowHeights",new[]{17,19});
        Set("_runContext",Activator.CreateInstance(type.GetNestedType("OcrRunContext",BindingFlags.NonPublic)!,"test",new[]{10,57},0L)!);
        Set("_lastRowRunes",new RowRuneScanResult[]{new(0,[new(new(0,0,33,33),"Opulent",.9f,.1f,RuneMatchKind.Recognized)]),new(1,[new(new(0,0,33,33),"Toxic",.9f,.1f,RuneMatchKind.Recognized)])});
        Set("_dashboard",new DashboardService(null!));Set("_metrics",new DebugMetricsCollector());
        var snapshot=reader.BuildRecognizedSnapshot("",DateTimeOffset.UtcNow);
        Assert.Equal(new[]{"Mind Rune",""},snapshot.ItemNames);Assert.Equal(new[]{10,57},snapshot.RowYPositions);Assert.Equal(19,snapshot.RowBounds![1].Height);
        var advice=new RemnantAdvisor().Evaluate(snapshot,new());Assert.Equal(RowVerdict.AvoidRed,advice.Rows[1].Verdict);Assert.Contains("Toxic",advice.Rows[1].Text);
    }
    [Theory] [InlineData(1080)] [InlineData(1440)] [InlineData(2160)]
    public void DarkCoversOverTrailingAvoidNeverProduceGreen(int h)
    {
        using var src=Example(); var orig=Locate(src,1080);
        using var safeBase=Example();
        using var opulent=src.Clone(orig[4].Tiles[3].Bounds,src.PixelFormat);
        using var avoid=src.Clone(orig[4].Tiles[1].Bounds,src.PixelFormat);
        using(var g=Graphics.FromImage(safeBase))
            for(var c=0;c<4;c++) g.DrawImage(c==3?avoid:opulent,orig[4].Tiles[c].Bounds);
        var colors=new[]{Color.FromArgb(10,10,12),Color.FromArgb(15,12,8),Color.FromArgb(30,22,14),Color.FromArgb(60,45,30),Color.FromArgb(40,30,20)};
        foreach(var color in colors)
        {
            foreach(var mode in new[]{"tile","wide","above","ellipse","majority"})
            {
                using var image=Transform(safeBase,h,0);
                var row4=Locate(image,h)[4]; var t3=row4.Tiles[3].Bounds;
                using(var g=Graphics.FromImage(image)) using(var br=new SolidBrush(color))
                {
                    if(mode=="tile") g.FillRectangle(br,t3);
                    else if(mode=="wide") g.FillRectangle(br,t3.X-2,t3.Y-2,image.Width-t3.X+2,t3.Height+4);
                    else if(mode=="above") g.FillRectangle(br,t3.X-4,Math.Max(0,t3.Y-t3.Height*2),t3.Width+8,t3.Height*3+4);
                    else if(mode=="ellipse") g.FillEllipse(br,t3.X-4,t3.Y-4,t3.Width+8,t3.Height+8);
                    else g.FillRectangle(br,t3.X-4,0,image.Width-t3.X+4,image.Height);
                }
                var located=Locate(image,h);
                var row=located[4] with {RowIndex=0};
                var advice=new RemnantAdvisor().Evaluate(new(["unmatched"],DateTimeOffset.UtcNow,RowRunes:[row]),new());
                Assert.True(advice.Rows[0].Verdict is RowVerdict.AvoidRed or RowVerdict.CheckRunes,$"{h}/{color}/{mode}: got {advice.Rows[0].Verdict} ({advice.Rows[0].Text})");
                Assert.Null(advice.BestPickRowIndex);
            }
        }
    }
    [Theory] [InlineData(1080)] [InlineData(1440)] [InlineData(2160)]
    public void LargeDarkCoverOver75To90PercentOfSlotsNeverProducesGreen(int h)
    {
        using var src=Example(); var orig=Locate(src,1080);
        using var opulent=src.Clone(orig[4].Tiles[3].Bounds,src.PixelFormat);
        using var avoid=src.Clone(orig[4].Tiles[1].Bounds,src.PixelFormat);
        var u=h/1080.0;
        var colors=new[]{Color.FromArgb(10,10,12),Color.FromArgb(15,12,8),Color.FromArgb(30,22,14),Color.FromArgb(60,45,30)};
        foreach(var tileCount in new[]{2,3,4})
        {
            foreach(var rowCount in new[]{1,2,8})
            {
                using var panel=Example();
                using(var g=Graphics.FromImage(panel))
                {
                    for(var r=0;r<rowCount;r++)
                    {
                        var y=orig[r].Tiles[0].Bounds.Y;
                        // Clear row tile area to uniform parchment first, then place (tileCount-1) Opulent + 1 trailing Avoid
                        using(var bg=new SolidBrush(Color.FromArgb(165,146,112))) g.FillRectangle(bg,0,y-2,panel.Width,orig[r].Tiles[0].Bounds.Height+4);
                        for(var c=0;c<tileCount;c++) g.DrawImage(c==tileCount-1?avoid:opulent,new Rectangle((int)Math.Round(5+c*40.4),y,33,33));
                    }
                }
                var centers=Centers.Take(rowCount).Select(y=>(int)Math.Round(y*u)).ToArray();
                foreach(var color in colors)
                {
                    foreach(var rightX in new[]{(int)Math.Round(400*u), (int)Math.Round(panel.Width*u)})
                    {
                        using var image=Transform(panel,h,0);
                        var coverX=(int)Math.Round((5+(tileCount-1)*40.4-2)*u);
                        using(var g=Graphics.FromImage(image)) using(var br=new SolidBrush(color))
                            g.FillRectangle(br,coverX,0,Math.Max(1,rightX-coverX),image.Height);
                        var located=new RuneTileLocator().Locate(image,centers,h,(int)Math.Round(49*u));
                        var advice=new RemnantAdvisor().Evaluate(new(Enumerable.Repeat("unmatched",rowCount).ToArray(),DateTimeOffset.UtcNow,RowRunes:located),new());
                        Assert.All(advice.Rows,r=>Assert.True(r.Verdict is RowVerdict.AvoidRed or RowVerdict.CheckRunes,$"{h}/tiles={tileCount}/rows={rowCount}/{color}/rx={rightX}: got {r.Verdict} ({r.Text})"));
                        Assert.Null(advice.BestPickRowIndex);
                    }
                }
            }
        }
    }
}

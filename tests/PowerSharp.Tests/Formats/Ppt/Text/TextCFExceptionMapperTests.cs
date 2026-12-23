// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;

namespace PowerSharp.Tests.Formats.Ppt.Text;

/// <summary>The character formatting (T22.06.04, FR-PPT-099, FR-PPT-100, SR-PPT-005, SR-PPT-032, SR-PPT-033).</summary>
[TestClass]
public sealed class TextCFExceptionMapperTests
{
    [TestMethod]
    public void Apply_StyleFlags_OnAndOff()
    {
        Assert.IsTrue(Map(new ByteWriter().U32(1).U16(1)).Bold);
        Assert.IsFalse(Map(new ByteWriter().U32(1).U16(0)).Bold);
        Assert.IsTrue(Map(new ByteWriter().U32(2).U16(2)).Italic);
        Assert.IsNull(Map(new ByteWriter().U32(2).U16(3)).Bold);
        Assert.AreEqual(TextUnderline.Single, Map(new ByteWriter().U32(4).U16(4)).Underline);
        Assert.AreEqual(TextUnderline.None, Map(new ByteWriter().U32(4).U16(0)).Underline);
        Assert.IsTrue(Map(new ByteWriter().U32(0x80).U16(0x80)).Kumimoji);
    }

    [TestMethod]
    public void Apply_Shadow_IsTheShadowPowerPointWrites()
    {
        // <a:outerShdw blurRad="38100" dist="38100" dir="2700000" algn="tl"><a:srgbClr val="C0C0C0"/> in PowerPoint's conversion.
        OuterShadow shadow = ((EffectList)Map(new ByteWriter().U32(0x10).U16(0x10)).Effects!).OuterShadow!;
        Assert.AreEqual(38_100, shadow.BlurRadius.Emu);
        Assert.AreEqual(38_100, shadow.Distance.Emu);
        Assert.AreEqual(new Angle(2_700_000), shadow.Direction);
        Assert.AreEqual(ColorSpec.FromSrgb(0xC0, 0xC0, 0xC0), shadow.Color);
        Assert.AreEqual(EffectList.Empty, Map(new ByteWriter().U32(0x10).U16(0)).Effects);
    }

    [TestMethod]
    public void Apply_FarEastHintAndGrouping_DeclareNothing()
    {
        RunProperties properties = Map(new ByteWriter().U32(0x3C20).U16(0x0420));

        Assert.AreEqual(new RunProperties().Bold, properties.Bold);
        Assert.IsFalse(properties.HasPreserved);
        Assert.IsNull(properties.Fill);
    }

    [TestMethod]
    public void Apply_Emboss_IsPreservedAndReported()
    {
        var report = PptLoadReportBuilder.For(DocumentFormat.Ppt, new PptLoadOptions { ReportConversion = true });
        var target = new RunProperties();
        var cursor = new TextAtomCursor(new ByteWriter().U32(0x200).U16(0x200).ToArray());

        TextCFExceptionMapper.Apply(TextCFException.Read(ref cursor), target, PptText.Context(out _, report: report));

        PreservedPayload payload = target.Preserved.Single();
        Assert.AreEqual(PreservedFormat.Ppt, payload.Format);
        CollectionAssert.AreEqual(new byte[] { 1 }, payload.Data.ToArray());
        Assert.AreEqual(1, report.Count);
    }

    [TestMethod]
    public void Apply_Typefaces()
    {
        FontTable fonts = PptText.FontsOf("Latin", "East", "Ansi", "Sym");

        RunProperties all = Map(new ByteWriter().U32(0xE10000).U16(0, 1, 2, 3), fonts);

        Assert.AreEqual("Latin", all.Latin!.Typeface);
        Assert.AreEqual("East", all.EastAsian!.Typeface);
        Assert.AreEqual("Sym", all.Symbol!.Typeface);
        Assert.IsNull(all.ComplexScript);
        Assert.IsNull(Map(new ByteWriter().U32(0x210000).U16(17, 0xFFFF), fonts).Latin);
    }

    [TestMethod]
    public void Apply_Size()
    {
        Assert.AreEqual(Length.FromPoints(44), Map(new ByteWriter().U32(0x20000).U16(44)).Size);
        Assert.AreEqual(Length.FromPoints(4000), Map(new ByteWriter().U32(0x20000).U16(30_000)).Size);
        Assert.IsNull(Map(new ByteWriter().U32(0x20000).U16(-5)).Size);
    }

    [TestMethod]
    [DataRow(0, SchemeColor.Background1)]
    [DataRow(1, SchemeColor.Text1)]
    [DataRow(2, SchemeColor.Background2)]
    [DataRow(3, SchemeColor.Text2)]
    [DataRow(4, SchemeColor.Accent1)]
    [DataRow(5, SchemeColor.Accent2)]
    [DataRow(6, SchemeColor.Hyperlink)]
    [DataRow(7, SchemeColor.FollowedHyperlink)]
    public void Apply_SchemeColor(int index, SchemeColor expected)
    {
        Assert.AreEqual(Fill.Solid(ColorSpec.FromScheme(expected)), Map(new ByteWriter().U32(0x40000).U8(9, 9, 9, index)).Fill);
    }

    [TestMethod]
    public void Apply_ColorKinds()
    {
        Assert.AreEqual(Fill.Solid(ColorSpec.FromSrgb(255, 1, 2)), Map(new ByteWriter().U32(0x40000).U8(255, 1, 2, 0xFE)).Fill);
        Assert.IsNull(Map(new ByteWriter().U32(0x40000).U8(255, 1, 2, 0xFF)).Fill);
        var cursor = new TextAtomCursor(new ByteWriter().U32(0x40000).U8(255, 1, 2, 8).ToArray());
        var target = new RunProperties();
        TextCFExceptionMapper.Apply(TextCFException.Read(ref cursor), target, PptText.Context(out CollectingDiagnosticsSink sink));
        Assert.IsNull(target.Fill);
        Assert.AreEqual("PS2221", sink.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    [DataRow(30, 30_000)]
    [DataRow(-25, -25_000)]
    [DataRow(900, 100_000)]
    [DataRow(-900, -100_000)]
    public void Apply_Position(int value, int expected)
    {
        Assert.AreEqual(new Ratio(expected), Map(new ByteWriter().U32(0x80000).U16(value)).Baseline);
    }

    private static RunProperties Map(ByteWriter bytes, FontTable? fonts = null)
    {
        var cursor = new TextAtomCursor(bytes.ToArray());
        var value = TextCFException.Read(ref cursor);
        Assert.IsFalse(cursor.IsTruncated);
        Assert.AreEqual(0, cursor.Remaining);
        var target = new RunProperties();
        TextCFExceptionMapper.Apply(value, target, PptText.Context(out CollectingDiagnosticsSink sink, fonts));
        Assert.IsEmpty(sink.Diagnostics);
        return target;
    }
}

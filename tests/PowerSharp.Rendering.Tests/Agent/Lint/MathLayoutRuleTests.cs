// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations.Equations;
using PowerSharp.Equations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Tests.Agent.Lint.Fixtures;
using PowerSharp.Rendering.Tests.Fonts;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Agent.Lint;

/// <summary>PSL1901 and PSL1904, whose suggestions are applied to see the findings go (T19.19.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-407")]
public sealed class MathLayoutRuleTests
{
    // 30 letters are 300 pt wide at 20 pt, without the spaces of math, because each is half as wide as the size.
    private const string Long = "abcdefghijklmnopqrstuvwxyzabcd";

    private static MathItem Append(TextBody body, string latex, bool display = false)
    {
        Paragraph paragraph = body.Paragraphs[0];
        if (display)
        {
            paragraph.DetachRange(0, paragraph.Items.Count);
        }

        var item = MathItem.FromLatex(latex, display);
        paragraph.InsertItem(paragraph.Items.Count, item);
        return item;
    }

    [TestMethod]
    public void WithoutAMathFont_NothingIsSuggested()
    {
        using var deck = new FontLintDeck();
        MathItem item = Append(deck.Box("a "), "x");

        LintFinding finding = deck.Findings("PSL1901").Single();

        Assert.AreEqual(ElementRef.Of(item), finding.Ref);
        Assert.AreEqual(DiagnosticSeverity.Warning, finding.Severity);
        StringAssert.Contains(finding.Message, "Cambria Math");
        Assert.IsEmpty(finding.SuggestedOps);
    }

    // The font is not on the fallback list, so that layout does not find it by itself.
    [TestMethod]
    public void AMathFontThatIsNotAFallback_IsSuggested()
    {
        using var deck = new FontLintDeck(WithMath(EmbeddingTestFont.Create("House Symbols")));
        MathItem item = Append(deck.Box("a "), @"\frac{x}{y}");

        LintFinding finding = deck.FixAndRecheck("PSL1901");

        Assert.AreEqual(ElementRef.Of(item), finding.Ref);
        Assert.AreEqual("House Symbols", ((SetMathFormatOperation)finding.SuggestedOps.Single()).Font);
    }

    [TestMethod]
    public void AFallbackMathFont_IsNoFinding()
    {
        using var deck = new FontLintDeck(WithMath(EmbeddingTestFont.Create("STIX Two Math")));
        _ = Append(deck.Box("a "), "x");

        Assert.IsEmpty(deck.Findings("PSL1901"));
    }

    // Display math has no text before it, whose size it could take, and has the 18 pt of a text box.
    [TestMethod]
    [DataRow(false, "300")]
    [DataRow(true, "270")]
    public void AWideEquation_IsShrunkToItsLine(bool display, string width)
    {
        using var deck = new FontLintDeck();
        MathItem item = Append(deck.Box("a "), Long, display);

        LintFinding finding = deck.FixAndRecheck("PSL1904");

        Assert.AreEqual(ElementRef.Of(item), finding.Ref);
        Assert.AreEqual(DiagnosticSeverity.Warning, finding.Severity);
        StringAssert.Contains(finding.Message, width + " points wide");
        StringAssert.Contains(finding.Message, "its lines are 200");

        // 30 letters of 6.5 pt are 195 pt wide, those of 6.75 pt too wide.
        Assert.AreEqual(13, ((SetMathFormatOperation)finding.SuggestedOps.Single()).Size);
    }

    // 60 letters have room at 6.5 pt only.
    [TestMethod]
    public void AnEquationThatIsTooLongForEverySize_HasNoSuggestion()
    {
        using var deck = new FontLintDeck();
        _ = Append(deck.Box("a "), Long + Long);

        Assert.IsEmpty(deck.Findings("PSL1904").Single().SuggestedOps);
        deck.Options = LintOptions.Default.WithRule("PSL1904", new LintRuleSettings { Thresholds = new Dictionary<string, double> { ["minFontSize"] = 5 } });
        Assert.AreEqual(6.5, ((SetMathFormatOperation)deck.FixAndRecheck("PSL1904").SuggestedOps.Single()).Size);
    }

    [TestMethod]
    public void EquationsWithRoom_AndTextThatDoesNotWrap_AreNotReported()
    {
        using var deck = new FontLintDeck();
        _ = Append(deck.Box("a "), "x+y");
        _ = Append(deck.Box("a "), "x+y", display: true);
        TextBody open = deck.Box("a ");
        open.Properties.Wrap = TextWrapping.None;
        _ = Append(open, Long);

        Assert.IsEmpty(deck.Findings("PSL1904"));
    }

    // Twelve lines of 24 pt in a box of 100 pt: the scale that they need leaves the equation of 300 pt less than 200.
    [TestMethod]
    [DataRow(true, 0)]
    [DataRow(false, 1)]
    public void NormalAutofit_ShrinksEquationsToo(bool shrinks, int expected)
    {
        using var deck = new FontLintDeck();
        string lines = "a " + string.Concat(Enumerable.Repeat("\nb", 11));
        _ = Append(deck.Box(lines, autofit: shrinks ? new Autofit.Normal() : new Autofit.None()), Long);

        Assert.HasCount(expected, deck.Findings("PSL1904"));
    }

    [TestMethod]
    public void TheMarginsOfATableCell_Count()
    {
        using var deck = new FontLintDeck();
        Table table = deck.Slide.Shapes.Shapes.AddTable(1, 1, Text.FitTestDeck.Bounds(50, 50, 320, 40));
        TableCell cell = table[0, 0];
        TextBody body = cell.EnsureTextBody();
        body.SetText("a ");
        Text.FitTestDeck.SetSize(body, 20);
        _ = Append(body, Long);
        cell.Format.MarginLeft = cell.Format.MarginRight = Primitives.Length.FromPoints(10);
        Assert.IsEmpty(deck.Findings("PSL1904"));

        cell.Format.MarginLeft = Primitives.Length.FromPoints(40);

        _ = deck.FixAndRecheck("PSL1904");
    }

    // Adds the MATH table of the test font behind the others, whose offsets grow by the record that names it.
    private static byte[] WithMath(byte[] font)
    {
        byte[] math = MathTestFont.Table();
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        int directory = 12 + (count * 16);
        byte[] result = [.. font.AsSpan(0, directory), .. "MATH"u8, .. new byte[12], .. font.AsSpan(directory), .. math];
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(4), (ushort)(count + 1));
        for (int i = 0; i < count; i++)
        {
            Span<byte> offset = result.AsSpan(12 + (i * 16) + 8);
            BinaryPrimitives.WriteInt32BigEndian(offset, BinaryPrimitives.ReadInt32BigEndian(offset) + 16);
        }

        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(directory + 8), font.Length + 16);
        BinaryPrimitives.WriteInt32BigEndian(result.AsSpan(directory + 12), math.Length);
        return result;
    }
}

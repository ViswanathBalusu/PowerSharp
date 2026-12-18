// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Formats.Pptx.Omml;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using static PowerSharp.Tests.Formats.Pptx.Omml.OmmlReadHarness;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>
/// Tests of the reader of math runs and control properties (<see cref="MathRunReader"/>, <see cref="MathValueReader"/>, T19.02.04). The PowerPoint-authored fixture
/// follows what spec 19 section 6.2 describes PowerPoint as writing (<c>a:rPr</c> with <c>Cambria Math</c>, mathematical alphanumeric characters); the Word-pasted
/// fixture holds the WordprocessingML run properties, run content and revision marks that <c>CT_R</c> and <c>CT_CtrlPr</c> of ECMA-376-1 section 22.1.2 allow. The
/// expected values come from those definitions.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-MTH-050")]
[Requirement("SR-MTH-051")]
[Requirement("SR-MTH-052")]
[Requirement("SR-MTH-053")]
[Requirement("SR-MTH-054")]
[Requirement("SR-MTH-055")]
[Requirement("FR-MTH-052")]
[Requirement("FR-MTH-053")]
public sealed class MathRunReadTests
{
    // An equation as PowerPoint stores it: x squared plus one, with italic Cambria Math runs, the letter as U+1D465 and control properties on the superscript.
    private const string PowerPointFixture =
        "<m:oMathPara><m:oMathParaPr><m:jc m:val=\"centerGroup\"/></m:oMathParaPr><m:oMath>"
        + "<m:sSup><m:sSupPr><m:ctrlPr><a:rPr lang=\"en-US\" i=\"1\"><a:latin typeface=\"Cambria Math\" panose=\"02040503050406030204\" pitchFamily=\"18\" charset=\"0\"/></a:rPr></m:ctrlPr></m:sSupPr>"
        + "<m:e><m:r><a:rPr lang=\"en-US\" b=\"0\" i=\"1\"><a:latin typeface=\"Cambria Math\" panose=\"02040503050406030204\" pitchFamily=\"18\" charset=\"0\"/></a:rPr><m:t>\U0001D465</m:t></m:r></m:e>"
        + "<m:sup><m:r><a:rPr lang=\"en-US\" b=\"0\" i=\"1\"><a:latin typeface=\"Cambria Math\"/></a:rPr><m:t>2</m:t></m:r></m:sup></m:sSup>"
        + "<m:r><m:rPr><m:sty m:val=\"p\"/></m:rPr><a:rPr lang=\"en-US\" b=\"0\"><a:latin typeface=\"Cambria Math\"/></a:rPr><m:t>+1</m:t></m:r>"
        + "</m:oMath></m:oMathPara>";

    // The nodes of a zone pasted from Word: w:rPr on the runs and control properties, revision marks, and Word run content.
    private const string WordFixture =
        "<m:r><m:rPr><m:sty m:val=\"bi\"/></m:rPr><w:rPr><w:rFonts w:ascii=\"Cambria Math\" w:hAnsi=\"Cambria Math\"/><w:b/></w:rPr><m:t>a</m:t></m:r>"
        + "<m:f><m:fPr><m:ctrlPr><w:rPr><w:rFonts w:ascii=\"Cambria Math\"/><w:i/></w:rPr><w:ins w:id=\"1\" w:author=\"A\" w:date=\"2026-01-01T00:00:00Z\"><w:rPr><w:i/></w:rPr></w:ins></m:ctrlPr></m:fPr>"
        + "<m:num><m:r><w:rPr><w:i/></w:rPr><w:tab/><m:t>1</m:t><w:br/></m:r></m:num>"
        + "<m:den><m:r><m:t>2</m:t></m:r><m:ctrlPr><w:del w:id=\"2\" w:author=\"A\" w:date=\"2026-01-01T00:00:00Z\"><w:rPr><w:i/></w:rPr></w:del></m:ctrlPr></m:den></m:f>";

    // ---- fixtures ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void PowerPointFixture_ReadsRunsWithDrawingPropertiesAndAlphanumericsVerbatim()
    {
        InlineItem item = Read(PowerPointFixture, out RecordingDiagnosticsSink sink);

        sink.AssertNone();
        var paragraph = (MathParagraph)((MathItem)item).Content;
        IReadOnlyList<MathNode> nodes = paragraph.Zones[0].Nodes;
        Assert.HasCount(2, nodes);

        var power = (MathSuperscript)nodes[0];
        Assert.IsTrue(power.ControlProperties!.Italic);
        Assert.AreEqual("en-US", power.ControlProperties.Language);
        var x = (MathRun)power.Base.Nodes.Single();
        Assert.AreEqual("\U0001D465", x.Text);
        Assert.AreEqual(2, x.Text.Length);
        Assert.AreEqual("Cambria Math", x.DrawingProperties!.Latin?.Typeface);
        Assert.IsTrue(x.DrawingProperties.Italic);
        Assert.IsFalse(x.DrawingProperties.Bold);
        Assert.IsNull(x.Properties.Style);
        Assert.AreEqual("2", ((MathRun)power.Superscript.Nodes.Single()).Text);

        var plus = (MathRun)nodes[1];
        Assert.AreEqual("+1", plus.Text);
        Assert.AreEqual(MathStyle.Plain, plus.Properties.Style);
        Assert.AreEqual("Cambria Math", plus.DrawingProperties!.Latin?.Typeface);
        Assert.IsNull(plus.DrawingProperties.Italic);
        Assert.IsNull(plus.ControlProperties);
    }

    [TestMethod]
    public void WordFixture_PreservesWordPropertiesContentAndRevisionMarks_WithoutAReport()
    {
        MathZone zone = ReadZone(WordFixture, out RecordingDiagnosticsSink sink);

        sink.AssertNone();
        Assert.HasCount(2, zone.Nodes);

        // The run: its math properties are read, its w:rPr is kept at the place of a:rPr, and it has no DrawingML properties.
        var a = (MathRun)zone.Nodes[0];
        Assert.AreEqual("a", a.Text);
        Assert.AreEqual(MathStyle.BoldItalic, a.Properties.Style);
        Assert.IsNull(a.DrawingProperties);
        PreservedPayload wordProperties = a.Preserved.Single();
        Assert.AreEqual("rPr", wordProperties.LocalName);
        Assert.AreEqual(W, wordProperties.NamespaceUri);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), wordProperties.Anchor);
        StringAssert.Contains(wordProperties.Text, "w:rFonts");

        // The control properties of the fraction: no a:rPr, the w:rPr and the w:ins kept in order outside it.
        var fraction = (MathFraction)zone.Nodes[1];
        RunProperties control = fraction.ControlProperties!;
        Assert.IsNull(control.Italic);
        Assert.AreEqual("rPr|ins", string.Join("|", control.Preserved.Select(static payload => payload.LocalName)));
        Assert.IsTrue(control.Preserved.All(static payload => payload.Anchor == PreservedAnchor.PartLevel));
        StringAssert.Contains(control.Preserved.ElementAt(1).Text, "w:author=\"A\"");

        // The numerator run: w:rPr, then w:tab before the text and w:br after it.
        var one = (MathRun)fraction.Numerator.Nodes.Single();
        Assert.AreEqual("1", one.Text);
        Assert.AreEqual("rPr|tab|br", string.Join("|", one.Preserved.Select(static payload => payload.LocalName)));
        CollectionAssert.AreEqual(
            new[] { PreservedAnchor.BeforeChild(1), PreservedAnchor.BeforeChild(2), PreservedAnchor.AfterChild(2) },
            one.Preserved.Select(static payload => payload.Anchor).ToArray());

        // The control properties of the denominator argument keep its deletion mark.
        PreservedPayload deletion = fraction.Denominator.ControlProperties.Preserved.Single();
        Assert.AreEqual("del", deletion.LocalName);
        Assert.AreEqual(PreservedAnchor.PartLevel, deletion.Anchor);
    }

    [TestMethod]
    public void WordProperties_StayWhenAnEditAddsDrawingProperties()
    {
        MathRun run = ReadNode<MathRun>("<m:r><w:rPr><w:b/></w:rPr><m:t>a</m:t></m:r>");

        run.GetOrCreateDrawingProperties().Bold = true;

        Assert.AreEqual("rPr", run.Preserved.Single().LocalName);
        Assert.IsTrue(run.DrawingProperties!.Bold);
    }

    [TestMethod]
    [Requirement("SR-MTH-057")]
    public void StrictNamespaces_ReadTheRunAndItsWordContent()
    {
        string declarations = " xmlns:a14=\"" + A14 + "\" xmlns:m=\"" + MStrict + "\" xmlns:w=\"http://purl.oclc.org/ooxml/wordprocessingml/main\"";

        MathRun run = ReadNode<MathRun>("<m:r><m:rPr><m:sty m:val=\"b\"/></m:rPr><w:rPr><w:b/></w:rPr><m:t>z</m:t></m:r>", out RecordingDiagnosticsSink sink, declarations);

        sink.AssertNone();
        Assert.AreEqual("z", run.Text);
        Assert.AreEqual(MathStyle.Bold, run.Properties.Style);
        Assert.AreEqual("rPr", run.Preserved.Single().LocalName);
    }

    // ---- m:rPr ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void MathRunProperties_ReadEveryProperty()
    {
        MathRun run = ReadNode<MathRun>("<m:r><m:rPr><m:lit/><m:nor m:val=\"1\"/><m:scr m:val=\"fraktur\"/><m:sty m:val=\"i\"/><m:brk m:alnAt=\"2\"/><m:aln m:val=\"on\"/></m:rPr><m:t>x</m:t></m:r>");

        MathRunProperties properties = run.Properties;
        Assert.IsTrue(properties.Literal);
        Assert.IsTrue(properties.NormalText);
        Assert.AreEqual(MathScript.Fraktur, properties.Script);
        Assert.AreEqual(MathStyle.Italic, properties.Style);
        Assert.AreEqual(new MathBreak(2), properties.Break);
        Assert.IsTrue(properties.AlignmentPoint);
    }

    [TestMethod]
    public void MathRunProperties_Absent_DeclareNothing()
    {
        MathRun run = ReadNode<MathRun>("<m:r><m:t>x</m:t></m:r>");

        MathRunProperties properties = run.Properties;
        Assert.IsNull(properties.Literal);
        Assert.IsNull(properties.NormalText);
        Assert.IsNull(properties.Script);
        Assert.IsNull(properties.Style);
        Assert.IsNull(properties.Break);
        Assert.IsNull(properties.AlignmentPoint);
        Assert.AreEqual(MathScript.Roman, properties.EffectiveScript);
        Assert.IsFalse(properties.EffectiveLiteral || properties.EffectiveNormalText || properties.EffectiveAlignmentPoint);
        Assert.IsNull(run.DrawingProperties);
    }

    [TestMethod]
    [DataRow("roman", MathScript.Roman)]
    [DataRow("script", MathScript.Script)]
    [DataRow("fraktur", MathScript.Fraktur)]
    [DataRow("double-struck", MathScript.DoubleStruck)]
    [DataRow("sans-serif", MathScript.SansSerif)]
    [DataRow("monospace", MathScript.Monospace)]
    public void Script_ReadsEveryToken(string token, MathScript expected)
    {
        MathRun run = ReadNode<MathRun>("<m:r><m:rPr><m:scr m:val=\"" + token + "\"/></m:rPr><m:t>x</m:t></m:r>");

        Assert.AreEqual(expected, run.Properties.Script);
    }

    [TestMethod]
    [DataRow("p", MathStyle.Plain)]
    [DataRow("b", MathStyle.Bold)]
    [DataRow("i", MathStyle.Italic)]
    [DataRow("bi", MathStyle.BoldItalic)]
    public void Style_ReadsEveryToken(string token, MathStyle expected)
    {
        MathRun run = ReadNode<MathRun>("<m:r><m:rPr><m:sty m:val=\"" + token + "\"/></m:rPr><m:t>x</m:t></m:r>");

        Assert.AreEqual(expected, run.Properties.Style);
    }

    [TestMethod]
    public void Script_UnknownToken_IsKeptWithPS1907()
    {
        MathRun run = ReadNode<MathRun>("<m:r><m:rPr><m:scr m:val=\"gothic\"/></m:rPr><m:t>x</m:t></m:r>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.AreEqual(MathScript.Unknown, run.Properties.Script);
        Assert.AreEqual("gothic", run.Properties.ScriptToken);
        Assert.AreEqual(MathScript.Roman, run.Properties.EffectiveScript);
    }

    [TestMethod]
    [Requirement("SR-MTH-056")]
    public void Break_AlignmentOutsideTheRange_IsClampedWithPS1907()
    {
        MathRun run = ReadNode<MathRun>("<m:r><m:rPr><m:brk m:alnAt=\"1000\"/></m:rPr><m:t>x</m:t></m:r>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.AreEqual(new MathBreak(255), run.Properties.Break);
    }

    [TestMethod]
    public void DuplicatePropertyElements_FirstWins_WithPS1907()
    {
        MathRun run = ReadNode<MathRun>(
            "<m:r><m:rPr><m:sty m:val=\"b\"/><m:sty m:val=\"i\"/></m:rPr><m:rPr><m:lit/></m:rPr><a:rPr b=\"1\"/><a:rPr i=\"1\"/><w:rPr><w:b/></w:rPr><w:rPr><w:i/></w:rPr><m:t>x</m:t></m:r>",
            out RecordingDiagnosticsSink sink);

        // One report for each local name: m:sty, and rPr for the duplicates of m:rPr, a:rPr and w:rPr.
        sink.AssertCount("PS1907", 2);
        Assert.AreEqual(MathStyle.Bold, run.Properties.Style);
        Assert.IsNull(run.Properties.Literal);
        Assert.IsTrue(run.DrawingProperties!.Bold);
        Assert.IsNull(run.DrawingProperties.Italic);
        StringAssert.Contains(run.Preserved.Single().Text, "w:b");
    }

    // ---- m:t --------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Text_KeepsWhiteSpaceAndConcatenatesEveryT()
    {
        MathRun run = ReadNode<MathRun>("<m:r><m:t xml:space=\"preserve\"> a </m:t><m:t>  b\t</m:t><m:t/><m:t>c</m:t></m:r>");

        Assert.AreEqual(" a   b\tc", run.Text);
    }

    [TestMethod]
    public void Text_WithoutT_IsEmpty()
    {
        MathRun run = ReadNode<MathRun>("<m:r><m:rPr><m:sty m:val=\"p\"/></m:rPr></m:r>");

        Assert.AreEqual(string.Empty, run.Text);
    }

    [TestMethod]
    [DataRow("\U0001D465\U0001D466", DisplayName = "italic x y")]
    [DataRow("\U0001D400\U0001D7FF", DisplayName = "first and last of the block")]
    [DataRow("\u210E\u2102", DisplayName = "letterlike exceptions")]
    public void Text_MathematicalAlphanumerics_AreKeptVerbatim(string text)
    {
        MathRun run = ReadNode<MathRun>("<m:r><m:t>" + text + "</m:t></m:r>");

        Assert.AreEqual(text, run.Text);
    }

    [TestMethod]
    public void Text_LineBreakCharacters_BecomeSpacesWithPS1907()
    {
        MathRun run = ReadNode<MathRun>("<m:r><m:t>a&#xA;b&#xD;&#xA;c&#x2028;d</m:t></m:r>", out RecordingDiagnosticsSink sink);

        sink.AssertCodes("PS1907");
        Assert.AreEqual("a b c d", run.Text);
    }

    [TestMethod]
    public void Text_ElementInside_IsSkippedWithPS1907()
    {
        MathRun run = ReadNode<MathRun>("<m:r><m:t>a<x:b>no</x:b>c</m:t></m:r>", out RecordingDiagnosticsSink sink);

        Assert.AreEqual(1, sink.With("PS1907").Count);
        Assert.AreEqual("ac", run.Text);
    }

    [TestMethod]
    public void WordText_IsPartOfTheRunText()
    {
        MathRun run = ReadNode<MathRun>("<m:r><m:t>a</m:t><w:t>b</w:t></m:r>");

        Assert.AreEqual("ab", run.Text);
        Assert.IsEmpty(run.Preserved);
    }

    [TestMethod]
    [DataRow("<w:sym w:font=\"Symbol\" w:char=\"F061\"/>", "sym")]
    [DataRow("<w:tab/>", "tab")]
    [DataRow("<w:br/>", "br")]
    public void WordRunContent_IsKeptOnTheRun(string content, string name)
    {
        MathRun run = ReadNode<MathRun>("<m:r>" + content + "</m:r>");

        PreservedPayload kept = run.Preserved.Single();
        Assert.AreEqual(name, kept.LocalName);
        Assert.AreEqual(W, kept.NamespaceUri);
        Assert.AreEqual(PreservedAnchor.BeforeChild(2), kept.Anchor);
    }

    [TestMethod]
    [Requirement("FR-MTH-008")]
    public void Runs_AddNoLevelOfNesting()
    {
        MathArgument argument = new MathBar().Base;
        bool exceeded = true;
        OnElement(
            "<m:e><m:r><m:t>a</m:t></m:r><m:r><m:t>b</m:t></m:r></m:e>",
            state =>
            {
                for (int i = 0; i < 64; i++)
                {
                    Assert.IsTrue(state.TryEnterStructure());
                }

                MathReader.ReadArgument(state, argument);
                exceeded = state.Exceeded;
            },
            out RecordingDiagnosticsSink sink);

        sink.AssertNone();
        Assert.IsFalse(exceeded);
        Assert.HasCount(2, argument.Nodes);
    }

    // ---- ST_Char ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("\u2211", "\u2211", false, DisplayName = "one code point")]
    [DataRow("\U0001D6E4", "\U0001D6E4", false, DisplayName = "one code point outside the BMP")]
    [DataRow("", "", false, DisplayName = "empty: no character")]
    [DataRow("ab", "a", true, DisplayName = "two code points")]
    [DataRow("\U0001D6E4\u0302", "\U0001D6E4", true, DisplayName = "a surrogate pair and a combining mark")]
    public void Character_KeepsOneCodePoint(string value, string expected, bool reported)
    {
        string? read = null;
        bool declared = false;
        OnElement("<m:chr m:val=\"" + value + "\"/>", state => declared = MathValueReader.TryReadCharacter(state, out read), out RecordingDiagnosticsSink sink);

        Assert.IsTrue(declared);
        Assert.AreEqual(expected, read);
        sink.AssertCount("PS1907", reported ? 1 : 0);
    }

    [TestMethod]
    public void Character_WithoutValue_IsUndeclaredWithPS1907()
    {
        string? read = "unset";
        bool declared = true;
        OnElement("<m:chr/>", state => declared = MathValueReader.TryReadCharacter(state, out read), out RecordingDiagnosticsSink sink);

        Assert.IsFalse(declared);
        Assert.IsNull(read);
        sink.AssertCodes("PS1907");
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations.Latex;

/// <summary>
/// Tests of the run writer (T19.07.02, FR-MTH-053): mathematical alphanumeric characters, style switches, normal text with escapes and
/// symbols. Expected text follows chapter 19 section 6.4 and the Unicode code charts.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-053")]
[Requirement("FR-MTH-122")]
public sealed class LatexRunWriterTests
{
    private static string Write(string text, Action<MathRunProperties>? style = null)
    {
        var run = new MathRun(text);
        style?.Invoke(run.Properties);
        var zone = new MathZone();
        zone.Add(run);
        return MathConverter.ToLatex(zone);
    }

    [TestMethod]
    [DataRow("\U0001D465\u210E\U0001D6FC", @"xh\alpha")] // math italic x, Planck constant h, italic alpha
    [DataRow("\U0001D400\U0001D401", @"\mathbf{AB}")]
    [DataRow("\U0001D7CF", @"\mathbf{1}")]
    [DataRow("\U0001D468", @"\boldsymbol{A}")]
    [DataRow("\U0001D49C\u212C", @"\mathcal{AB}")]
    [DataRow("\U0001D504\u212D", @"\mathfrak{AC}")]
    [DataRow("\U0001D538\u2102\u211D", @"\mathbb{A}\mathbb{CR}")]
    [DataRow("\U0001D5A0", @"\mathsf{A}")]
    [DataRow("\U0001D670", @"\mathtt{A}")]
    [DataRow("\U0001D6C2", @"\mathbf{\alpha}")]
    public void AlphanumericCharacters_BecomeBaseLettersInFontCommands(string text, string expected)
    {
        // \mathbb{A} and the Letterlike C and R are one series: the font command covers every character of it.
        Assert.AreEqual(expected.Replace(@"\mathbb{A}\mathbb{CR}", @"\mathbb{ACR}", StringComparison.Ordinal), Write(text));
    }

    [TestMethod]
    public void StyleSwitches_BecomeFontCommands()
    {
        Assert.AreEqual(@"\mathrm{dx}", Write("dx", p => p.Style = MathStyle.Plain));
        Assert.AreEqual(@"\mathbf{v}", Write("v", p => p.Style = MathStyle.Bold));
        Assert.AreEqual(@"\mathit{ab}", Write("ab", p => p.Style = MathStyle.Italic));
        Assert.AreEqual(@"\boldsymbol{\beta}", Write("\u03B2", p => p.Style = MathStyle.BoldItalic));
        Assert.AreEqual(@"\mathfrak{g}", Write("g", p => p.Script = MathScript.Fraktur));
    }

    [TestMethod]
    public void NormalText_IsEscaped_AndKeepsItsSpaces()
    {
        Assert.AreEqual(
            @"\text{if { }\{a\}\_\%\$\&\#\textbackslash{}\textasciicircum{}\textasciitilde{}}",
            Write("if  {a}_%$&#\\^~", p => p.NormalText = true));
        Assert.AreEqual(@"\textbf{x}", Write("x", p => { p.NormalText = true; p.Style = MathStyle.Bold; }));
    }

    [TestMethod]
    public void NormalText_ReadsBackAsItWas()
    {
        const string Text = "a  b {}_%$&#\\^~ c\u00A0d";

        string latex = Write(Text, p => p.NormalText = true);
        var zone = (MathZone)MathConverter.ParseLatex(latex, false);

        Assert.AreEqual(Text, string.Concat(zone.Nodes.Cast<MathRun>().Select(run => run.Text)));
    }

    [TestMethod]
    public void SpecialCharactersOfMathMode_AreEscaped()
    {
        Assert.AreEqual(@"\{\}\#\$\%\&\_\backslash", Write("{}#$%&_\\"));
    }

    [TestMethod]
    public void Spaces_AreSpacingCommands_AndAControlWordIsSeparatedFromLetters()
    {
        Assert.AreEqual(@"a\ b~\alpha x\quad y", Write("a b\u00A0\u03B1x\u2003y"));
    }
}

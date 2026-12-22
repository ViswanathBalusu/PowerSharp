// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;

namespace PowerSharp.Export.Web.Tests.Markdown;

[TestClass]
public sealed class MarkdownMathWriterTests
{
    [TestMethod]
    [DataRow(MathSyntax.Dollar, false, "$x^2$")]
    [DataRow(MathSyntax.Dollar, true, "$$x^2$$")]
    [DataRow(MathSyntax.DoubleDollar, false, "$$x^2$$")]
    [DataRow(MathSyntax.BackslashParen, false, "\\(x^2\\)")]
    [DataRow(MathSyntax.BackslashParen, true, "\\[x^2\\]")]
    [DataRow(MathSyntax.DollarBacktick, false, "$`x^2`$")]
    [DataRow(MathSyntax.DollarBacktick, true, "```math\nx^2\n```")]
    public void Formulas_UseTheSyntax(MathSyntax syntax, bool isDisplay, string expected)
    {
        Assert.AreEqual(expected, MarkdownMathWriter.Write(MathItem.FromLatex("x^{2}"), syntax, isDisplay).Replace("{2}", "2", StringComparison.Ordinal));
    }

    [TestMethod]
    public void WithoutMath_TheFormulaIsLinearTextInACodeSpan()
    {
        Assert.AreEqual("`x^2`", MarkdownMathWriter.Write(MathItem.FromLatex("x^2"), MathSyntax.None, isDisplay: false));
    }

    [TestMethod]
    [DataRow(MarkdownFlavor.Default, "<img src=\"a.png\" alt=\"A\" width=\"96\" height=\"48\">\n")]
    [DataRow(MarkdownFlavor.Pandoc, "![A](a.png){width=96px height=48px}\n")]
    [DataRow(MarkdownFlavor.Kramdown, "![A](a.png){: width=\"96\" height=\"48\"}\n")]
    [DataRow(MarkdownFlavor.Trello, "![A](a.png)\n")]
    public void PictureSizes_UseTheSyntax_OrAreLeftOut(MarkdownFlavor flavor, string expected)
    {
        var writer = new MarkdownWriter(MarkdownFlavors.Get(flavor));

        new MarkdownBlockWriter(writer, MarkdownFlavors.Get(flavor)).WritePicture(new MarkdownPicture("A", "a.png") { Width = 96, Height = 48 });

        Assert.AreEqual(expected, writer.ToText());
    }
}

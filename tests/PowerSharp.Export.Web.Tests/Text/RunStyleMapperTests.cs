// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Web.Tests.Text;

[TestClass]
public sealed class RunStyleMapperTests
{
    private static readonly TextToHtmlOptions s_declared = new() { Inheritance = TextInheritanceScope.ParagraphOnly };

    private static (Presentation Deck, TextBody Text) Create(string content)
    {
        Presentation deck = HtmlDeck.Create([[content]]);
        return (deck, HtmlDeck.Shape(deck, 0, 0).TextBody!);
    }

    [TestMethod]
    public void DeclaredRun_HasOneSpan_WithOnlyWhatItDeclares()
    {
        (Presentation deck, TextBody text) = Create("A");
        using (deck)
        {
            RunProperties run = text.Paragraphs[0].Runs.First().Properties;
            run.Bold = true;
            run.Italic = true;

            Assert.AreEqual("<p><span style=\"font-family:&quot;Synth&quot;,sans-serif;font-weight:700;font-style:italic\">A</span></p>\n", text.ToHtml(s_declared));
        }
    }

    [TestMethod]
    public void RunProperties_BecomeCss()
    {
        (Presentation deck, TextBody text) = Create("A");
        using (deck)
        {
            RunProperties run = text.Paragraphs[0].Runs.First().Properties;
            run.Underline = TextUnderline.WavyHeavy;
            run.Strike = TextStrike.Double;
            run.Caps = TextCaps.Small;
            run.Baseline = Primitives.Ratio.FromPercent(30);
            run.Spacing = Primitives.Length.FromPoints(2);
            run.Size = Primitives.Length.FromPoints(12.5);
            run.Language = "de-DE";

            string html = text.ToHtml(s_declared);

            Assert.Contains("lang=\"de-DE\"", html);
            Assert.Contains("font-size:12.5pt;text-decoration-line:underline;text-decoration-style:wavy;text-decoration-thickness:0.15em;font-variant-caps:small-caps;letter-spacing:2pt\"", html);
            Assert.Contains("<span style=\"text-decoration-line:line-through;text-decoration-style:double;vertical-align:super;font-size:65%\">A</span></span>", html);
        }
    }

    [TestMethod]
    public void Scopes_SeparateWhatIsDeclaredFromWhatIsInherited()
    {
        (Presentation deck, TextBody text) = Create("A");
        using (deck)
        {
            text.ListStyle.GetOrCreateLevel(0).Alignment = TextAlignment.Center;

            Assert.Contains("text-align:center", text.ToHtml(new TextToHtmlOptions { Inheritance = TextInheritanceScope.TextBody }));
            Assert.DoesNotContain("text-align", text.ToHtml(s_declared));
            string all = text.ToHtml();
            Assert.Contains("text-align:center", all);
            Assert.Contains("font-size:18pt", all);
            Assert.DoesNotContain("font-size", text.ToHtml(s_declared));
        }
    }

    [TestMethod]
    [DataRow(TextInheritanceScope.All, "font-size:18pt", "font-weight:700", "text-transform:uppercase")]
    [DataRow(TextInheritanceScope.TextBody, "font-weight:700", "text-transform:uppercase", "")]
    [DataRow(TextInheritanceScope.ParagraphOnly, "text-transform:uppercase", "", "")]
    public void EachScope_ReadsItsOwnLevels(TextInheritanceScope scope, string first, string second, string third)
    {
        (Presentation deck, TextBody text) = Create("A");
        using (deck)
        {
            text.ListStyle.GetOrCreateLevel(0).DefaultRunProperties.Bold = true;
            text.Paragraphs[0].Runs.First().Properties.Caps = TextCaps.All;

            string html = text.ToHtml(new TextToHtmlOptions { Inheritance = scope });

            Assert.Contains(first, html);
            Assert.Contains(second, html);
            Assert.Contains(third, html);
            Assert.AreEqual(scope != TextInheritanceScope.ParagraphOnly, html.Contains("font-weight:700", StringComparison.Ordinal));
        }
    }

    [TestMethod]
    [DataRow(TextUnderline.Single, "solid")]
    [DataRow(TextUnderline.Words, "solid")]
    [DataRow(TextUnderline.Double, "double")]
    [DataRow(TextUnderline.Dotted, "dotted")]
    [DataRow(TextUnderline.DashLong, "dashed")]
    [DataRow(TextUnderline.DotDotDash, "dashed")]
    [DataRow(TextUnderline.Wavy, "wavy")]
    public void EachUnderline_HasItsStyle(TextUnderline underline, string style)
    {
        (Presentation deck, TextBody text) = Create("A");
        using (deck)
        {
            text.Paragraphs[0].Runs.First().Properties.Underline = underline;

            Assert.Contains("text-decoration-line:underline;text-decoration-style:" + style + "\"", text.ToHtml(s_declared));
        }
    }

    [TestMethod]
    public void Colors_AreOfTheFill_AndOfTheHighlight()
    {
        (Presentation deck, TextBody text) = Create("A");
        using (deck)
        {
            RunProperties run = text.Paragraphs[0].Runs.First().Properties;
            run.Fill = new Formatting.SolidFill(Primitives.Colors.ColorSpec.FromSrgb(0x12, 0x34, 0x56));
            run.Highlight = Primitives.Colors.ColorSpec.FromSrgb(0xFF, 0xFF, 0x00);
            run.Baseline = Primitives.Ratio.FromPercent(-25);

            string html = text.ToHtml(s_declared);

            Assert.Contains("color:#123456;background-color:#ffff00\"><span style=\"vertical-align:sub;font-size:65%\">A</span></span>", html);
        }
    }
}

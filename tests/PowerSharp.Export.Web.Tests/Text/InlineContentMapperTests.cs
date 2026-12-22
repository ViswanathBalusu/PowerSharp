// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Web.Tests.Text;

[TestClass]
public sealed class InlineContentMapperTests
{
    private static readonly TextToHtmlOptions s_declared = new() { Inheritance = TextInheritanceScope.ParagraphOnly };

    private static (Presentation Deck, TextBody Text) Create(string content)
    {
        Presentation deck = HtmlDeck.Create([[content]]);
        return (deck, HtmlDeck.Shape(deck, 0, 0).TextBody!);
    }

    [TestMethod]
    public void LinksBreaksTabsAndEmptyParagraphs()
    {
        (Presentation deck, TextBody text) = Create("A\tB");
        using (deck)
        {
            Run run = text.Paragraphs[0].Runs.First();
            run.Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.org/?a=1&b=2");
            _ = text.AddParagraph(string.Empty);

            string html = text.ToHtml(s_declared);

            Assert.StartsWith("<p><a href=\"https://example.org/?a=1&amp;b=2\"", html);
            Assert.Contains("A<span style=\"white-space:pre\">\t</span>B</span></a></p>", html);
            Assert.EndsWith("<p><br></p>\n", html);
        }
    }

    [TestMethod]
    public void ADangerousLink_IsNotWritten_AndTextIsEscaped()
    {
        (Presentation deck, TextBody text) = Create("<script>\"&");
        using (deck)
        {
            text.Paragraphs[0].Runs.First().Properties.ClickHyperlink = Hyperlink.ToUrl("javascript:alert(1)", allowUnsafeScheme: true);

            string html = text.ToHtml(s_declared);

            Assert.DoesNotContain("<a", html);
            Assert.DoesNotContain("<script", html);
            Assert.DoesNotContain("javascript", html);
            Assert.Contains("&lt;script&gt;", html);
        }
    }

    [TestMethod]
    public void Formulas_AreMathML_OrLinearText()
    {
        (Presentation deck, TextBody text) = Create("A");
        using (deck)
        {
            text.Paragraphs[0].InsertMath(1, Equations.MathItem.FromLatex("x^2"));

            Assert.Contains("<msup><mi>x</mi><mn>2</mn></msup>", text.ToHtml());
            string linear = text.ToHtml(new TextToHtmlOptions { MathAsMathML = false });
            Assert.DoesNotContain("<math", linear);
            Assert.Contains("x^2", linear);
        }
    }

    [TestMethod]
    public void ARange_IsOnlyItsParagraphs_AndAWrongRangeThrows()
    {
        (Presentation deck, TextBody text) = Create("A");
        using (deck)
        {
            _ = text.AddParagraph("B");
            _ = text.AddParagraph("C");

            string html = text.ToHtml(1, 1, s_declared);

            Assert.Contains(">B</span>", html);
            Assert.DoesNotContain(">A</span>", html);
            Assert.DoesNotContain(">C</span>", html);
            Assert.AreEqual(string.Empty, text.ToHtml(3, 0));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => text.ToHtml(-1, 1));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => text.ToHtml(2, 2));
            _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => text.ToHtml(4, 0));
        }
    }
}

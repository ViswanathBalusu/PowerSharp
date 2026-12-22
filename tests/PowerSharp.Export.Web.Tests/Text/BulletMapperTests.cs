// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Web.Tests.Text;

[TestClass]
public sealed class BulletMapperTests
{
    private static readonly TextToHtmlOptions s_declared = new() { Inheritance = TextInheritanceScope.ParagraphOnly };

    private static (Presentation Deck, TextBody Text) Create(string content)
    {
        Presentation deck = HtmlDeck.Create([[content]]);
        return (deck, HtmlDeck.Shape(deck, 0, 0).TextBody!);
    }

    [TestMethod]
    public void Bullets_AreListsWithTheirCounters()
    {
        (Presentation deck, TextBody text) = Create("A");
        using (deck)
        {
            text.Paragraphs[0].Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.RomanUcPeriod, 3);
            text.AddParagraph("B").Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.RomanUcPeriod, 3);
            text.AddParagraph("C").Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicParenR);
            text.AddParagraph("D").Properties.Bullet = new Bullet.Character("\u00BB");
            text.AddParagraph("F").Properties.Bullet = new Bullet.None();

            string html = text.ToHtml(s_declared);

            Assert.Contains("<ol start=\"3\" type=\"I\">\n<li><span", html);
            Assert.Contains("<li style=\"list-style-type:none\"><span aria-hidden=\"true\">1) </span><span", html);
            Assert.Contains("<li style=\"list-style-type:&quot;\\bb \\20 &quot;\"><span", html);
            Assert.Contains("</ul>\n<p><span", html);
        }
    }

    [TestMethod]
    public void ParagraphProperties_BecomeCss()
    {
        (Presentation deck, TextBody text) = Create("A");
        using (deck)
        {
            ParagraphProperties paragraph = text.Paragraphs[0].Properties;
            paragraph.Alignment = TextAlignment.Right;
            paragraph.RightToLeft = true;
            paragraph.MarginLeft = Primitives.Length.FromPoints(18);
            paragraph.Indent = Primitives.Length.FromPoints(-9);

            Assert.StartsWith("<p dir=\"rtl\" style=\"text-align:right;margin-right:18pt;text-indent:-9pt\">", text.ToHtml(s_declared));
        }
    }

    [TestMethod]
    public void EveryAutoNumberScheme_IsAnOrderedList_WithACounterOrItsOwnLabel()
    {
        (Presentation deck, TextBody text) = Create("A");
        using (deck)
        {
            foreach (AutoNumberScheme scheme in Enum.GetValues<AutoNumberScheme>().Where(static value => value != AutoNumberScheme.Unknown))
            {
                text.Paragraphs[0].Properties.Bullet = new Bullet.AutoNumber(scheme);

                string html = text.ToHtml(s_declared);

                bool isCounter = scheme is AutoNumberScheme.ArabicPeriod or AutoNumberScheme.AlphaLcPeriod or AutoNumberScheme.AlphaUcPeriod
                    or AutoNumberScheme.RomanLcPeriod or AutoNumberScheme.RomanUcPeriod;
                Assert.StartsWith("<ol", html, scheme.ToString());
                Assert.AreEqual(!isCounter, html.Contains("<span aria-hidden=\"true\">", StringComparison.Ordinal), scheme.ToString());
                Assert.AreEqual(!isCounter, html.Contains("list-style-type:none", StringComparison.Ordinal), scheme.ToString());
            }
        }
    }

    [TestMethod]
    public void AColoredBullet_IsASpanOfItsOwn()
    {
        (Presentation deck, TextBody text) = Create("A");
        using (deck)
        {
            text.Paragraphs[0].Properties.Bullet = new Bullet.Character("-");
            text.Paragraphs[0].Properties.BulletColor = new BulletColor.Explicit(Primitives.Colors.ColorSpec.FromSrgb(255, 0, 0));
            text.Paragraphs[0].Properties.BulletSize = new BulletSize.Percent(Primitives.Ratio.FromPercent(80));

            string html = text.ToHtml(s_declared);

            Assert.Contains("<li style=\"list-style-type:none\"><span aria-hidden=\"true\" style=\"color:#ff0000;font-size:80%\">- </span>", html);
        }
    }

    [TestMethod]
    public void APictureBullet_GoesThroughTheResourcePolicy()
    {
        (Presentation deck, TextBody text) = Create("A");
        using (deck)
        {
            PowerSharp.Pictures.PresentationImage picture = deck.Images.Add(HtmlDeck.Png(4, 4));
            text.Paragraphs[0].Properties.Bullet = new Bullet.Picture(picture.Reference);

            Assert.Contains("<span aria-hidden=\"true\"><img alt=\"\" src=\"data:image/png;base64,", text.ToHtml(s_declared));
            string ignored = text.ToHtml(s_declared with { ResourcePolicy = static _ => new HtmlResourceDecision(HtmlResourceDecisionKind.Ignore) });
            Assert.DoesNotContain("<img", ignored);
        }
    }
}

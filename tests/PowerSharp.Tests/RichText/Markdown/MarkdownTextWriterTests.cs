// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.RichText.EditFixture;

namespace PowerSharp.Tests.RichText.Markdown;

/// <summary>Writing Markdown (T11.12.03, spec 11 section 6.6.5, FR-TXT-252).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-252")]
public sealed class MarkdownTextWriterTests
{
    [TestMethod]
    [DataRow("a * b _c_ [d](e) `f` ~~g~~ <h> &amp; | \\", "a \\* b \\_c\\_ \\[d\\](e) \\`f\\` \\~\\~g\\~\\~ \\<h> \\&amp; \\| \\\\")]
    [DataRow("# not a heading", "\\# not a heading")]
    [DataRow("1. not a list", "1\\. not a list")]
    [DataRow("- not a list", "\\- not a list")]
    [DataRow("  two ", "&#32;&#32;two&#32;")]
    public void PlainText_IsEscaped(string text, string markdown)
    {
        using Presentation deck = LoadDeck(P(R("x")));
        TextBody body = BodyOf(deck);
        body.SetText(text);

        Assert.AreEqual(markdown, body.ToMarkdown());
        body.SetMarkdown(body.ToMarkdown());
        Assert.AreEqual(text, AgentText.GetText(body));
    }

    [TestMethod]
    public void Styles_Lists_LinksAndBreaks_HaveAStableForm()
    {
        const string Markdown = "Intro **bold** _it_ ~~st~~ `co*de` [a \\[link\\]](https://example.com/x_\\(1\\) \"T\")\n\n"
            + "- one\\\ncont\n  - two\n  1. n1\n  2. n2\n- **three**\n\n[]()\n\n3. three\n4. four\n\nlast **bo_**_th_";
        using Presentation deck = LoadDeck(P(R("x")));
        TextBody body = BodyOf(deck);
        body.SetMarkdown(Markdown);

        string written = body.ToMarkdown();

        Assert.AreEqual(
            "Intro **bold** _it_ ~~st~~ `co*de` [a \\[link\\]](https://example.com/x_\\(1\\) \"T\")\n\n"
            + "- one\\\n  cont\n  - two\n  1. n1\n  2. n2\n- **three**\n\n[]()\n\n3. three\n4. four\n\nlast **bo\\_**_th_",
            written);
    }

    [TestMethod]
    [DataRow("**bold **then", "bold ", "then")]
    [DataRow("a**(b)**c", "a", "(b)")]
    [DataRow("x_ y_z", "x", " y")]
    public void DelimitersAroundSpacesAndPunctuation_AreRecognizedAgain(string _, string first, string second)
    {
        foreach (string attributes in new[] { "b=\"1\"", "i=\"1\"", "strike=\"sngStrike\"" })
        {
            string[] texts = [first, second, "tail"];
            for (int styled = 0; styled < 2; styled++)
            {
                using Presentation deck = LoadDeck(P(R(texts[0], styled == 0 ? attributes : ""), R(texts[1], styled == 1 ? attributes : ""), R(texts[2])));
                TextBody body = BodyOf(deck);
                string before = Signature(body);
                string markdown = body.ToMarkdown();

                body.SetMarkdown(markdown);

                Assert.AreEqual(before, Signature(body), markdown);
            }
        }
    }

    [TestMethod]
    public void GeneratedBodies_RoundTrip()
    {
        const string Alphabet = "ab1 .-*_`~[]()<>&#!|\\\"=+\t";
        var random = new Random(20261222);
        using Presentation deck = LoadDeck(P(R("x")));
        TextBody body = BodyOf(deck);
        for (int round = 0; round < 600; round++)
        {
            body.SetText(string.Empty, TextSetMode.ClearFormatting);
            Paragraph paragraph = body.Paragraphs[0];
            int runs = random.Next(1, 5);
            for (int r = 0; r < runs; r++)
            {
                string text = new([.. Enumerable.Range(0, random.Next(1, 6)).Select(_ => Alphabet[random.Next(Alphabet.Length)])]);
                _ = paragraph.AppendRun(text, new RunProperties
                {
                    Bold = random.Next(3) == 0 ? true : null,
                    Italic = random.Next(3) == 0 ? true : null,
                    Strike = random.Next(5) == 0 ? TextStrike.Single : null,
                    Latin = random.Next(6) == 0 ? new TextFont("Consolas") : null,
                });
                if (random.Next(8) == 0)
                {
                    _ = paragraph.AppendLineBreak();
                }
            }

            string before = Signature(body);
            string markdown = body.ToMarkdown();

            body.SetText("x", TextSetMode.ClearFormatting);
            body.SetMarkdown(markdown);

            Assert.AreEqual(before, Signature(body), "round " + round + ": " + markdown);
        }
    }

    [TestMethod]
    public void AnEmptyBody_IsEmpty_AndReadingChangesNothing()
    {
        using Presentation deck = LoadDeck(P());
        long version = deck.Version;

        Assert.AreEqual(string.Empty, BodyOf(deck).ToMarkdown());
        Assert.AreEqual(version, deck.Version);
    }

    // Each character with what Markdown can say about it; white space and breaks have no visible emphasis.
    private static string Signature(TextBody body)
    {
        var result = new System.Text.StringBuilder();
        foreach (InlineItem item in body.Paragraphs.SelectMany(static p => p.Items))
        {
            if (item is Run run)
            {
                RunProperties p = run.Properties;
                foreach (char c in run.Text)
                {
                    result.Append(c).Append(p.Bold == true ? 'b' : '.').Append(p.Italic == true ? 'i' : '.')
                        .Append(p.Strike == TextStrike.Single ? 's' : '.').Append(p.Latin?.Typeface == "Consolas" ? 'c' : '.');
                }
            }
            else
            {
                result.Append("<br>");
            }
        }

        return result.ToString();
    }
}

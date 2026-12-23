// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.RichText.EditFixture;

namespace PowerSharp.Tests.RichText.Markdown;

/// <summary>
/// Round trips of generated bodies through <c>ToMarkdown</c> and <c>SetMarkdown</c> (T11.12.04, spec 11 FR-TXT-252). The generated bodies are those Markdown can
/// express: a level above 0 belongs to a list item that is at most one level below the item before it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-252")]
[Requirement("TR-TXT-008")]
public sealed class MarkdownRoundTripTests
{
    private const int Bodies = 1000;
    private const int Seed = 20261222;

    private static readonly string[] s_pieces =
    [
        "a", "B", "word", " ", "  ", "1", "9", ".", ")", "-", "+", "*", "**", "_", "__", "~", "~~", "`", "``", "[", "]", "(", ")", "<", ">", "#", "&amp;", "&", "|", "\\", "!", "\"", "'",
        ":", "=", "{", "}", "$", "é", "ß", "中", "مرحبا", "\U0001F600", "http://x.y", "a@b.c",
    ];

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void GeneratedBodies_KeepTextLevelsBulletsAndFormatting()
    {
        var random = new Random(Seed);
        var failures = new List<string>();
        for (int body = 0; body < Bodies && failures.Count < 10; body++)
        {
            string xml = Generate(random);
            TextBody original = Read(xml);
            for (int paragraph = 0; paragraph < original.Paragraphs.Count; paragraph++)
            {
                foreach (Run run in original.Paragraphs[paragraph].Items.OfType<Run>())
                {
                    if (random.Next(8) == 0)
                    {
                        run.Properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com/" + random.Next(3).ToString(CultureInfo.InvariantCulture) + "_(a)");
                    }
                }
            }

            string markdown = original.ToMarkdown();
            TextBody copy = Read(P(R("x")));
            copy.SetMarkdown(markdown);

            string expected = Describe(original);
            string actual = Describe(copy);
            if (expected != actual || markdown != copy.ToMarkdown())
            {
                failures.Add(string.Create(CultureInfo.InvariantCulture, $"body {body}: {xml}\nmarkdown: {markdown}\nexpected: {expected}\nactual:   {actual}\nagain:    {copy.ToMarkdown()}"));
            }
        }

        Assert.AreEqual(string.Empty, string.Join("\n\n", failures));
    }

    private static string Generate(Random random)
    {
        var xml = new StringBuilder();
        int depth = -1;
        int paragraphs = random.Next(1, 6);
        for (int i = 0; i < paragraphs; i++)
        {
            int kind = random.Next(3);
            string properties = "<a:buNone/>";
            int level = 0;
            if (kind == 0)
            {
                depth = -1;
            }
            else
            {
                level = random.Next(0, Math.Min(depth + 2, 9));
                depth = level;
                properties = kind == 1 ? "<a:buChar char=\"-\"/>" : "<a:buAutoNum type=\"arabicPeriod\"/>";
            }

            var content = new List<string> { string.Create(CultureInfo.InvariantCulture, $"<a:pPr lvl=\"{level}\">{properties}</a:pPr>") };
            int items = random.Next(0, 5);
            for (int item = 0; item < items; item++)
            {
                if (item > 0 && random.Next(8) == 0)
                {
                    content.Add("<a:br/>");
                    continue;
                }

                var text = new StringBuilder();
                for (int piece = random.Next(1, 6); piece > 0; piece--)
                {
                    text.Append(s_pieces[random.Next(s_pieces.Length)]);
                }

                string attributes = (random.Next(4) == 0 ? " b=\"1\"" : string.Empty) + (random.Next(4) == 0 ? " i=\"1\"" : string.Empty)
                    + (random.Next(6) == 0 ? " strike=\"sngStrike\"" : string.Empty);
                string font = random.Next(8) == 0 ? "<a:latin typeface=\"Consolas\"/>" : string.Empty;
                string escaped = text.ToString().Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
                content.Add("<a:r><a:rPr" + attributes + ">" + font + "</a:rPr><a:t>" + escaped + "</a:t></a:r>");
            }

            xml.Append("<a:p>").AppendJoin(string.Empty, content).Append("</a:p>");
        }

        return xml.ToString();
    }

    // The text with the level and the kind of bullet of every paragraph, and the styles and link of every run of equally formatted characters.
    private static string Describe(TextBody body)
    {
        var description = new StringBuilder();
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            description.Append(CultureInfo.InvariantCulture, $"[{paragraph.Level} {paragraph.GetEffectiveBullet().Kind}]");
            string? previous = null;
            foreach (InlineItem item in paragraph.Items)
            {
                if (item is LineBreak)
                {
                    description.Append("<br>");
                    previous = null;
                    continue;
                }

                var run = (Run)item;
                string style = (run.Properties.Bold == true ? "b" : string.Empty) + (run.Properties.Italic == true ? "i" : string.Empty)
                    + (run.Properties.Strike is TextStrike.Single or TextStrike.Double ? "s" : string.Empty)
                    + (run.Properties.Latin?.Typeface == "Consolas" ? "c" : string.Empty) + run.Properties.ClickHyperlink?.Url;
                if (run.Text.Length > 0 && style != previous)
                {
                    description.Append('{').Append(style).Append('}');
                    previous = style;
                }

                description.Append(run.Text);
            }
        }

        return description.ToString();
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.Linq;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Builder;

/// <summary>The Markdown subset of outlines (T38.08.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-180")]
public sealed class MarkdownSubsetTests
{
    [TestMethod]
    [DataRow("plain", "plain")]
    [DataRow("a **b** c", "a |B:b| c")]
    [DataRow("__b__ and _i_ and *i*", "B:b| and |I:i| and |I:i")]
    [DataRow("***both***", "BI:both")]
    [DataRow("**a *b* c**", "B:a |BI:b|B: c")]
    [DataRow("**a *b***", "B:a |BI:b")]
    [DataRow("use `x*y*z`", "use |C:x*y*z")]
    [DataRow("``a`b``", "C:a`b")]
    [DataRow("[site](https://example.com/a) now", "U(https://example.com/a):site| now")]
    [DataRow("[**b**](mailto:a@example.com)", "BU(mailto:a@example.com):b")]
    public void Marks_BecomeRuns(string text, string expected)
    {
        Assert.AreEqual(expected, Show(text));
    }

    [TestMethod]
    [DataRow("2 * 3 * 4")]
    [DataRow("snake_case_name")]
    [DataRow("**open")]
    [DataRow("a ` b")]
    [DataRow("# Heading")]
    [DataRow("> quote")]
    [DataRow("| a | b |")]
    [DataRow("<b>x</b>")]
    [DataRow("![alt](https://example.com/p.png)")]
    [DataRow("[x](javascript:alert)")]
    [DataRow("[x](file:///c:/a)")]
    [DataRow("[x](relative)")]
    [DataRow("[x] (https://example.com)")]
    [DataRow("a\\b")]
    [DataRow("****")]
    public void OtherSyntax_StaysAsItIs(string text)
    {
        Assert.AreEqual(text, Show(text));
    }

    [TestMethod]
    public void Blocks_BecomeParagraphsAndLevels()
    {
        const string Text = "First\nline\n\nSecond\n- a\n  - b\n    more\n  - c\n- d\n\n3. x\n4) y\n\t- z\n\nLast";
        string[] expected =
        [
            "Paragraph 0 First line", "Paragraph 0 Second\n".Trim(), "Bullet 0 a", "Bullet 1 b more", "Bullet 1 c", "Bullet 0 d", "Number3 0 x", "Number4 0 y", "Bullet 1 z", "Paragraph 0 Last",
        ];
        CollectionAssert.AreEqual(expected, MarkdownSubset.Read(Text).Select(static p => $"{p.Kind}{(p.Kind == MarkdownKind.Number ? p.Number : string.Empty)} {p.Level} {p.Text}").ToArray());
    }

    [TestMethod]
    public void Levels_StopAtTheDeepestOneOfASlide()
    {
        string text = string.Join('\n', Enumerable.Range(0, 12).Select(static i => new string(' ', i * 2) + "- x"));
        Assert.AreEqual(8, MarkdownSubset.Read(text).Max(static p => p.Level));
    }

    [TestMethod]
    [DataRow("-")]
    [DataRow("-x")]
    [DataRow("1.")]
    [DataRow("1.5 million")]
    [DataRow("2025 was good")]
    [DataRow("12345. x")]
    public void LinesThatOnlyLookLikeItems_AreText(string text)
    {
        MarkdownParagraph paragraph = MarkdownSubset.Read(text).Single();
        Assert.AreEqual(MarkdownKind.Paragraph, paragraph.Kind);
        Assert.AreEqual(text, paragraph.Text);
    }

    [TestMethod]
    public void CharactersThatXmlForbids_AreLeftOut()
    {
        Assert.AreEqual("ab\uFFFDc", MarkdownSubset.Read("a\u0001b\uD800c\uFFFF").Single().Text);
        Assert.AreEqual("\U0001F600", MarkdownSubset.Read("\U0001F600").Single().Text);
    }

    [TestMethod]
    public void Cut_KeepsTheFormattingOfBothParts()
    {
        (MarkdownParagraph head, MarkdownParagraph tail) = MarkdownSubset.Read("one **two three** four").Single().Cut(7);
        Assert.AreEqual("one |B:two", Show(head));
        Assert.AreEqual("B:three| four", Show(tail));
    }

    [TestMethod]
    [Timeout(10_000, CooperativeCancellation = true)]
    [DataRow("*a ")]
    [DataRow("[")]
    [DataRow("`a``")]
    [DataRow("**a _b ")]
    [DataRow("[a](")]
    [DataRow("- ")]
    public void HostileText_IsReadInTime(string part)
    {
        string text = string.Concat(Enumerable.Repeat(part, 50_000));
        long start = Stopwatch.GetTimestamp();
        Assert.AreEqual(1, MarkdownSubset.Read(text).Count);
        Assert.IsLessThan(8.0, Stopwatch.GetElapsedTime(start).TotalSeconds);
    }

    [TestMethod]
    public void Link_WithTheLongestAddress_IsALink_AndOneCharacterMoreIsText()
    {
        string longest = "http://a/" + new string('b', MarkdownSubset.MaxAddressLength - 9);

        Assert.AreEqual(longest, MarkdownSubset.Read($"[x]({longest})").Single().Spans.Single().Url);
        MarkdownSpan text = MarkdownSubset.Read($"[x]({longest}b)").Single().Spans.Single();
        Assert.IsNull(text.Url);
        Assert.AreEqual($"[x]({longest}b)", text.Text);
    }

    [TestMethod]
    [Timeout(10_000, CooperativeCancellation = true)]
    [DataRow("[a](", "")]
    [DataRow("[a](", ")")]
    [DataRow("[a](http://a/", ")")]
    public void ManyOpenLinks_TakeTimeInProportionToTheText(string part, string end)
    {
        // Eight times the text: 8 times the work when each link looks at a bounded part of what follows, 64 times when it looks at all of it.
        string small = string.Concat(Enumerable.Repeat(part, 4_000)) + end;
        string large = string.Concat(Enumerable.Repeat(part, 32_000)) + end;
        _ = Best(small);

        double growth = double.MaxValue;
        for (int round = 0; round < 5 && growth >= 24; round++)
        {
            growth = Math.Min(growth, Best(large) / Best(small));
        }

        Assert.IsLessThan(24.0, growth);

        static double Best(string text)
        {
            double best = double.MaxValue;
            for (int run = 0; run < 3; run++)
            {
                long start = Stopwatch.GetTimestamp();
                Assert.AreEqual(1, MarkdownSubset.Read(text).Count);
                best = Math.Min(best, Stopwatch.GetElapsedTime(start).TotalMilliseconds);
            }

            return best;
        }
    }

    private static string Show(string text)
    {
        return Show(MarkdownSubset.Read(text).Single());
    }

    private static string Show(MarkdownParagraph paragraph)
    {
        return string.Join('|', paragraph.Spans.Select(static span =>
        {
            string marks = (span.Bold ? "B" : string.Empty) + (span.Italic ? "I" : string.Empty) + (span.Code ? "C" : string.Empty) + (span.Url is { } url ? "U(" + url + ")" : string.Empty);
            return marks.Length > 0 ? marks + ":" + span.Text : span.Text;
        }));
    }
}

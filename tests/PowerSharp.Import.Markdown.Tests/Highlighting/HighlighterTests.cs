// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Import.Markdown.Highlighting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Import.Markdown.Tests.Highlighting;

/// <summary>Tests of the colors of fenced code (T40.11.07, FR-ENH-063).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-063")]
public sealed class HighlighterTests
{
    // Tokens are written as K, S, C or N with their text.
    [TestMethod]
    [DataRow("csharp", "public int X => 0x1F + 1_000L; // one", "K:public K:int N:0x1F N:1_000L C:// one")]
    [DataRow("cs", "var s = $\"a{b}\\\"c\" + @\"d\"\"e\\\" + 'f';", "K:var S:$\"a{b}\\\"c\" S:@\"d\"\"e\\\" S:'f'")]
    [DataRow("c#", "x = \"\"\"a \"b\" c\"\"\"; /* d */ y.class", "S:\"\"\"a \"b\" c\"\"\" C:/* d */")]
    [DataRow("cs", "#region A\nreturn 1.5e-3;", "K:#region K:return N:1.5e-3")]
    [DataRow("json", "{ \"a\": [true, null, -12.5, \"b\\\"c\"] }", "S:\"a\" K:true K:null N:12.5 S:\"b\\\"c\"")]
    [DataRow("xml", "<?xml version=\"1.0\"?><a:b c='1'>if 2</a:b><!-- x -->", "K:xml S:\"1.0\" K:a:b S:'1' K:a:b C:<!-- x -->")]
    [DataRow("xml", "a < b <![CDATA[<c>]]><d/>", "K:d")]
    [DataRow("python", "def f(x): # note\n    return f'{x}' + r\"\\d\"", "K:def C:# note K:return S:f'{x}' S:r\"\\d\"")]
    [DataRow("py", "'''a\nb''' if x_1 else 2j", "S:'''a\nb''' K:if K:else N:2j")]
    [DataRow("javascript", "const a = `b\n${c}` / 2; // d", "K:const S:`b\n${c}` N:2 C:// d")]
    [DataRow("js", "if (/[\"/]+/g.test(s)) return x / y / z;", "K:if S:/[\"/]+/g K:return")]
    [DataRow("shell", "if [ $# -gt 0 ]; then echo \"$1\" 'a\\' # b\nfi", "K:if N:0 K:then S:\"$1\" S:'a\\' C:# b K:fi")]
    [DataRow("BASH", "for-each done", "K:done")]
    public void Read_FindsTheTokenClassesOfTheLanguage(string language, string code, string expected)
    {
        string actual = string.Join(' ', CodeLanguages.Find(language)!.Read(code).Select(token => string.Concat(token.Class.ToString().AsSpan(0, 1), ":", code.AsSpan(token.Start, token.Length))));

        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("rust")]
    [DataRow("json5")]
    public void Find_AnotherLanguage_HasNoLexer(string language)
    {
        Assert.IsNull(CodeLanguages.Find(language));
    }

    [TestMethod]
    [Requirement("FR-ENH-401")]
    [Timeout(30_000, CooperativeCancellation = true)]
    public void Read_AnyText_GivesTokensInOrderInLinearTime()
    {
        string[] seeds = ["/[", "$", "$\"", "\"\"\"\"", "@\"", "#", "<", "<a \"", "'", "\\", "/*", "`", "0x", "-", "\n#", " \u4f60", "\ud83d"];
        foreach (string language in new[] { "cs", "json", "xml", "py", "js", "sh" })
        {
            foreach (string seed in seeds)
            {
                string code = string.Concat(Enumerable.Repeat(seed, 100_000 / seed.Length));
                long started = Stopwatch.GetTimestamp();
                int position = 0;
                foreach (CodeToken token in CodeLanguages.Find(language)!.Read(code))
                {
                    Assert.IsTrue(token.Start >= position && token.Length > 0);
                    position = token.Start + token.Length;
                }

                Assert.IsLessThanOrEqualTo(code.Length, position);
                Assert.IsLessThan(5_000, Stopwatch.GetElapsedTime(started).TotalMilliseconds, language + " " + seed);
            }
        }
    }

    [TestMethod]
    public void Import_ColorsTheCodeWithAccentColorsAndKeepsItsText()
    {
        const string Source = "## T\n\nBefore\n\n```cs\npublic int X; // one\n\n  /* two\n  three */ return 4;\n```\n\n```text\npublic int Y;\n```\n";
        using Presentation colored = MarkdownImporter.Import(Source).Presentation!;
        using Presentation plain = MarkdownImporter.Import(Source, options: new MarkdownImportOptions { HighlightCode = false }).Presentation!;

        Assert.AreEqual(string.Join('|', Paragraphs(plain).Select(static paragraph => string.Concat(paragraph.Runs.Select(static run => run.Text)))), string.Join('|', Paragraphs(colored).Select(static paragraph => string.Concat(paragraph.Runs.Select(static run => run.Text)))));
        Assert.IsTrue(Paragraphs(plain).All(static paragraph => paragraph.Runs.All(static run => run.Properties.Fill is null)));
        string[] pieces = [.. Paragraphs(colored).SelectMany(static paragraph => paragraph.Runs).Where(static run => run.Properties.Fill is not null).Select(static run => run.Text + "=" + ((SolidFill)run.Properties.Fill!).Color.ToString())];
        Assert.AreEqual("public|int|// one|/* two|three */|return|4", string.Join('|', pieces.Select(static piece => piece[..piece.LastIndexOf('=')])));
        Run keyword = Paragraphs(colored).SelectMany(static paragraph => paragraph.Runs).Single(static run => run.Text == "return");
        Assert.AreEqual(new SolidFill(ColorSpec.FromScheme(SchemeColor.Accent1)), keyword.Properties.Fill);
        Assert.IsNotNull(keyword.Properties.Latin);
    }

    private static IEnumerable<Paragraph> Paragraphs(Presentation deck)
    {
        return deck.Slides[0].Shapes.Shapes.OfType<AutoShape>().Where(static shape => shape.TextBody is not null).SelectMany(static shape => shape.TextBody!.Paragraphs);
    }
}

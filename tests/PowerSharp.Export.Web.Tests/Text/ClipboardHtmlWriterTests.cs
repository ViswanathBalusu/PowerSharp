// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Export.Web.Tests.Text;

[TestClass]
public sealed class ClipboardHtmlWriterTests
{
    private static readonly TextToHtmlOptions s_declared = new() { Inheritance = TextInheritanceScope.ParagraphOnly };

    private static (Presentation Deck, TextBody Text) Create(string content)
    {
        Presentation deck = HtmlDeck.Create([[content]]);
        return (deck, HtmlDeck.Shape(deck, 0, 0).TextBody!);
    }

    [TestMethod]
    public void TheClipboardFragment_HasTheOffsetsOfItsBytes()
    {
        (Presentation deck, TextBody text) = Create("\u00E9\u20AC");
        using (deck)
        {
            var sink = new CollectingDiagnosticsSink();
            TextToHtmlOptions options = s_declared with { ClipboardFragmentHeader = true, Encoding = "utf-16", Diagnostics = sink };

            byte[] bytes = text.ToHtmlBytes(options);

            string all = Encoding.UTF8.GetString(bytes);
            Assert.StartsWith("Version:0.9\r\nStartHTML:", all);
            int Offset(string name)
            {
                int at = all.IndexOf(name + ":", StringComparison.Ordinal) + name.Length + 1;
                return int.Parse(all.AsSpan(at, 10), System.Globalization.CultureInfo.InvariantCulture);
            }

            Assert.StartsWith("<html><body><!--StartFragment--><p>", Encoding.UTF8.GetString(bytes[Offset("StartHTML")..]));
            Assert.AreEqual(bytes.Length, Offset("EndHTML"));
            Assert.AreEqual(text.ToHtml(s_declared), Encoding.UTF8.GetString(bytes[Offset("StartFragment")..Offset("EndFragment")]));
            Assert.AreEqual("PS3008", sink.Diagnostics.Single().Code.ToString());
        }
    }

    [TestMethod]
    public void AnEncodingWithoutACharacter_GetsAReference()
    {
        (Presentation deck, TextBody text) = Create("\u00E9\U0001F600");
        using (deck)
        {
            var sink = new CollectingDiagnosticsSink();

            byte[] bytes = text.ToHtmlBytes(s_declared with { Encoding = "us-ascii", Diagnostics = sink });

            Assert.Contains(">&#233;&#128512;</span>", Encoding.ASCII.GetString(bytes));
            Assert.AreEqual("PS3007", sink.Diagnostics.Single().Code.ToString());
            _ = Assert.ThrowsExactly<ArgumentException>(() => text.ToHtmlBytes(new TextToHtmlOptions { Encoding = "no-such-encoding" }));
        }
    }

    [TestMethod]
    [DataRow("windows-1252", 1252)]
    [DataRow("shift_jis", 932)]
    public void CodePages_AreWritten_WithoutRegisteringAProvider(string name, int codePage)
    {
        (Presentation deck, TextBody text) = Create("A\u00A9\u65E5");
        using (deck)
        {
            byte[] bytes = text.ToHtmlBytes(s_declared with { Encoding = name });

            Encoding encoding = CodePagesEncodingProvider.Instance.GetEncoding(codePage)!;
            string expected = codePage == 1252 ? "A\u00A9&#26085;" : "A&#169;\u65E5";
            Assert.Contains(">" + expected + "</span>", encoding.GetString(bytes));
        }
    }
}

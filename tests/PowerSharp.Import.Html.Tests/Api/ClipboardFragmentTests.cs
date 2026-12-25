// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Html.Tests.Api;

/// <summary>
/// Tests of <see cref="ClipboardFragment"/> (T31.24.08, FR-IMP-349): the header with its byte offsets, the comments, wrong offsets, and the styles that the fragment takes
/// from the elements around it. The texts were written by hand after the public description of the "HTML Format" of the Windows clipboard, in the shapes that browsers and
/// word processors use; captures of real programs are still to be added.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-349")]
public sealed class ClipboardFragmentTests
{
    private const string Page = "<html><head><style>p { color: #ff0000 }</style></head><body style=\"font-size: 20pt\"><div style=\"font-weight: bold\"><p>before [<i>größer</i> text] after</p></div></body></html>";

    private static ClipboardFragment Read(string text, HtmlImportLimits? limits = null)
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        return ClipboardFragment.Read(text, limits ?? HtmlImportLimits.Default, guard);
    }

    /// <summary>Makes a clipboard text: '[' and ']' in the page are the edges of the fragment.</summary>
    private static string Clipboard(string page, bool offsets = true, bool comments = true, string? source = "https://example.org/page?a=1:2", string newLine = "\r\n")
    {
        string html = comments ? page.Replace("[", "<!--StartFragment-->[", StringComparison.Ordinal).Replace("]", "]<!--EndFragment-->", StringComparison.Ordinal) : page;
        int start = html.IndexOf('[', StringComparison.Ordinal);
        int end = html.IndexOf(']', StringComparison.Ordinal);
        string inside = html[(start + 1)..end];
        string plain = html[..start] + inside + html[(end + 1)..];
        string tail = source is null ? string.Empty : "SourceURL:" + source + newLine;
        int header = Header(0, 0, 0, 0).Length;
        int first = header + System.Text.Encoding.UTF8.GetByteCount(html[..start]);
        return offsets
            ? Header(header, header + System.Text.Encoding.UTF8.GetByteCount(plain), first, first + System.Text.Encoding.UTF8.GetByteCount(inside)) + plain
            : plain;

        string Header(int a, int b, int c, int d)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Version:0.9{newLine}StartHTML:{a:D10}{newLine}EndHTML:{b:D10}{newLine}StartFragment:{c:D10}{newLine}EndFragment:{d:D10}{newLine}") + tail;
        }
    }

    private static string Text(ClipboardFragment fragment)
    {
        return string.Concat(fragment.Nodes.SelectMany(static node => node.Descendants().Prepend(node)).Where(node => node.Kind == HtmlNodeKind.Text && fragment.Contains(node)).Select(static node => node.Text));
    }

    private static ComputedStyleMap Styles(ClipboardFragment fragment)
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);
        return Cascade.Create(fragment.Document.Root, HtmlImportLimits.Default, guard, null, new CascadeOptions { BaseFontSizePoints = 12 }).ComputeAll(fragment.Document.Root);
    }

    [TestMethod]
    [DataRow(true, true, "\r\n")]
    [DataRow(true, false, "\r\n")]
    [DataRow(true, false, "\n")]
    [DataRow(true, true, "\r")]
    [DataRow(false, true, "\r\n")]
    public void Fragment_HasOnlyTheCopiedNodes_AndTheStylesAroundThem(bool offsets, bool comments, string newLine)
    {
        string text = Clipboard(Page, offsets, comments, newLine: newLine);

        Assert.IsTrue(ClipboardFragment.IsClipboardHtml(text));
        ClipboardFragment fragment = Read(text);

        Assert.AreEqual("größer text", Text(fragment));
        Assert.HasCount(2, fragment.Nodes);
        HtmlNode italic = fragment.Nodes[0];
        Assert.IsTrue(italic.IsElement("i"));
        Assert.AreEqual(offsets ? "https://example.org/page?a=1:2" : null, fragment.SourceUrl);

        // From the style sheet by way of the paragraph, from the body and from the division, none of which are nodes of the fragment.
        ComputedStyle style = Styles(fragment).GetStyle(italic);
        Assert.AreEqual(FontStyleKind.Italic, style.FontStyle);
        Assert.AreEqual(700, style.FontWeight);
        Assert.AreEqual(20, style.FontSizePoints, 1e-9);
        Assert.AreEqual(new PowerSharp.Primitives.Colors.Rgb24(255, 0, 0), style.Color.Rgb);
        Assert.IsFalse(fragment.Contains(italic.Parent!));
        Assert.IsFalse(fragment.Contains(fragment.Document.Body));
    }

    [TestMethod]
    public void Fragment_FromTheMiddleOfAParagraphToTheMiddleOfAnother_HasBothInPart()
    {
        ClipboardFragment fragment = Read(Clipboard("<html><body><p>one [two</p><p>three</p><ul><li>four</li><li>five] six</li><li>seven</li></ul><p>eight</p></body></html>", comments: false));

        string[] expected = ["p", "p", "ul"];
        CollectionAssert.AreEqual(expected, fragment.Nodes.Select(static node => node.Name).ToArray());
        Assert.AreEqual("twothreefourfive", Text(fragment));
        Assert.IsTrue(fragment.Contains(fragment.Nodes[2].Children[1]));
        Assert.IsFalse(fragment.Contains(fragment.Nodes[2].Children[2]));
    }

    [TestMethod]
    public void Fragment_TableCells_KeepTheirRowsAndTable()
    {
        ClipboardFragment fragment = Read(Clipboard("<html><body>[<table><tr><td>a</td><td>b</td></tr></table>]</body></html>"));

        Assert.HasCount(1, fragment.Nodes);
        Assert.IsTrue(fragment.Nodes[0].IsElement("table"));
        Assert.AreEqual("ab", Text(fragment));
    }

    [TestMethod]
    public void Fragment_AroundTheBody_IsTheBody()
    {
        ClipboardFragment fragment = Read("<!--StartFragment--><html><body><p>a</p><p>b</p></body></html><!--EndFragment-->");

        string[] expected = ["p", "p"];
        CollectionAssert.AreEqual(expected, fragment.Nodes.Select(static node => node.Name).ToArray());
    }

    [TestMethod]
    public void Fragment_WithoutADocument_StandsAlone()
    {
        const string Html = "<b>ä</b> c";
        string header = "Version:1.0\r\nStartHTML:-1\r\nEndHTML:-1\r\nStartFragment:0000000000\r\nEndFragment:0000000000\r\n";
        string text = string.Create(
            CultureInfo.InvariantCulture,
            $"Version:1.0\r\nStartHTML:-1\r\nEndHTML:-1\r\nStartFragment:{header.Length:D10}\r\nEndFragment:{header.Length + System.Text.Encoding.UTF8.GetByteCount(Html):D10}\r\n") + Html;

        ClipboardFragment fragment = Read(text);

        Assert.AreEqual("ä c", Text(fragment));
        Assert.IsTrue(fragment.Nodes[0].IsElement("b"));
    }

    // Offsets that cannot be: outside the text, exchanged, not numbers, inside a tag, in the header.
    [TestMethod]
    [DataRow("StartFragment:0000009999\r\nEndFragment:0000010000")]
    [DataRow("StartFragment:0000000300\r\nEndFragment:0000000200")]
    [DataRow("StartFragment:here\r\nEndFragment:there")]
    [DataRow("StartFragment:-1\r\nEndFragment:-1")]
    [DataRow("StartFragment:0000000001\r\nEndFragment:0000000005")]
    [DataRow("EndFragment:0000000005")]
    public void WrongOffsets_AreIgnored_AndTheCommentsDecide(string offsets)
    {
        string header = "Version:0.9\r\n" + offsets + "\r\n";

        Assert.AreEqual("copied", Text(Read(header + "<html><body><p>a <!--StartFragment-->copied<!--EndFragment--> b</p></body></html>")));
        Assert.AreEqual("all of it", Text(Read(header + "<html><body><p>all of it</p></body></html>")));
    }

    [TestMethod]
    public void OffsetInsideACharacter_MovesBehindIt()
    {
        string text = Clipboard("<html><body><p>é[é]é</p></body></html>", comments: false);
        int start = int.Parse(text[(text.IndexOf("StartFragment:", StringComparison.Ordinal) + 14)..][..10], CultureInfo.InvariantCulture);

        string moved = text.Replace(string.Create(CultureInfo.InvariantCulture, $"StartFragment:{start:D10}"), string.Create(CultureInfo.InvariantCulture, $"StartFragment:{start - 1:D10}"), StringComparison.Ordinal);

        Assert.AreNotEqual(text, moved);
        Assert.AreEqual("é", Text(Read(moved)));
    }

    [TestMethod]
    [DataRow("<p>plain</p>")]
    [DataRow("<p>a<!--StartFragment-->b</p>")]
    [DataRow("<p>a<!--EndFragment-->b<!--StartFragment--></p>")]
    [DataRow("")]
    public void HtmlThatIsNotFromTheClipboard_IsTheWholeBody(string html)
    {
        Assert.IsFalse(ClipboardFragment.IsClipboardHtml(html));

        ClipboardFragment fragment = Read(html);

        CollectionAssert.AreEqual(fragment.Document.Body.Children.ToArray(), fragment.Nodes.ToArray());
        Assert.IsNull(fragment.SourceUrl);
        Assert.IsTrue(fragment.Nodes.All(fragment.Contains));
        Assert.IsFalse(fragment.Contains(fragment.Document.Body));
        Assert.IsFalse(fragment.Contains(fragment.Document.Head));
    }

    [TestMethod]
    public void TextOverTheLimit_IsRefused()
    {
        string text = Clipboard("<html><body>[" + new string('a', 200) + "]</body></html>");

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Read(text, HtmlImportLimits.Default with { MaxInputChars = 100 }));
    }
}

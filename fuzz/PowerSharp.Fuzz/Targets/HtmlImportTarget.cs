// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Import.Html;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The way from an HTML document to slides and to paragraphs (T31.25.06, T31.25.07; spec 31 FR-IMP-380 to FR-IMP-386): the encoding, the tree, the styles, tables, pictures from <c>data:</c> URLs and
/// the distribution over slides. There is no resolver, so nothing outside the input is read. The limits are small, so that inputs of the engine's length reach them.
/// </summary>
/// <remarks>A run fails when the import makes more than the limits allow, when a paragraph holds a character that XML cannot, or when an import that reaches a limit changes the presentation.</remarks>
internal sealed class HtmlImportTarget : IFuzzTarget
{
    private static readonly HtmlImportLimits s_limits = new() { MaxNestingDepth = 32, MaxSlides = 20, MaxParagraphs = 500, MaxStyleBytes = 2_000 };

    public string Name => "html-import";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "<h1>Results</h1><p>Sales <b>grew <i>by</i></b> 12&nbsp;%.<ul><li>North<ol start=3 type=a><li>x</ol><li>South</ul><h1>Next</h1>",
        "<style>p.a{color:red;margin:1em 0;text-align:center} td{border:1px solid blue}</style><p class=a>a<br>b<table><caption>c</caption><tr><th colspan=2>d<tr><td rowspan=2>e<td>f<tr><td>g</table>",
        "<p>a<img alt=dot width=40 src=\"data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==\"><figure><img src=x.png><figcaption>f</figcaption></figure>",
        "Version:0.9\r\nStartHTML:0000000071\r\nEndHTML:0000000160\r\nStartFragment:000107\r\nEndFragment:000124\r\n<html><body>\r\n<!--StartFragment--><p>text</p><!--EndFragment-->\r\n</body></html>",
        "<base href=\"https://example.org/a/\"><a href=\"b?c#d\">e</a><a href=\"javascript:f()\">g</a><q lang=de>h</q><bdo dir=rtl>i</bdo><pre>j\n\tk</pre>",
        "<table><tr><td colspan=1000 rowspan=65534>a<td><table><tr><td>b</table></table>",
        "");

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "<p>", "<h1>", "<h2>", "<ul>", "<ol>", "<li>", "<table>", "<tr>", "<td>", "<th>", "<b>", "<a href=\"", "<img src=\"", "<br>", "<pre>", "<style>", "</style>", "<base href=\"", "<q>", "<bdo dir=rtl>",
        "<figure>", "<figcaption>", "<!--", "-->", "&nbsp;", "&#0;", "&#xD800;", " style=\"", " class=a", " colspan=", " rowspan=", " start=", " width=", " lang=", " dir=rtl", " hidden", "data:image/png;base64,",
        "color:", "font-size:", "margin:", "padding:", "border:", "display:none", "white-space:pre", "text-transform:uppercase", "1em", "100%", "65534", "-1", "1e999", "\u00AD", "\u2028",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        byte[] bytes = input.ToArray();
        using var presentation = Presentation.Create();
        int before = presentation.Slides.Count;
        var content = new HtmlImportOptions { Images = HtmlImagePolicy.Pictures, Limits = s_limits, InheritTargetFormatting = bytes.Length % 2 == 0 };
        var options = new HtmlSlideImportOptions { Content = content, Overflow = (HtmlOverflow)(bytes.Length % 3), SplitAtHeadingLevel = bytes.Length % 4 };
        var digest = new StringBuilder();
        bool isImported = false;
        try
        {
            IReadOnlyList<Slide> slides = HtmlImporter.ImportSlides(presentation, new MemoryStream(bytes), options, scope.Cancellation).Slides;
            isImported = true;
            Check(slides.Count <= s_limits.MaxSlides, "The import made more slides than the limit.");
            foreach (Slide slide in slides)
            {
                foreach (Shape shape in slide.Shapes.Shapes)
                {
                    _ = digest.Append(shape.Name).Append(':');
                    Add((shape as AutoShape)?.TextBody, digest);
                }
            }

            Slide page = presentation.Slides.Add(presentation.Layouts[0]);
            TextBody body = page.Shapes.Shapes.AddTextBox(new PowerSharp.Primitives.Geometry.Rect2D(default, default, Length.FromPoints(400), Length.FromPoints(300))).TextBody!;
            _ = HtmlImporter.ImportParagraphs(body, new MemoryStream(bytes), content with { Images = HtmlImagePolicy.AltText }, scope.Cancellation);
            Check(body.Paragraphs.Count <= s_limits.MaxParagraphs + 1, "The import made more paragraphs than the limit.");
            Add(body, digest);
            return new FuzzRunResult(slides.Count + body.Paragraphs.Count, TextInput.Ok, digest.ToString());
        }
        catch (Exception) when (!isImported && presentation.Slides.Count != before)
        {
            throw new InvalidOperationException("An import that failed changed the presentation.");
        }
    }

    private static void Add(TextBody? body, StringBuilder digest)
    {
        if (body is null)
        {
            return;
        }

        foreach (Paragraph paragraph in body.Paragraphs)
        {
            string text = string.Concat(paragraph.Items.Select(static item => item is Run run ? run.Text : "\v"));
            Check(text.All(static c => c is '\t' or '\n' or '\v' or >= ' ' and not '\uFFFE' and not '\uFFFF'), "A paragraph holds a character that XML cannot.");
            _ = digest.Append(paragraph.Level).Append(text).Append('\n');
        }
    }

    private static void Check(bool isTrue, string message)
    {
        if (!isTrue)
        {
            throw new InvalidOperationException(message);
        }
    }
}

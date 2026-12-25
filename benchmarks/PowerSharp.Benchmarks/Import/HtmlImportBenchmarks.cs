// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Formats;
using PowerSharp.Import.Html;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Benchmarks.Import;

/// <summary>T31.30.03: the import of an HTML document of 100 KB (at most 15 ms) and the HTML tokenizer (at least 50 MB/s, that is 20 ms for the document of 1 MB), NFR-IMP-006.</summary>
internal static class HtmlImportBenchmarks
{
    private const int DocumentLength = 100 * 1024;
    private const int TokenizerLength = 1_000_000;

    public static IEnumerable<IBenchmark> Create()
    {
        string document = Document(DocumentLength);
        yield return Micro.Of("imp.html.slides.100kb", "import", () =>
        {
            using var presentation = Presentation.Create();
            if (HtmlImporter.ImportSlides(presentation, document).Slides.Count < 10)
            {
                throw new InvalidOperationException("The import made too few slides.");
            }
        }, "NFR-IMP-006");
        string large = Document(TokenizerLength);
        yield return Micro.Of("imp.html.tokenizer.1mb", "import", () =>
        {
            using var scope = new OperationScope(ResourceLimits.Server, DiagnosticsOptions.Default.CreateReporter());
            var guard = new LimitGuard(scope);
            var tokenizer = new HtmlTokenizer(large, HtmlImportLimits.Default, guard);
            int tokens = 1;
            while (tokenizer.Next().Kind != HtmlTokenKind.EndOfFile)
            {
                tokens++;
            }

            if (tokens < 10_000)
            {
                throw new InvalidOperationException("The tokenizer read too few tokens.");
            }
        }, "NFR-IMP-006");
    }

    // Sections with a heading, formatted text, a list, a link and a table, in ASCII, so that the length is that in bytes.
    private static string Document(int length)
    {
        var text = new StringBuilder("<!DOCTYPE html><html><head><style>p.lead { color: #204060; font-size: 14pt } td { padding: 2px 4px }</style></head><body>\n");
        for (int i = 1; text.Length < length; i++)
        {
            _ = text.Append(
                CultureInfo.InvariantCulture,
                $"<h1>Results of region {i}</h1>\n<p class=\"lead\">Revenue grew in <b>region {i}</b> this year, as the <a href=\"https://example.org/{i}\">report</a> shows &amp; explains.</p>\n<ul><li>Sales are up</li><li>Costs are <em style=\"color:red\">down</em><ul><li>mostly travel</li></ul></li></ul>\n<table><tr><th>Quarter</th><th>Value</th></tr><tr><td>Q1</td><td>{i}</td></tr></table>\n");
        }

        return text.Append("</body></html>").ToString();
    }
}

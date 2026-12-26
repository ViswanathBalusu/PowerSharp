// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Export.Pdf;
using PowerSharp.Rendering;

namespace PowerSharp.Smoke.Scenarios.Steps;

/// <summary>
/// The M3 step <c>pdf</c> (T02.04.06, FR-PLT-060): the saved deck becomes a PDF file in memory, which has to have a header with a version, the end mark, one page object for each slide and the
/// program of a font. Object streams are off, so that the page objects and the font descriptors can be read without a decoder.
/// </summary>
internal static class PdfSteps
{
    /// <summary>Creates the step.</summary>
    /// <param name="state">The deck that <see cref="DocumentSteps"/> saved.</param>
    /// <returns>The step.</returns>
    internal static SmokeStep Create(DocumentState state)
    {
        return new SmokeStep("pdf", host => Export(state, host));
    }

    private static void Export(DocumentState state, ISmokeHost host)
    {
        using Presentation presentation = SmokeFont.Load(host, state.Saved!);
        using var output = new MemoryStream();
        PdfExportOptions options = new()
        {
            Compression = new PdfCompressionOptions { ObjectStreams = false },
            Rendering = new RenderOptions { Fonts = SmokeFont.Options(host) },
        };
        _ = presentation.SaveAsPdf(output, options);

        // Latin-1 keeps every byte as one character.
        string pdf = Encoding.Latin1.GetString(output.GetBuffer(), 0, (int)output.Length);
        SmokeFailureException.ThrowUnless(
            pdf.Length > 8 && pdf.StartsWith("%PDF-", StringComparison.Ordinal) && (pdf[5] is '1' or '2') && pdf[6] == '.' && char.IsAsciiDigit(pdf[7]),
            "The file does not begin with %PDF- and a version.");
        SmokeFailureException.ThrowUnless(pdf.TrimEnd('\r', '\n').EndsWith("%%EOF", StringComparison.Ordinal), "The file does not end with %%EOF.");
        int pages = CountPages(pdf);
        SmokeFailureException.ThrowUnless(pages == presentation.Slides.Count, $"The file has {pages} pages for {presentation.Slides.Count} slides.");
        SmokeFailureException.ThrowUnless(pdf.Contains("/FontFile", StringComparison.Ordinal), "No font program is embedded.");
    }

    // The nodes of the page tree are /Page for a page and /Pages for a group of them.
    private static int CountPages(string pdf)
    {
        int count = 0;
        for (int at = pdf.IndexOf("/Type", StringComparison.Ordinal); at >= 0; at = pdf.IndexOf("/Type", at + 1, StringComparison.Ordinal))
        {
            ReadOnlySpan<char> value = pdf.AsSpan(at + 5).TrimStart(' ');
            count += value.StartsWith("/Page") && value.Length > 5 && !char.IsAsciiLetterOrDigit(value[5]) ? 1 : 0;
        }

        return count;
    }
}

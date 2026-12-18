// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;

namespace PowerSharp.Export.Pdf.Tests.Transparency;

/// <summary>
/// Writes display lists with <see cref="PdfDocumentWriter"/> directly, without the planner of <see cref="BackendRunner"/> that would rewrite layers
/// with blend modes and soft masks for a backend that does not declare them (T27.05.05), and reads the page dictionaries back with plain text
/// searches, independently of the writer.
/// </summary>
internal static class PageGroupFiles
{
    /// <summary>The page group of FR-PDF-098 as it is written into a page dictionary.</summary>
    public const string Group = "/Group<</S/Transparency/CS/DeviceRGB>>";

    /// <summary>Writes the pages in order to a classic file with plain content streams.</summary>
    /// <param name="pages">The pages.</param>
    /// <param name="prePass">Whether the sub-list pre-pass counts every page before the first one is written.</param>
    /// <returns>The file.</returns>
    public static byte[] Export(IEnumerable<DisplayList> pages, bool prePass = false)
    {
        List<DisplayList> list = [.. pages];
        using MemoryStream output = new();
        using (PdfDocumentWriter writer = new(output, ExportedPdf.PlainClassic))
        {
            writer.BeginDocument(DocumentInfo.Default);
            if (prePass)
            {
                foreach (DisplayList page in list)
                {
                    writer.CountSubListUses(page);
                }
            }

            foreach (DisplayList page in list)
            {
                writer.RenderPage(page, default);
            }

            writer.EndDocument();
        }

        return output.ToArray();
    }

    /// <summary>Gets the page dictionaries of the file as text, in the order of the pages.</summary>
    /// <param name="text">The file as Latin-1 text.</param>
    /// <returns>One string for each page object.</returns>
    public static List<string> PageDictionaries(string text)
    {
        List<string> pages = [];
        int start = 0;
        while ((start = text.IndexOf("/Type/Page/Parent", start, StringComparison.Ordinal)) >= 0)
        {
            int end = text.IndexOf("endobj", start, StringComparison.Ordinal);
            pages.Add(text[start..end]);
            start = end;
        }

        return pages;
    }

    /// <summary>Tells whether a page of the file carries the page group.</summary>
    /// <param name="text">The file as Latin-1 text.</param>
    /// <param name="pageIndex">The zero-based index of the page.</param>
    /// <returns><see langword="true"/> when the page dictionary has <see cref="Group"/>.</returns>
    public static bool PageHasGroup(string text, int pageIndex)
    {
        return PageDictionaries(text)[pageIndex].Contains(Group, StringComparison.Ordinal);
    }

    /// <summary>Gets the file as Latin-1 text.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The text.</returns>
    public static string Text(byte[] file)
    {
        return Encoding.Latin1.GetString(file);
    }
}

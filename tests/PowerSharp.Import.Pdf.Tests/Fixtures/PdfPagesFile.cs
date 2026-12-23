// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace PowerSharp.Import.Pdf.Tests.Fixtures;

/// <summary>Files with several pages of 200 by 100 points. Page i from 0 is object 10 + 2i and its content is the next object; objects 3 to 9 are free for the test.</summary>
internal static class PdfPagesFile
{
    public static byte[] Create(params string[] contents)
    {
        return Create(string.Empty, [.. contents.Select(static content => (content, string.Empty))]);
    }

    /// <summary>Makes a file.</summary>
    /// <param name="catalog">Further entries of the catalog.</param>
    /// <param name="pages">The content and further entries of each page.</param>
    /// <param name="objects">The objects from number 3, at most seven.</param>
    public static byte[] Create(string catalog, (string Content, string Entries)[] pages, params (string Text, byte[]? Data)[] objects)
    {
        List<(string, byte[]?)> all =
        [
            ($"<< /Type /Catalog /Pages 2 0 R {catalog} >>", null),
            ($"<< /Type /Pages /MediaBox [0 0 200 100] /Kids [{string.Join(' ', pages.Select(static (_, i) => $"{10 + (2 * i)} 0 R"))}] /Count {pages.Length} >>", null),
            .. objects,
        ];
        while (all.Count < 9)
        {
            all.Add(("null", null));
        }

        for (int i = 0; i < pages.Length; i++)
        {
            all.Add(($"<< /Type /Page /Parent 2 0 R /Contents {11 + (2 * i)} 0 R {pages[i].Entries} >>", null));
            all.Add(("<< >>", Encoding.Latin1.GetBytes(pages[i].Content)));
        }

        return PdfTestDocument.File([.. all]);
    }
}

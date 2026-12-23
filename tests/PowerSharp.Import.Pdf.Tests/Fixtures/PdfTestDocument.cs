// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Tests.Fixtures;

/// <summary>
/// A document from the texts of its objects, for tests of what stands above the file structure. Object 1 is the catalog and object 2 the page tree unless the
/// test says otherwise; a file without a cross-reference table is opened by the repair, whose notice the counts leave out.
/// </summary>
internal sealed class PdfTestDocument : IDisposable
{
    private PdfTestDocument(PdfOpenContext context, PdfDocument document)
    {
        Context = context;
        Document = document;
    }

    public PdfOpenContext Context { get; }

    public PdfDocument Document { get; }

    public PdfObjectStore Store => Document.Store;

    /// <summary>Opens a document of objects with the numbers 1, 2, ...; an object with data is a stream.</summary>
    public static PdfTestDocument Open(PdfImportLimits? limits, params (string Text, byte[]? Data)[] objects)
    {
        var context = new PdfOpenContext(limits);
        return new PdfTestDocument(context, new PdfDocument(context.Open(File(objects))));
    }

    public static PdfTestDocument Open(params string[] objects)
    {
        return Open(null, Array.ConvertAll(objects, static text => (text, (byte[]?)null)));
    }

    /// <summary>A document with one page of 200 by 100 points that has content and resources; further objects start at 5.</summary>
    public static PdfTestDocument Page(string content, string resources = "", PdfImportLimits? limits = null, params (string Text, byte[]? Data)[] objects)
    {
        return Open(limits, PageObjects(Encoding.Latin1.GetBytes(content), resources, objects));
    }

    public static (string Text, byte[]? Data)[] PageObjects(byte[] content, string resources, params (string Text, byte[]? Data)[] objects)
    {
        List<(string, byte[]?)> all =
        [
            ("<< /Type /Catalog /Pages 2 0 R >>", null),
            ("<< /Type /Pages /Kids [3 0 R] /Count 1 >>", null),
            ($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Contents 4 0 R /Resources << {resources} >> >>", null),
            ("<< >>", content),
            .. objects,
        ];
        return [.. all];
    }

    /// <summary>Writes a file whose trailer names object 1.</summary>
    public static byte[] File(params (string Text, byte[]? Data)[] objects)
    {
        List<byte> file = [.. "%PDF-1.7\n"u8];
        for (int i = 0; i < objects.Length; i++)
        {
            (string text, byte[]? data) = objects[i];
            file.AddRange(Encoding.Latin1.GetBytes((i + 1).ToString(CultureInfo.InvariantCulture) + " 0 obj "));
            if (data is null)
            {
                file.AddRange(Encoding.Latin1.GetBytes(text));
            }
            else
            {
                string length = "/Length " + data.Length.ToString(CultureInfo.InvariantCulture) + " >> stream\n";
                file.AddRange(Encoding.Latin1.GetBytes(text[..text.LastIndexOf(">>", StringComparison.Ordinal)] + length));
                file.AddRange(data);
                file.AddRange("\nendstream"u8);
            }

            file.AddRange(" endobj\n"u8);
        }

        file.AddRange("trailer << /Root 1 0 R >>"u8);
        return [.. file];
    }

    public int Count(string code)
    {
        return Context.Count(code);
    }

    public PdfObject Object(int number)
    {
        return Store.Resolve(new PdfReference(number, 0));
    }

    public void Dispose()
    {
        Document.Dispose();
    }
}

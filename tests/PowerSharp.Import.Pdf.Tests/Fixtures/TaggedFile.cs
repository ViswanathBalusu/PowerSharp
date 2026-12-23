// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Shapes;

namespace PowerSharp.Import.Pdf.Tests.Fixtures;

/// <summary>An element of the structure of a <see cref="TaggedFile"/>.</summary>
/// <param name="Type">The type.</param>
/// <param name="Marks">The identifiers of its marked-content sequences.</param>
/// <param name="Kids">The elements in it, which come after the sequences.</param>
internal sealed record TagNode(string Type, int[] Marks, params TagNode[] Kids)
{
    public string Entries { get; init; } = string.Empty;
}

/// <summary>
/// Files with one page of 400 by 300 points and a structure. Objects: 1 catalog, 2 pages, 3 page, 4 content, 5 structure root, then the elements from 6 in the order of the
/// document. Every glyph of font F is half an em wide.
/// </summary>
internal static class TaggedFile
{
    public static readonly string Font = "<< /Type /Font /Subtype /TrueType /BaseFont /Unknown /Encoding /WinAnsiEncoding /FirstChar 32 /LastChar 126 /Widths ["
        + string.Join(' ', Enumerable.Repeat("500", 95)) + "] /FontDescriptor << /Type /FontDescriptor /FontName /Unknown /Flags 32 /Ascent 800 /Descent -200 >> >>";

    public static TagNode E(string type, params TagNode[] kids)
    {
        return new TagNode(type, [], kids);
    }

    public static TagNode E(string type, int mark)
    {
        return new TagNode(type, [mark]);
    }

    /// <summary>Shows text in a marked-content sequence, or outside of any when there is no identifier.</summary>
    public static string Show(int? mark, double x, double y, string text, double size = 10, string more = "")
    {
        string show = FormattableString.Invariant($"BT /F {size} Tf {x} {y} Td ({text}) Tj ET ");
        return mark is { } id ? FormattableString.Invariant($"/P << /MCID {id} {more} >> BDC {show}EMC ") : show;
    }

    public static byte[] Create(string content, TagNode root, string rootEntries = "", string catalog = "", string page = "", params (string Text, byte[]? Data)[] objects)
    {
        List<string> elements = [];
        SortedDictionary<int, int> owners = [];
        int first = Add(root, 5);
        string parents = string.Join(' ', Enumerable.Range(0, owners.Count == 0 ? 0 : owners.Keys.Max() + 1).Select(mark => owners.TryGetValue(mark, out int owner) ? $"{owner} 0 R" : "null"));
        return PdfTestDocument.File(
        [
            ($"<< /Type /Catalog /Pages 2 0 R /MarkInfo << /Marked true >> /StructTreeRoot 5 0 R {catalog} >>", null),
            ("<< /Type /Pages /Kids [3 0 R] /Count 1 >>", null),
            ($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 400 300] /StructParents 0 /Contents 4 0 R /Resources << /Font << /F {Font} >> /XObject << /X {6 + elements.Count} 0 R >> >> {page} >>", null),
            ("<< >>", Encoding.Latin1.GetBytes(content)),
            ($"<< /Type /StructTreeRoot /K {first} 0 R /ParentTree << /Nums [0 [{parents}]] >> {rootEntries} >>", null),
            .. elements.Select(static element => (element, (byte[]?)null)),
            .. objects,
        ]);

        int Add(TagNode tag, int parent)
        {
            int own = 6 + elements.Count;
            elements.Add(string.Empty);
            IEnumerable<string> marks = tag.Marks.Select(static mark => mark.ToString(CultureInfo.InvariantCulture));
            foreach (int mark in tag.Marks)
            {
                owners.Add(mark, own);
            }

            string[] kids = [.. marks, .. tag.Kids.Select(kid => $"{Add(kid, own)} 0 R")];
            elements[own - 6] = $"<< /S /{tag.Type} /P {parent} 0 R /Pg 3 0 R /K [{string.Join(' ', kids)}] {tag.Entries} >>";
            return own;
        }
    }

    public static PdfImportResult ImportFile(Presentation target, byte[] file, PdfImportOptions? options = null)
    {
        return PdfImporter.ImportPages(target, file, options ?? PdfImportOptions.Default);
    }

    /// <summary>Gets the texts of the shapes of a slide, separated by a bar; the paragraphs of one by a slash.</summary>
    public static string Texts(Slide slide)
    {
        return string.Join('|', slide.Shapes.Shapes.OfType<AutoShape>().Where(static shape => shape.TextBody is not null)
            .Select(static shape => string.Join('/', shape.TextBody!.Paragraphs.Select(static paragraph => string.Concat(paragraph.Runs.Select(static run => run.Text))))));
    }

    /// <summary>Opens a file and gives its structure to a function.</summary>
    public static T Read<T>(byte[] file, Func<PdfDocument, PdfOpenContext, T> read, PdfImportLimits? limits = null)
    {
        var context = new PdfOpenContext(limits ?? new PdfImportLimits());
        using var document = new PdfDocument(context.Open(file));
        return read(document, context);
    }
}

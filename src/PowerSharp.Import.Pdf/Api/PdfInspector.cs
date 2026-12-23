// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.FileStructure;
using PowerSharp.Import.Pdf.Security;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Import.Pdf;

/// <summary>Makes the <see cref="PdfSourceInfo"/> of a file (spec 31 FR-IMP-111).</summary>
internal static class PdfInspector
{
    // A page with images on at least this part of its area, and no text, is an image (FR-IMP-229).
    private const double ImagePageCoverage = 0.5;

    private const int SubsetTagLength = 6;
    private const int ReadBlock = 81_920;

    /// <summary>Inspects a file inside an operation.</summary>
    /// <param name="pdf">The file.</param>
    /// <param name="options">The options.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>What was found out.</returns>
    public static PdfSourceInfo Inspect(Stream pdf, PdfInspectOptions options, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        var aggregator = new ImportDiagnosticAggregator(scope.Diagnostics, "document");
        var guard = new LimitGuard(scope) { Aggregator = aggregator };
        ReadOnlyMemory<byte> file = ReadFile(pdf, guard, options.Limits);
        using var document = new PdfDocument(DocumentOpener.Open(file, options.Password?.AsSpan().ToString(), scope.Diagnostics, guard, options.Limits));
        PdfSourceInfo result = Describe(document);
        _ = aggregator.Complete();
        return result;
    }

    /// <summary>Describes an open document.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The description.</returns>
    public static PdfSourceInfo Describe(PdfDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        PdfObjectStore store = document.Store;
        var scanner = new ContentScanner(document);
        var fonts = new FontCollector(store);
        List<PdfPageInfo> pages = [];
        foreach (PdfPage page in document.Pages.Pages)
        {
            var geometry = PageGeometry.Read(page, store);
            ContentSummary summary = scanner.Scan(page);
            fonts.Add(page.Resources, page.Index + 1);
            double area = geometry.Box.Width * geometry.Box.Height;
            pages.Add(new PdfPageInfo(
                page.Index + 1,
                new SizeF((float)geometry.Width, (float)geometry.Height),
                geometry.Rotation,
                summary.HasText,
                !summary.HasText && summary.Images > 0 && summary.ImageArea >= ImagePageCoverage * area,
                summary.Images,
                CountAnnotations(store, page),
                summary.Operators));
        }

        PdfSecurity? security = document.Open.Security;
        PdfDocumentInfo info = DocumentInfo.Read(document);
        return new PdfSourceInfo(
            document.ReadVersion(),
            pages.Count,
            security is not null,
            security is null ? null : new PdfEncryptionInfo(MethodName(security.Method), security.KeyBits, security.Revision, security.Access == PdfAccess.Owner),
            security is null || security.Access == PdfAccess.Owner ? PdfPermissions.All : (PdfPermissions)security.Permissions & PdfPermissions.All,
            document.IsTagged,
            document.Language,
            info,
            pages,
            fonts.ToList(),
            document.Open.Repaired);
    }

    private static string MethodName(PdfCryptMethod method)
    {
        return method switch
        {
            PdfCryptMethod.Rc4 => "RC4",
            PdfCryptMethod.AesV2 => "AES-128",
            PdfCryptMethod.AesV3 => "AES-256",
            _ => "none",
        };
    }

    private static int CountAnnotations(PdfObjectStore store, PdfPage page)
    {
        int count = 0;
        if (store.Resolve(page.Dictionary.Get("Annots"u8)) is PdfArray annotations)
        {
            foreach (PdfObject annotation in annotations.Items)
            {
                store.Guard.Tick();
                count += store.Resolve(annotation) is PdfDictionary ? 1 : 0;
            }
        }

        return count;
    }

    // The rest of the stream; the limit is checked before each block is kept.
    private static ReadOnlyMemory<byte> ReadFile(Stream pdf, LimitGuard guard, PdfImportLimits limits)
    {
        ImportLimit limit = limits[PdfLimitKind.MaxFileBytes];
        long expected = pdf.CanSeek ? Math.Max(0, pdf.Length - pdf.Position) : 0;
        _ = guard.Check(limit, expected);
        using var buffer = new MemoryStream((int)Math.Min(expected, Array.MaxLength));
        byte[] block = new byte[ReadBlock];
        int read;
        while ((read = pdf.Read(block, 0, block.Length)) > 0)
        {
            _ = guard.Check(limit, buffer.Length + read);
            buffer.Write(block, 0, read);
        }

        return buffer.GetBuffer().AsMemory(0, (int)buffer.Length);
    }

    private sealed class FontCollector(PdfObjectStore store)
    {
        private readonly Dictionary<(string Name, string Subtype, bool Embedded, bool HasToUnicode), SortedSet<int>> _fonts = [];
        private readonly Dictionary<PdfReference, SortedSet<int>?> _known = [];

        public void Add(PdfDictionary resources, int page)
        {
            // The fonts of the page, and of the forms and patterns that its resources reach; every dictionary once.
            HashSet<PdfReference> visited = [];
            var pending = new Stack<PdfDictionary>();
            pending.Push(resources);
            while (pending.TryPop(out PdfDictionary? next))
            {
                store.Guard.Tick();
                foreach (PdfObject font in Entries(next, "Font"u8))
                {
                    AddFont(font, page);
                }

                foreach (PdfObject form in Entries(next, "XObject"u8).Concat(Entries(next, "Pattern"u8)))
                {
                    if (form is PdfReference reference && visited.Add(reference) && store.Resolve(form) is PdfStream stream
                        && store.Resolve(stream.Dictionary.Get("Resources"u8)) is PdfDictionary own)
                    {
                        pending.Push(own);
                    }
                }
            }
        }

        public IReadOnlyList<PdfFontInfo> ToList()
        {
            return
            [
                .. _fonts
                    .OrderBy(static item => item.Key.Name, StringComparer.Ordinal)
                    .ThenBy(static item => item.Key.Subtype, StringComparer.Ordinal)
                    .ThenBy(static item => item.Key.Embedded)
                    .ThenBy(static item => item.Key.HasToUnicode)
                    .Select(static item => new PdfFontInfo(item.Key.Name, item.Key.Subtype, item.Key.Embedded, item.Key.HasToUnicode, [.. item.Value])),
            ];
        }

        private PdfObject[] Entries(PdfDictionary resources, ReadOnlySpan<byte> category)
        {
            return store.Resolve(resources.Get(category)) is PdfDictionary entries ? entries.Values.ToArray() : [];
        }

        private void AddFont(PdfObject value, int page)
        {
            SortedSet<int>? pages = null;
            if (value is PdfReference reference)
            {
                if (!_known.TryGetValue(reference, out pages))
                {
                    pages = Read(store.Resolve(reference));
                    _known.Add(reference, pages);
                }
            }
            else
            {
                pages = Read(value);
            }

            _ = pages?.Add(page);
        }

        private SortedSet<int>? Read(PdfObject value)
        {
            if (value is not PdfDictionary font || store.Guard.Charge(store.Limits[PdfLimitKind.MaxFonts], 1) == 0)
            {
                return null;
            }

            string subtype = store.Resolve(font.Get("Subtype"u8)).AsName()?.Text ?? string.Empty;
            string name = (store.Resolve(font.Get("BaseFont"u8)).AsName() ?? store.Resolve(font.Get("Name"u8)).AsName())?.Text ?? string.Empty;
            PdfDictionary described = font;
            if (store.Resolve(font.Get("DescendantFonts"u8)) is PdfArray { Count: > 0 } descendants && store.Resolve(descendants[0]) is PdfDictionary descendant)
            {
                described = descendant;
            }

            // The glyphs of a Type 3 font are content streams of the file.
            PdfDictionary? descriptor = store.Resolve(described.Get("FontDescriptor"u8)).AsDictionary();
            bool embedded = subtype == "Type3"
                || (descriptor is not null && (descriptor.ContainsKey("FontFile"u8) || descriptor.ContainsKey("FontFile2"u8) || descriptor.ContainsKey("FontFile3"u8)));
            (string, string, bool, bool) key = (WithoutTag(name), subtype, embedded, store.Resolve(font.Get("ToUnicode"u8)) is PdfStream);
            if (!_fonts.TryGetValue(key, out SortedSet<int>? pages))
            {
                pages = [];
                _fonts.Add(key, pages);
            }

            return pages;
        }

        // Section 9.9.2: six upper-case letters and a plus sign.
        private static string WithoutTag(string name)
        {
            return name.Length > SubsetTagLength && name[SubsetTagLength] == '+' && !name.AsSpan(0, SubsetTagLength).ContainsAnyExceptInRange('A', 'Z')
                ? name[(SubsetTagLength + 1)..]
                : name;
        }
    }
}

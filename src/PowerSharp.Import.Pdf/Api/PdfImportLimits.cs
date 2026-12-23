// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf;

/// <summary>The limits of <see cref="PdfImportLimits"/>, which the indexer of <see cref="PdfImportLimits"/> turns into an <see cref="ImportLimit"/> for a <see cref="LimitGuard"/>.</summary>
public enum PdfLimitKind
{
    /// <summary>The limit <see cref="PdfImportLimits.MaxFileBytes"/>.</summary>
    MaxFileBytes = 0,

    /// <summary>The limit <see cref="PdfImportLimits.MaxObjects"/>.</summary>
    MaxObjects = 1,

    /// <summary>The limit <see cref="PdfImportLimits.MaxXrefSections"/>.</summary>
    MaxXrefSections = 2,

    /// <summary>The limit <see cref="PdfImportLimits.MaxTrailerScanBytes"/>.</summary>
    MaxTrailerScanBytes = 3,

    /// <summary>The limit <see cref="PdfImportLimits.MaxRepairScanBytes"/>.</summary>
    MaxRepairScanBytes = 4,

    /// <summary>The limit <see cref="PdfImportLimits.MaxObjectNesting"/>.</summary>
    MaxObjectNesting = 5,

    /// <summary>The limit <see cref="PdfImportLimits.MaxStringBytes"/>.</summary>
    MaxStringBytes = 6,

    /// <summary>The limit <see cref="PdfImportLimits.MaxStreamDecodedBytes"/>.</summary>
    MaxStreamDecodedBytes = 7,

    /// <summary>The limit <see cref="PdfImportLimits.MaxTotalDecodedBytes"/>.</summary>
    MaxTotalDecodedBytes = 8,

    /// <summary>The limit <see cref="PdfImportLimits.MaxDecompressionRatio"/>.</summary>
    MaxDecompressionRatio = 9,

    /// <summary>The limit <see cref="PdfImportLimits.MaxObjectStreamObjects"/>.</summary>
    MaxObjectStreamObjects = 10,

    /// <summary>The limit <see cref="PdfImportLimits.MaxPages"/>.</summary>
    MaxPages = 11,

    /// <summary>The limit <see cref="PdfImportLimits.MaxPageTreeNodes"/>.</summary>
    MaxPageTreeNodes = 12,

    /// <summary>The limit <see cref="PdfImportLimits.MaxOperatorsPerPage"/>.</summary>
    MaxOperatorsPerPage = 13,

    /// <summary>The limit <see cref="PdfImportLimits.MaxGraphicsStateDepth"/>.</summary>
    MaxGraphicsStateDepth = 14,

    /// <summary>The limit <see cref="PdfImportLimits.MaxFormDepth"/>.</summary>
    MaxFormDepth = 15,

    /// <summary>The limit <see cref="PdfImportLimits.MaxType3Depth"/>.</summary>
    MaxType3Depth = 16,

    /// <summary>The limit <see cref="PdfImportLimits.MaxPatternDepth"/>.</summary>
    MaxPatternDepth = 17,

    /// <summary>The limit <see cref="PdfImportLimits.MaxImagePixels"/>.</summary>
    MaxImagePixels = 18,

    /// <summary>The limit <see cref="PdfImportLimits.MaxFunctionSamples"/>.</summary>
    MaxFunctionSamples = 19,

    /// <summary>The limit <see cref="PdfImportLimits.MaxType4Operations"/>.</summary>
    MaxType4Operations = 20,

    /// <summary>The limit <see cref="PdfImportLimits.MaxCMapRanges"/>.</summary>
    MaxCMapRanges = 21,

    /// <summary>The limit <see cref="PdfImportLimits.MaxFonts"/>.</summary>
    MaxFonts = 22,

    /// <summary>The limit <see cref="PdfImportLimits.MaxGlyphsPerPage"/>.</summary>
    MaxGlyphsPerPage = 23,

    /// <summary>The limit <see cref="PdfImportLimits.MaxTableCells"/>.</summary>
    MaxTableCells = 24,

    /// <summary>The most steps that combining the paths of one page takes, <see cref="PdfImportLimits.MaxPathStepsPerPage"/>.</summary>
    MaxPathStepsPerPage = 25,
}

/// <summary>
/// The limits of PDF import (spec 31 section 8.2, FR-IMP-003, FR-IMP-500): every PDF is untrusted input, so each importer reads its limits from
/// this record and enforces them with a <see cref="LimitGuard"/> before it allocates.
/// </summary>
/// <remarks>
/// <para>
/// The defaults are those of the table in spec 31 section 8.2. A limit marked "throws" fails the import with a <see cref="ResourceLimitExceededException"/>
/// that names it (<c>PdfImportLimits.</c> and the property name, for example <c>PdfImportLimits.MaxPages</c>); the others reduce the content, report the
/// diagnostic that the table names, and go on. The indexer returns that rule for a <see cref="LimitGuard"/>.
/// </para>
/// <para>
/// The names of these limits are qualified because the limit catalog of spec 05 section 8.1 lists limits of the same names with other values
/// (<c>MaxImagePixels</c>, <c>MaxTableCells</c>); the import limits are not members of <see cref="ResourceLimits"/>. The record is immutable; set a
/// limit with an object initializer or a <see langword="with"/> expression, which reject values below the smallest that is meaningful.
/// </para>
/// </remarks>
public sealed record PdfImportLimits
{
    private static readonly DiagnosticCode s_ps3104 = DiagnosticCode.Parse("PS3104", CultureInfo.InvariantCulture);
    private static readonly DiagnosticCode s_ps3119 = DiagnosticCode.Parse("PS3119", CultureInfo.InvariantCulture);

    /// <summary>Gets the limits with the defaults of spec 31 section 8.2.</summary>
    public static PdfImportLimits Default { get; } = new();

    /// <summary>The number of decoded bytes of a stream above which <see cref="MaxDecompressionRatio"/> is checked (1 MiB, spec 31 section 8.2).</summary>
    public const long DecompressionRatioThresholdBytes = 1024 * 1024;

    /// <summary>Gets the largest size of a PDF file, in bytes (default 2 GiB). On excess: throws.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public long MaxFileBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxFileBytes));
            field = value;
        }
    } = 2L * 1024 * 1024 * 1024;

    /// <summary>Gets the most indirect objects that one import loads (default 5,000,000). On excess: throws.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxObjects
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxObjects));
            field = value;
        }
    } = 5_000_000;

    /// <summary>Gets the longest <c>/Prev</c> chain of cross-reference sections (default 1,000). On excess: the remaining sections are ignored and PS3119 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxXrefSections
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxXrefSections));
            field = value;
        }
    } = 1_000;

    /// <summary>Gets the most bytes at the end of the file that are scanned for the trailer (default 1 MiB). On excess: the importer repairs the file by scanning it.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public long MaxTrailerScanBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxTrailerScanBytes));
            field = value;
        }
    } = 1024 * 1024;

    /// <summary>Gets the most bytes that the repair scan reads (default 2 GiB). On excess: throws.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public long MaxRepairScanBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxRepairScanBytes));
            field = value;
        }
    } = 2L * 1024 * 1024 * 1024;

    /// <summary>Gets the deepest nesting of arrays and dictionaries in one object (default 256). On excess: the object is truncated and PS3119 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxObjectNesting
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxObjectNesting));
            field = value;
        }
    } = 256;

    /// <summary>Gets the longest string, in bytes (default 32 MiB). On excess: the string is truncated and PS3119 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public long MaxStringBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxStringBytes));
            field = value;
        }
    } = 32L * 1024 * 1024;

    /// <summary>Gets the most bytes that one stream decodes to (default 512 MiB). On excess: the stream is truncated and PS3119 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public long MaxStreamDecodedBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxStreamDecodedBytes));
            field = value;
        }
    } = 512L * 1024 * 1024;

    /// <summary>Gets the most bytes that all streams of one import decode to together (default 4 GiB). On excess: throws.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public long MaxTotalDecodedBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxTotalDecodedBytes));
            field = value;
        }
    } = 4L * 1024 * 1024 * 1024;

    /// <summary>Gets the largest ratio of decoded to encoded bytes of one stream, checked once the output exceeds <see cref="DecompressionRatioThresholdBytes"/> (default 1,000 : 1). On excess: the stream is truncated and PS3119 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxDecompressionRatio
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxDecompressionRatio));
            field = value;
        }
    } = 1_000;

    /// <summary>Gets the most objects (<c>/N</c>) that one object stream holds (default 100,000). On excess: the remaining objects are ignored and PS3119 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxObjectStreamObjects
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxObjectStreamObjects));
            field = value;
        }
    } = 100_000;

    /// <summary>Gets the most pages of one import (default 10,000). On excess: throws.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxPages
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxPages));
            field = value;
        }
    } = 10_000;

    /// <summary>Gets the most nodes of the page tree (default 1,000,000). On excess: throws.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxPageTreeNodes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxPageTreeNodes));
            field = value;
        }
    } = 1_000_000;

    /// <summary>Gets the most content stream operators that one page runs (default 10,000,000). On excess: the page is truncated and PS3119 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxOperatorsPerPage
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxOperatorsPerPage));
            field = value;
        }
    } = 10_000_000;

    /// <summary>Gets the deepest nesting of saved graphics states (default 256). On excess: the page is truncated and PS3119 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxGraphicsStateDepth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxGraphicsStateDepth));
            field = value;
        }
    } = 256;

    /// <summary>Gets the deepest nesting of form XObjects (default 32). On excess: the nested content is skipped and PS3119 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxFormDepth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxFormDepth));
            field = value;
        }
    } = 32;

    /// <summary>Gets the deepest nesting of Type 3 glyph procedures (default 8). On excess: the nested content is skipped and PS3119 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxType3Depth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxType3Depth));
            field = value;
        }
    } = 8;

    /// <summary>Gets the deepest nesting of tiling patterns (default 8). On excess: the nested content is skipped and PS3119 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxPatternDepth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxPatternDepth));
            field = value;
        }
    } = 8;

    /// <summary>Gets the most decoded pixels of one image (default 100,000,000). On excess: the image is downsampled while it is decoded and PS3119 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public long MaxImagePixels
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxImagePixels));
            field = value;
        }
    } = 100_000_000;

    /// <summary>Gets the most samples of one sampled function (default 16,777,216). On excess: the function returns the minimum of its range and PS3104 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxFunctionSamples
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxFunctionSamples));
            field = value;
        }
    } = 16_777_216;

    /// <summary>Gets the most operations that one evaluation of a PostScript calculator function runs (default 100,000). On excess: the function returns the minimum of its range and PS3104 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxType4Operations
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxType4Operations));
            field = value;
        }
    } = 100_000;

    /// <summary>Gets the most ranges of one character map (default 1,000,000). On excess: the remaining ranges are ignored and PS3119 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxCMapRanges
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxCMapRanges));
            field = value;
        }
    } = 1_000_000;

    /// <summary>Gets the most fonts of one import (default 10,000). On excess: a substitute font is used and PS3119 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxFonts
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxFonts));
            field = value;
        }
    } = 10_000;

    /// <summary>Gets the most glyphs of one page (default 2,000,000). On excess: the page is truncated and PS3119 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxGlyphsPerPage
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxGlyphsPerPage));
            field = value;
        }
    } = 2_000_000;

    /// <summary>Gets the most cells of one table candidate (default 10,000). On excess: the candidate is rejected.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is negative.</exception>
    public int MaxTableCells
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 0, nameof(MaxTableCells));
            field = value;
        }
    } = 10_000;

    /// <summary>
    /// Gets the most steps that one page takes to combine paths: to clip them, to unite them and to outline lines (default 50,000,000). A step looks at two edges that lie
    /// side by side; one tenth of the steps is the most for one path. On excess: the path is imported without the clip or the union, and PS3119 is reported.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public long MaxPathStepsPerPage
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxPathStepsPerPage));
            field = value;
        }
    } = 50_000_000;

    /// <summary>Gets one limit as the <see cref="ImportLimit"/> that a <see cref="LimitGuard"/> checks: its name, its value and what happens on excess.</summary>
    /// <param name="limit">The limit, as an <see cref="Int32"/> value of <see cref="PdfLimitKind"/>.</param>
    /// <value>The limit rule.</value>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is not a member of <see cref="PdfLimitKind"/>.</exception>
    public ImportLimit this[PdfLimitKind limit]
    {
        get
        {
            return limit switch
            {
                PdfLimitKind.MaxFileBytes => Rule(nameof(MaxFileBytes), MaxFileBytes, LimitAction.Fail),
                PdfLimitKind.MaxObjects => Rule(nameof(MaxObjects), MaxObjects, LimitAction.Fail),
                PdfLimitKind.MaxXrefSections => Rule(nameof(MaxXrefSections), MaxXrefSections, LimitAction.Clamp, s_ps3119),
                PdfLimitKind.MaxTrailerScanBytes => Rule(nameof(MaxTrailerScanBytes), MaxTrailerScanBytes, LimitAction.Clamp),
                PdfLimitKind.MaxRepairScanBytes => Rule(nameof(MaxRepairScanBytes), MaxRepairScanBytes, LimitAction.Fail),
                PdfLimitKind.MaxObjectNesting => Rule(nameof(MaxObjectNesting), MaxObjectNesting, LimitAction.Clamp, s_ps3119),
                PdfLimitKind.MaxStringBytes => Rule(nameof(MaxStringBytes), MaxStringBytes, LimitAction.Clamp, s_ps3119),
                PdfLimitKind.MaxStreamDecodedBytes => Rule(nameof(MaxStreamDecodedBytes), MaxStreamDecodedBytes, LimitAction.Clamp, s_ps3119),
                PdfLimitKind.MaxTotalDecodedBytes => Rule(nameof(MaxTotalDecodedBytes), MaxTotalDecodedBytes, LimitAction.Fail),
                PdfLimitKind.MaxDecompressionRatio => Rule(nameof(MaxDecompressionRatio), MaxDecompressionRatio, LimitAction.Clamp, s_ps3119),
                PdfLimitKind.MaxObjectStreamObjects => Rule(nameof(MaxObjectStreamObjects), MaxObjectStreamObjects, LimitAction.Clamp, s_ps3119),
                PdfLimitKind.MaxPages => Rule(nameof(MaxPages), MaxPages, LimitAction.Fail),
                PdfLimitKind.MaxPageTreeNodes => Rule(nameof(MaxPageTreeNodes), MaxPageTreeNodes, LimitAction.Fail),
                PdfLimitKind.MaxOperatorsPerPage => Rule(nameof(MaxOperatorsPerPage), MaxOperatorsPerPage, LimitAction.Clamp, s_ps3119),
                PdfLimitKind.MaxGraphicsStateDepth => Rule(nameof(MaxGraphicsStateDepth), MaxGraphicsStateDepth, LimitAction.Clamp, s_ps3119),
                PdfLimitKind.MaxFormDepth => Rule(nameof(MaxFormDepth), MaxFormDepth, LimitAction.Clamp, s_ps3119),
                PdfLimitKind.MaxType3Depth => Rule(nameof(MaxType3Depth), MaxType3Depth, LimitAction.Clamp, s_ps3119),
                PdfLimitKind.MaxPatternDepth => Rule(nameof(MaxPatternDepth), MaxPatternDepth, LimitAction.Clamp, s_ps3119),
                PdfLimitKind.MaxImagePixels => Rule(nameof(MaxImagePixels), MaxImagePixels, LimitAction.Clamp, s_ps3119),
                PdfLimitKind.MaxFunctionSamples => Rule(nameof(MaxFunctionSamples), MaxFunctionSamples, LimitAction.Clamp, s_ps3104),
                PdfLimitKind.MaxType4Operations => Rule(nameof(MaxType4Operations), MaxType4Operations, LimitAction.Clamp, s_ps3104),
                PdfLimitKind.MaxCMapRanges => Rule(nameof(MaxCMapRanges), MaxCMapRanges, LimitAction.Clamp, s_ps3119),
                PdfLimitKind.MaxFonts => Rule(nameof(MaxFonts), MaxFonts, LimitAction.Clamp, s_ps3119),
                PdfLimitKind.MaxGlyphsPerPage => Rule(nameof(MaxGlyphsPerPage), MaxGlyphsPerPage, LimitAction.Clamp, s_ps3119),
                PdfLimitKind.MaxTableCells => Rule(nameof(MaxTableCells), MaxTableCells, LimitAction.Clamp),
                PdfLimitKind.MaxPathStepsPerPage => Rule(nameof(MaxPathStepsPerPage), MaxPathStepsPerPage, LimitAction.Clamp, s_ps3119),
                _ => throw new ArgumentOutOfRangeException(nameof(limit), limit, "The value is not a limit of PdfImportLimits."),
            };
        }
    }

    private static ImportLimit Rule(string name, long value, LimitAction onExcess, DiagnosticCode report = default)
    {
        return new ImportLimit(new LimitId(nameof(PdfImportLimits) + "." + name), value, onExcess, report);
    }
}

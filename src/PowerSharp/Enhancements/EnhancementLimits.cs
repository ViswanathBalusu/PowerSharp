// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Enhancements;

/// <summary>
/// The limits of the enhancements of spec 40 (spec 40 section 8, FR-ENH-400, FR-ENH-401, FR-ENH-405 to FR-ENH-409): template binding, Markdown import,
/// deck diff and merge, deck-as-code, XLIFF, content provenance manifests and the render cache. Every enhancement reads untrusted input (a template and its
/// data, a Markdown document, a folder, an XLIFF file, a manifest), so each one takes its bounds from this one record and enforces them before it allocates.
/// </summary>
/// <remarks>
/// <para>
/// The record composes the limits of chapter 05: <see cref="Resources"/> holds the <see cref="ResourceLimits"/> of the operation (package, XML, image and time
/// limits), and the enhancement limits sit beside them, so one value configures both. The catalog of spec 05 section 8.1 and its generated
/// <see cref="ResourceLimits"/> belong to <c>PowerSharp.Primitives</c> and do not list these limits, which is why they are properties of this record and
/// not of <see cref="ResourceLimits"/>. Each limit has a stable <see cref="LimitId"/> name (the name of its property), which appears in
/// <see cref="ResourceLimitExceededException"/>, in diagnostics and in <see cref="Get"/> (FR-DIA-136). The names of the limits that the features already
/// report (<c>MaxBindingNestingDepth</c>, <c>MaxMarkdownInputLength</c>, <c>MaxMarkdownBlockDepth</c> and <c>MaxMarkdownInlineDepth</c>) are kept.
/// </para>
/// <para>
/// The defaults are those of spec 40 section 8 where it states a value, and those of the backlog tasks of the features where it does not (each property
/// names its source). The record is immutable: callers customize a copy with an object initializer or a <see langword="with"/> expression. Every property
/// rejects a value below 1 when it is set, so no limit can switch a bound off; <see cref="Validate"/> also checks <see cref="Resources"/>.
/// </para>
/// </remarks>
public sealed record EnhancementLimits
{
    /// <summary>The default for <see cref="MaxGeneratedParagraphs"/> (FR-ENH-400).</summary>
    public const int DefaultMaxGeneratedParagraphs = 10_000;

    /// <summary>The default for <see cref="MaxGeneratedSlides"/> (FR-ENH-400).</summary>
    public const int DefaultMaxGeneratedSlides = 1_000;

    /// <summary>The default for <see cref="MaxBindingNestingDepth"/> (FR-ENH-400).</summary>
    public const int DefaultMaxBindingNestingDepth = 16;

    /// <summary>The default for <see cref="MaxMarkdownInputLength"/>: 10 Mi UTF-16 code units (T40.10.06).</summary>
    public const int DefaultMaxMarkdownInputLength = 10 * 1024 * 1024;

    /// <summary>The default for <see cref="MaxMarkdownBlockDepth"/> (T40.10.06).</summary>
    public const int DefaultMaxMarkdownBlockDepth = 64;

    /// <summary>The default for <see cref="MaxMarkdownInlineDepth"/> (T40.10.06).</summary>
    public const int DefaultMaxMarkdownInlineDepth = 64;

    /// <summary>The default for <see cref="MaxMarkdownTableColumns"/>.</summary>
    public const int DefaultMaxMarkdownTableColumns = 1_000;

    /// <summary>The default for <see cref="MaxMarkdownSlides"/>; spec 40 requires the bound (FR-ENH-401) and names no value, so it equals <see cref="DefaultMaxGeneratedSlides"/>.</summary>
    public const int DefaultMaxMarkdownSlides = 1_000;

    /// <summary>The default for <see cref="MaxDiffSlides"/> (FR-ENH-405).</summary>
    public const int DefaultMaxDiffSlides = 2_000;

    /// <summary>The default for <see cref="MaxDiffShapesPerSlidePair"/> (FR-ENH-405).</summary>
    public const int DefaultMaxDiffShapesPerSlidePair = 10_000;

    /// <summary>The default for <see cref="MaxDiffSimilarityCells"/> (FR-ENH-405).</summary>
    public const long DefaultMaxDiffSimilarityCells = 1_000_000;

    /// <summary>The default for <see cref="MaxDeckAsCodeFiles"/> (T40.02.05).</summary>
    public const int DefaultMaxDeckAsCodeFiles = 10_000;

    /// <summary>The default for <see cref="MaxDeckAsCodeFileBytes"/>: 64 MiB (T40.02.05).</summary>
    public const long DefaultMaxDeckAsCodeFileBytes = 64L * 1024 * 1024;

    /// <summary>The default for <see cref="MaxXliffUnits"/> (T40.19.04).</summary>
    public const int DefaultMaxXliffUnits = 200_000;

    /// <summary>The default for <see cref="MaxXliffInlineNestingDepth"/> (T40.19.04).</summary>
    public const int DefaultMaxXliffInlineNestingDepth = 32;

    /// <summary>The default for <see cref="MaxManifestBytes"/>: 16 MiB (FR-ENH-408).</summary>
    public const long DefaultMaxManifestBytes = 16L * 1024 * 1024;

    /// <summary>The default for <see cref="MaxJumbfNestingDepth"/>.</summary>
    public const int DefaultMaxJumbfNestingDepth = 32;

    /// <summary>The default for <see cref="MaxJumbfBoxCount"/>.</summary>
    public const int DefaultMaxJumbfBoxCount = 1_000_000;

    /// <summary>The default for <see cref="MaxCborNestingDepth"/>.</summary>
    public const int DefaultMaxCborNestingDepth = 32;

    /// <summary>The default for <see cref="MaxCborItems"/>.</summary>
    public const int DefaultMaxCborItems = 1_000_000;

    /// <summary>The default for <see cref="MaxRenderCacheBytes"/>: 256 MiB (FR-ENH-409).</summary>
    public const long DefaultMaxRenderCacheBytes = 256L * 1024 * 1024;

    /// <summary>Gets the limits with the defaults of spec 40 section 8 and the <see cref="ResourceLimits"/> of the <c>Server</c> preset.</summary>
    public static EnhancementLimits Default { get; } = new();

    /// <summary>
    /// Gets the limits of chapter 05 that the enhancements share with every other operation: package size, XML depth, image pixels, external resources and
    /// time (spec 05 section 8.1). The default is <c>new ResourceLimits()</c>, which equals <see cref="ResourceLimits.Server"/> (FR-DIA-131).
    /// </summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public ResourceLimits Resources
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Resources));
            field = value;
        }
    } = new();

    // Template binding (EN-03, FR-ENH-400).

    /// <summary>Gets the most paragraphs that one binding generates (default 10,000). On excess binding fails with <c>PSA4002</c>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxGeneratedParagraphs
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxGeneratedParagraphs));
            field = value;
        }
    } = DefaultMaxGeneratedParagraphs;

    /// <summary>Gets the most slides that one binding generates (default 1,000). On excess binding fails with <c>PSA4002</c>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxGeneratedSlides
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxGeneratedSlides));
            field = value;
        }
    } = DefaultMaxGeneratedSlides;

    /// <summary>Gets the deepest nesting of <c>#each</c> and <c>#if</c> blocks in a template (default 16). On excess binding fails with <c>PSA4002</c>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxBindingNestingDepth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxBindingNestingDepth));
            field = value;
        }
    } = DefaultMaxBindingNestingDepth;

    // Markdown to deck (EN-04, FR-ENH-401).

    /// <summary>Gets the longest Markdown source, in UTF-16 code units, that import reads (default 10 Mi). A longer source fails before it is read.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxMarkdownInputLength
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxMarkdownInputLength));
            field = value;
        }
    } = DefaultMaxMarkdownInputLength;

    /// <summary>Gets the deepest nesting of Markdown container blocks (block quotes, lists and list items; default 64).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxMarkdownBlockDepth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxMarkdownBlockDepth));
            field = value;
        }
    } = DefaultMaxMarkdownBlockDepth;

    /// <summary>Gets the deepest nesting of Markdown inline containers in one paragraph, heading or table cell (default 64).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxMarkdownInlineDepth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxMarkdownInlineDepth));
            field = value;
        }
    } = DefaultMaxMarkdownInlineDepth;

    /// <summary>Gets the most columns of a Markdown table (default 1,000). A header and delimiter row with more columns stays a paragraph.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxMarkdownTableColumns
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxMarkdownTableColumns));
            field = value;
        }
    } = DefaultMaxMarkdownTableColumns;

    /// <summary>Gets the most slides that one Markdown import generates (default 1,000).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxMarkdownSlides
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxMarkdownSlides));
            field = value;
        }
    } = DefaultMaxMarkdownSlides;

    // Diff and merge (EN-01, FR-ENH-405).

    /// <summary>Gets the most slides per deck that diff and merge compare (default 2,000). Beyond it they match by ID only and report <c>PS4001</c>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxDiffSlides
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxDiffSlides));
            field = value;
        }
    } = DefaultMaxDiffSlides;

    /// <summary>Gets the most shapes per slide pair that diff compares (default 10,000). Beyond it diff matches by ID only and reports <c>PS4001</c>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxDiffShapesPerSlidePair
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxDiffShapesPerSlidePair));
            field = value;
        }
    } = DefaultMaxDiffShapesPerSlidePair;

    /// <summary>Gets the most cells of the similarity matrix that diff computes (default 1,000,000). Beyond it diff matches by ID only and reports <c>PS4001</c>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public long MaxDiffSimilarityCells
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1L, nameof(MaxDiffSimilarityCells));
            field = value;
        }
    } = DefaultMaxDiffSimilarityCells;

    // Deck-as-code (EN-02, FR-ENH-406).

    /// <summary>Gets the most files that deck-as-code import reads from a folder (default 10,000).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxDeckAsCodeFiles
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxDeckAsCodeFiles));
            field = value;
        }
    } = DefaultMaxDeckAsCodeFiles;

    /// <summary>Gets the most bytes of one JSON file that deck-as-code import reads (default 64 MiB).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public long MaxDeckAsCodeFileBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1L, nameof(MaxDeckAsCodeFileBytes));
            field = value;
        }
    } = DefaultMaxDeckAsCodeFileBytes;

    // Localization (EN-08, FR-ENH-407).

    /// <summary>Gets the most translation units that XLIFF export and import handle (default 200,000).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxXliffUnits
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxXliffUnits));
            field = value;
        }
    } = DefaultMaxXliffUnits;

    /// <summary>Gets the deepest nesting of inline codes in one XLIFF segment (default 32).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxXliffInlineNestingDepth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxXliffInlineNestingDepth));
            field = value;
        }
    } = DefaultMaxXliffInlineNestingDepth;

    // Content provenance (EN-09, FR-ENH-408).

    /// <summary>Gets the most bytes of one C2PA manifest that is read (default 16 MiB). A larger manifest is an invalid result, not an exception.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public long MaxManifestBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1L, nameof(MaxManifestBytes));
            field = value;
        }
    } = DefaultMaxManifestBytes;

    /// <summary>Gets the deepest nesting of JUMBF superboxes (default 32).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxJumbfNestingDepth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxJumbfNestingDepth));
            field = value;
        }
    } = DefaultMaxJumbfNestingDepth;

    /// <summary>Gets the most JUMBF boxes in one manifest (default 1,000,000).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxJumbfBoxCount
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxJumbfBoxCount));
            field = value;
        }
    } = DefaultMaxJumbfBoxCount;

    /// <summary>Gets the deepest nesting of CBOR arrays, maps and tags (default 32).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxCborNestingDepth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxCborNestingDepth));
            field = value;
        }
    } = DefaultMaxCborNestingDepth;

    /// <summary>Gets the most CBOR data items in one manifest (default 1,000,000).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxCborItems
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxCborItems));
            field = value;
        }
    } = DefaultMaxCborItems;

    // Render cache (EN-18, FR-ENH-409).

    /// <summary>Gets the most bytes of memory that the render cache holds (default 256 MiB). The cache evicts the least recently used entries beyond it.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public long MaxRenderCacheBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1L, nameof(MaxRenderCacheBytes));
            field = value;
        }
    } = DefaultMaxRenderCacheBytes;

    /// <summary>Gets the value of an enhancement limit by its identifier, for tooling and diagnostics (the counterpart of <c>ResourceLimits.Get</c>).</summary>
    /// <param name="id">The identifier of the limit: the name of its property, for example <c>MaxXliffUnits</c>.</param>
    /// <returns>The configured value, in the unit of the limit (items, levels of nesting, characters or bytes).</returns>
    /// <exception cref="ArgumentException"><paramref name="id"/> does not name an enhancement limit.</exception>
    public long Get(LimitId id)
    {
        return id.Name switch
        {
            nameof(MaxGeneratedParagraphs) => MaxGeneratedParagraphs,
            nameof(MaxGeneratedSlides) => MaxGeneratedSlides,
            nameof(MaxBindingNestingDepth) => MaxBindingNestingDepth,
            nameof(MaxMarkdownInputLength) => MaxMarkdownInputLength,
            nameof(MaxMarkdownBlockDepth) => MaxMarkdownBlockDepth,
            nameof(MaxMarkdownInlineDepth) => MaxMarkdownInlineDepth,
            nameof(MaxMarkdownTableColumns) => MaxMarkdownTableColumns,
            nameof(MaxMarkdownSlides) => MaxMarkdownSlides,
            nameof(MaxDiffSlides) => MaxDiffSlides,
            nameof(MaxDiffShapesPerSlidePair) => MaxDiffShapesPerSlidePair,
            nameof(MaxDiffSimilarityCells) => MaxDiffSimilarityCells,
            nameof(MaxDeckAsCodeFiles) => MaxDeckAsCodeFiles,
            nameof(MaxDeckAsCodeFileBytes) => MaxDeckAsCodeFileBytes,
            nameof(MaxXliffUnits) => MaxXliffUnits,
            nameof(MaxXliffInlineNestingDepth) => MaxXliffInlineNestingDepth,
            nameof(MaxManifestBytes) => MaxManifestBytes,
            nameof(MaxJumbfNestingDepth) => MaxJumbfNestingDepth,
            nameof(MaxJumbfBoxCount) => MaxJumbfBoxCount,
            nameof(MaxCborNestingDepth) => MaxCborNestingDepth,
            nameof(MaxCborItems) => MaxCborItems,
            nameof(MaxRenderCacheBytes) => MaxRenderCacheBytes,
            _ => throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"'{id.Name}' is not an enhancement limit."),
                nameof(id)),
        };
    }

    /// <summary>Checks the limits.</summary>
    /// <remarks>
    /// Every enhancement limit already rejects a value below 1 when it is set, so this checks what a setter cannot: <see cref="Resources"/>, with the
    /// rules of <see cref="ResourceLimits.Validate"/> (FR-DIA-133). Call it once when the options of an operation are accepted.
    /// </remarks>
    /// <exception cref="ArgumentException"><see cref="Resources"/> is invalid; <see cref="ArgumentException.ParamName"/> is the name of its limit.</exception>
    public void Validate()
    {
        Resources.Validate();
    }
}

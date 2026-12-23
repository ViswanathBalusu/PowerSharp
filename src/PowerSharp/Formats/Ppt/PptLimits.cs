// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Formats.Ppt;

/// <summary>
/// The bounds of PowerPoint 97-2003 binary I/O (spec 22 section 8.1, FR-PPT-015, FR-PPT-430, FR-PPT-431): how deep records nest, how many
/// there are, how many edits, persist objects, shapes and entries a file may hold, and how large a decompressed payload may grow. A file
/// that exceeds one of them stops with <see cref="ResourceLimitExceededException"/> (PS0511) naming the limit, so that a hostile or broken
/// file cannot exhaust memory, the stack or time.
/// </summary>
/// <remarks>
/// <para>
/// A new instance carries the defaults of FR-PPT-430, which are the <c>Server</c> values of the catalog of spec 05 section 8.1 where the
/// catalog has the limit. <see cref="From(ResourceLimits)"/> takes the limits that the catalog has too (<c>MaxRecordDepth</c>,
/// <c>MaxGroupDepth</c>, <c>MaxTimingNodes</c>, <c>MaxShapesPerSlide</c> as the shapes of one drawing, and <c>MaxTextLength</c> as the
/// characters of one text atom) from the limits of the operation, so that the <c>Untrusted</c> and <c>TrustedDesktop</c> presets bound
/// PPT loading like every other format; the other limits are registered by chapter 22 only and keep their defaults. The record is
/// immutable: callers customize a copy with a <see langword="with"/> expression, and <see cref="Validate"/> checks the result.
/// </para>
/// <para>
/// The limit identifiers (<see cref="RecordDepthId"/> and the others) carry the name of the property, as the identifiers of
/// <see cref="ResourceLimits"/> do. The three that the catalog has are its members; the others are registered here.
/// <see cref="Require"/> is the one place that turns an observed value above a limit into the exception, and
/// <see cref="TryGetBufferLength"/> is the check that comes before every allocation from a length field of the file (FR-PPT-431).
/// </para>
/// </remarks>
internal sealed record PptLimits
{
    /// <summary>The default for <see cref="MaxRecordDepth"/>.</summary>
    internal const int DefaultMaxRecordDepth = 64;

    /// <summary>The default for <see cref="MaxRecordCount"/>.</summary>
    internal const int DefaultMaxRecordCount = 5_000_000;

    /// <summary>The default for <see cref="MaxUserEdits"/>.</summary>
    internal const int DefaultMaxUserEdits = 4096;

    /// <summary>The default for <see cref="MaxPersistObjects"/>: the largest 20-bit persist identifier.</summary>
    internal const int DefaultMaxPersistObjects = 1_048_575;

    /// <summary>The default for <see cref="MaxTextAtomCharacters"/>: 16 Mi.</summary>
    internal const int DefaultMaxTextAtomCharacters = 16_777_216;

    /// <summary>The default for <see cref="MaxShapesPerDrawing"/>.</summary>
    internal const int DefaultMaxShapesPerDrawing = 100_000;

    /// <summary>The default for <see cref="MaxGroupDepth"/>.</summary>
    internal const int DefaultMaxGroupDepth = 64;

    /// <summary>The default for <see cref="MaxBlipEntries"/>.</summary>
    internal const int DefaultMaxBlipEntries = 65_535;

    /// <summary>The default for <see cref="MaxDecompressedBlobBytes"/>: 1 GiB.</summary>
    internal const long DefaultMaxDecompressedBlobBytes = 1L << 30;

    /// <summary>The default for <see cref="MaxZlibExpansionRatio"/>: 1000 to 1.</summary>
    internal const int DefaultMaxZlibExpansionRatio = 1000;

    /// <summary>The default for <see cref="MaxTimingNodesPerSlide"/>.</summary>
    internal const int DefaultMaxTimingNodesPerSlide = 100_000;

    /// <summary>The default for <see cref="MaxTimingDepth"/>.</summary>
    internal const int DefaultMaxTimingDepth = 32;

    /// <summary>The default for <see cref="MaxPropertiesPerPropertySet"/>.</summary>
    internal const int DefaultMaxPropertiesPerPropertySet = 10_000;

    /// <summary>Gets the identifier of <see cref="MaxRecordDepth"/>, which is the <c>MaxRecordDepth</c> of the catalog.</summary>
    internal static LimitId RecordDepthId => LimitIds.MaxRecordDepth;

    /// <summary>Gets the identifier of <see cref="MaxRecordCount"/>.</summary>
    internal static LimitId RecordCountId { get; } = new("MaxRecordCount");

    /// <summary>Gets the identifier of <see cref="MaxUserEdits"/>.</summary>
    internal static LimitId UserEditsId { get; } = new("MaxUserEdits");

    /// <summary>Gets the identifier of <see cref="MaxPersistObjects"/>.</summary>
    internal static LimitId PersistObjectsId { get; } = new("MaxPersistObjects");

    /// <summary>Gets the identifier of <see cref="MaxTextAtomCharacters"/>.</summary>
    internal static LimitId TextAtomCharactersId { get; } = new("MaxTextAtomCharacters");

    /// <summary>Gets the identifier of <see cref="MaxShapesPerDrawing"/>.</summary>
    internal static LimitId ShapesPerDrawingId { get; } = new("MaxShapesPerDrawing");

    /// <summary>Gets the identifier of <see cref="MaxGroupDepth"/>, which is the <c>MaxGroupDepth</c> of the catalog.</summary>
    internal static LimitId GroupDepthId => LimitIds.MaxGroupDepth;

    /// <summary>Gets the identifier of <see cref="MaxBlipEntries"/>.</summary>
    internal static LimitId BlipEntriesId { get; } = new("MaxBlipEntries");

    /// <summary>Gets the identifier of <see cref="MaxDecompressedBlobBytes"/>.</summary>
    internal static LimitId DecompressedBlobBytesId { get; } = new("MaxDecompressedBlobBytes");

    /// <summary>Gets the identifier of <see cref="MaxZlibExpansionRatio"/>.</summary>
    internal static LimitId ZlibExpansionRatioId { get; } = new("MaxZlibExpansionRatio");

    /// <summary>Gets the identifier of <see cref="MaxTimingNodesPerSlide"/>, which is the <c>MaxTimingNodes</c> of the catalog.</summary>
    internal static LimitId TimingNodesId => LimitIds.MaxTimingNodes;

    /// <summary>Gets the identifier of <see cref="MaxTimingDepth"/>.</summary>
    internal static LimitId TimingDepthId { get; } = new("MaxTimingDepth");

    /// <summary>Gets the identifier of <see cref="MaxPropertiesPerPropertySet"/>.</summary>
    internal static LimitId PropertiesPerPropertySetId { get; } = new("MaxPropertiesPerPropertySet");

    /// <summary>Gets the limits with their defaults (FR-PPT-430).</summary>
    internal static PptLimits Default { get; } = new();

    /// <summary>
    /// Gets the deepest container nesting (default 64): a record that has <see cref="MaxRecordDepth"/> enclosing containers above it is
    /// at depth <c>MaxRecordDepth + 1</c> and is refused (FR-PPT-015).
    /// </summary>
    internal int MaxRecordDepth { get; init; } = DefaultMaxRecordDepth;

    /// <summary>Gets the most records one record reader may read (default 5,000,000; FR-PPT-015).</summary>
    internal int MaxRecordCount { get; init; } = DefaultMaxRecordCount;

    /// <summary>Gets the most user edits that the edit chain walk follows (default 4096; FR-PPT-022).</summary>
    internal int MaxUserEdits { get; init; } = DefaultMaxUserEdits;

    /// <summary>Gets the most persist objects of the persist directory (default 1,048,575).</summary>
    internal int MaxPersistObjects { get; init; } = DefaultMaxPersistObjects;

    /// <summary>Gets the most characters of one text atom (default 16,777,216).</summary>
    internal int MaxTextAtomCharacters { get; init; } = DefaultMaxTextAtomCharacters;

    /// <summary>Gets the most shapes of one drawing (default 100,000).</summary>
    internal int MaxShapesPerDrawing { get; init; } = DefaultMaxShapesPerDrawing;

    /// <summary>Gets the deepest nesting of group shapes (default 64).</summary>
    internal int MaxGroupDepth { get; init; } = DefaultMaxGroupDepth;

    /// <summary>Gets the most entries of a BLIP store (default 65,535).</summary>
    internal int MaxBlipEntries { get; init; } = DefaultMaxBlipEntries;

    /// <summary>Gets the most bytes one blob may decompress to (default 1 GiB; FR-PPT-432).</summary>
    internal long MaxDecompressedBlobBytes { get; init; } = DefaultMaxDecompressedBlobBytes;

    /// <summary>Gets the largest ratio of decompressed to compressed size of a ZLIB stream (default 1000; FR-PPT-432).</summary>
    internal int MaxZlibExpansionRatio { get; init; } = DefaultMaxZlibExpansionRatio;

    /// <summary>Gets the most timing nodes of one slide (default 100,000).</summary>
    internal int MaxTimingNodesPerSlide { get; init; } = DefaultMaxTimingNodesPerSlide;

    /// <summary>Gets the deepest nesting of timing nodes (default 32).</summary>
    internal int MaxTimingDepth { get; init; } = DefaultMaxTimingDepth;

    /// <summary>Gets the most properties of one property set (default 10,000).</summary>
    internal int MaxPropertiesPerPropertySet { get; init; } = DefaultMaxPropertiesPerPropertySet;

    /// <summary>Gets the most guides of one custom geometry (the <c>MaxGeometryGuides</c> of the catalog).</summary>
    internal int MaxGeometryGuides { get; init; } = Saturate(ResourceLimits.Server.MaxGeometryGuides);

    /// <summary>Gets the most path commands of one custom geometry (the <c>MaxGeometryPathCommands</c> of the catalog).</summary>
    internal int MaxGeometryPathCommands { get; init; } = Saturate(ResourceLimits.Server.MaxGeometryPathCommands);

    /// <summary>Gets the most paths of one custom geometry (the <c>MaxGeometryPaths</c> of the catalog).</summary>
    internal int MaxGeometryPaths { get; init; } = Saturate(ResourceLimits.Server.MaxGeometryPaths);

    /// <summary>Gets the most connection sites of one custom geometry (the <c>MaxGeometryConnectionSites</c> of the catalog).</summary>
    internal int MaxGeometryConnectionSites { get; init; } = Saturate(ResourceLimits.Server.MaxGeometryConnectionSites);

    /// <summary>Gets the most adjust handles of one custom geometry (the <c>MaxGeometryHandles</c> of the catalog).</summary>
    internal int MaxGeometryHandles { get; init; } = Saturate(ResourceLimits.Server.MaxGeometryHandles);

    /// <summary>
    /// Takes the limits that the catalog of spec 05 has from the limits of an operation and leaves the others at their defaults: record
    /// depth, group depth, timing nodes per slide, shapes per drawing (<c>MaxShapesPerSlide</c>), the five of custom geometry and characters per
    /// text atom (<c>MaxTextLength</c>, saturated at <see cref="int.MaxValue"/>).
    /// </summary>
    /// <param name="limits">The limits of the operation.</param>
    /// <returns>The PPT limits; the result of <see cref="Validate"/> is not checked.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
    internal static PptLimits From(ResourceLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        return new PptLimits
        {
            MaxRecordDepth = limits.MaxRecordDepth,
            MaxGroupDepth = limits.MaxGroupDepth,
            MaxTimingNodesPerSlide = Saturate(limits.MaxTimingNodes),
            MaxShapesPerDrawing = Saturate(limits.MaxShapesPerSlide),
            MaxTextAtomCharacters = Saturate(limits.MaxTextLength),
            MaxGeometryGuides = Saturate(limits.MaxGeometryGuides),
            MaxGeometryPathCommands = Saturate(limits.MaxGeometryPathCommands),
            MaxGeometryPaths = Saturate(limits.MaxGeometryPaths),
            MaxGeometryConnectionSites = Saturate(limits.MaxGeometryConnectionSites),
            MaxGeometryHandles = Saturate(limits.MaxGeometryHandles),
        };
    }

    /// <summary>Checks the limits: every one must be greater than zero, and <see cref="MaxZlibExpansionRatio"/> at least 1.</summary>
    /// <exception cref="ArgumentException">A limit is invalid; <see cref="ArgumentException.ParamName"/> is its name.</exception>
    internal void Validate()
    {
        RequirePositive(MaxRecordDepth, nameof(MaxRecordDepth));
        RequirePositive(MaxRecordCount, nameof(MaxRecordCount));
        RequirePositive(MaxUserEdits, nameof(MaxUserEdits));
        RequirePositive(MaxPersistObjects, nameof(MaxPersistObjects));
        RequirePositive(MaxTextAtomCharacters, nameof(MaxTextAtomCharacters));
        RequirePositive(MaxShapesPerDrawing, nameof(MaxShapesPerDrawing));
        RequirePositive(MaxGroupDepth, nameof(MaxGroupDepth));
        RequirePositive(MaxBlipEntries, nameof(MaxBlipEntries));
        RequirePositive(MaxDecompressedBlobBytes, nameof(MaxDecompressedBlobBytes));
        RequirePositive(MaxZlibExpansionRatio, nameof(MaxZlibExpansionRatio));
        RequirePositive(MaxTimingNodesPerSlide, nameof(MaxTimingNodesPerSlide));
        RequirePositive(MaxTimingDepth, nameof(MaxTimingDepth));
        RequirePositive(MaxPropertiesPerPropertySet, nameof(MaxPropertiesPerPropertySet));
    }

    /// <summary>
    /// Stops the load when an observed value is above a limit: reports PS0511 and throws <see cref="ResourceLimitExceededException"/> naming
    /// the limit (FR-PPT-015, FR-PPT-430).
    /// </summary>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <param name="limit">The limit.</param>
    /// <param name="configured">The configured value.</param>
    /// <param name="observed">The value that was observed.</param>
    /// <param name="location">Where it was observed, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException"><paramref name="observed"/> is greater than <paramref name="configured"/>.</exception>
    internal static void Require(DiagnosticsReporter reporter, LimitId limit, long configured, long observed, DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        if (observed > configured)
        {
            reporter.ThrowLimitExceeded(limit, configured, observed, location);
        }
    }

    /// <summary>
    /// Checks a length that the file states before a buffer of that size is allocated (FR-PPT-431): it must lie within the bytes that remain
    /// in the stream, and within the limit for what the buffer holds.
    /// </summary>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <param name="limit">The limit that applies to what the buffer holds.</param>
    /// <param name="configured">The configured value of <paramref name="limit"/>, in the unit of <paramref name="declared"/> (bytes or elements).</param>
    /// <param name="declared">The length the file states (<c>recLen</c>, <c>cbSave</c>, <c>cbSize</c>, a count or a string length).</param>
    /// <param name="remaining">The bytes left in the stream or in the parent from the place the data starts.</param>
    /// <param name="location">Where the length was read, or <see langword="null"/>.</param>
    /// <param name="length">The length as an <see cref="int"/> that is safe to allocate; 0 when the method returns <see langword="false"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the length is safe. <see langword="false"/> when it is negative or reaches beyond <paramref name="remaining"/>
    /// or beyond what an array can hold: the data is damaged, and the caller clamps or skips it with PS2204.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The length lies within the stream but is above <paramref name="configured"/>.</exception>
    internal static bool TryGetBufferLength(
        DiagnosticsReporter reporter,
        LimitId limit,
        long configured,
        long declared,
        long remaining,
        DiagnosticLocation? location,
        out int length)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        length = 0;
        if (declared < 0 || declared > remaining)
        {
            return false;
        }

        Require(reporter, limit, configured, declared, location);
        if (declared > Array.MaxLength)
        {
            return false;
        }

        length = (int)declared;
        return true;
    }

    private static int Saturate(long value)
    {
        return value > int.MaxValue ? int.MaxValue : (int)value;
    }

    private static void RequirePositive(long value, string name)
    {
        if (value <= 0)
        {
            ThrowInvalid(name, string.Create(CultureInfo.InvariantCulture, $"The value must be greater than zero, but is {value}."));
        }
    }

    [DoesNotReturn]
    private static void ThrowInvalid(string name, string message)
    {
        throw new ArgumentException(message, name);
    }
}

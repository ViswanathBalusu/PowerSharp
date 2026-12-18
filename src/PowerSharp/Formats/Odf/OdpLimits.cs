// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Formats.Odf;

/// <summary>
/// The bounds of ODP, OTP and FODP reading (spec 23 section 8.1, FR-ODP-450): how deep subdocuments, style chains, lists and timing trees nest,
/// how many equations, path commands and timing nodes a shape or slide may hold, and how large a base64 payload or a chart table may grow. A file
/// that exceeds one of them stops with <see cref="ResourceLimitExceededException"/> (PS0511) naming the limit, so that a hostile or broken file
/// cannot exhaust memory, the stack or time.
/// </summary>
/// <remarks>
/// <para>
/// A new instance carries the defaults of FR-ODP-450. They are the <c>Server</c> values of the catalog of spec 05 section 8.1 where the catalog has
/// the limit: <see cref="From(ResourceLimits)"/> takes <c>MaxTimingNodes</c> from the limits of the operation, so that the <c>Untrusted</c> and
/// <c>TrustedDesktop</c> presets bound the timing tree of an ODP like that of every other format. The other limits are registered by chapter 23
/// only and keep their defaults. The ZIP and XML limits of FR-ODP-451 are not repeated here: the readers of chapter 06 enforce those of
/// <see cref="ResourceLimits"/> (<c>MaxPackageEntries</c>, <c>MaxTotalUncompressedBytes</c>, <c>MaxCompressionRatio</c>, <c>MaxXmlDepth</c>,
/// <c>MaxXmlAttributesPerElement</c>, <c>MaxXmlNameLength</c>, <c>MaxXmlAttributeValueLength</c>, <c>MaxXmlPartBytes</c>) and raise
/// <see cref="ResourceLimitExceededException"/> for the ODF parts too. The record is immutable: callers customize a copy with a
/// <see langword="with"/> expression, and <see cref="Validate"/> checks the result.
/// </para>
/// <para>
/// The limit identifiers (<see cref="SubdocumentDepthId"/> and the others) carry the name of the property, as the identifiers of
/// <see cref="ResourceLimits"/> do; <see cref="TimingNodesId"/> is the <c>MaxTimingNodes</c> of the catalog. <see cref="Require"/> is the one
/// place that turns an observed value above a limit into the exception, and the <c>Require...</c> methods name the limit that each parse site
/// checks, so that a site cannot take the wrong one.
/// </para>
/// </remarks>
internal sealed record OdpLimits
{
    /// <summary>The default for <see cref="MaxSubdocumentDepth"/>.</summary>
    internal const int DefaultMaxSubdocumentDepth = 4;

    /// <summary>The default for <see cref="MaxStyleChainDepth"/>.</summary>
    internal const int DefaultMaxStyleChainDepth = 64;

    /// <summary>The default for <see cref="MaxEquationsPerShape"/>.</summary>
    internal const int DefaultMaxEquationsPerShape = 1_000;

    /// <summary>The default for <see cref="MaxEnhancedPathCommandsPerShape"/>.</summary>
    internal const int DefaultMaxEnhancedPathCommandsPerShape = 100_000;

    /// <summary>The default for <see cref="MaxSvgPathCommandsPerShape"/>.</summary>
    internal const int DefaultMaxSvgPathCommandsPerShape = 1_000_000;

    /// <summary>The default for <see cref="MaxListNestingDepth"/>.</summary>
    internal const int DefaultMaxListNestingDepth = 10;

    /// <summary>The default for <see cref="MaxTimingNodesPerSlide"/>.</summary>
    internal const long DefaultMaxTimingNodesPerSlide = 100_000;

    /// <summary>The default for <see cref="MaxTimingDepth"/>.</summary>
    internal const int DefaultMaxTimingDepth = 32;

    /// <summary>The default for <see cref="MaxBase64PayloadBytes"/>: 1 GiB.</summary>
    internal const long DefaultMaxBase64PayloadBytes = 1L << 30;

    /// <summary>The default for <see cref="MaxChartTableCells"/>.</summary>
    internal const long DefaultMaxChartTableCells = 1_000_000;

    /// <summary>Gets the identifier of <see cref="MaxSubdocumentDepth"/>.</summary>
    internal static LimitId SubdocumentDepthId { get; } = new("MaxSubdocumentDepth");

    /// <summary>Gets the identifier of <see cref="MaxStyleChainDepth"/>.</summary>
    internal static LimitId StyleChainDepthId { get; } = new("MaxStyleChainDepth");

    /// <summary>Gets the identifier of <see cref="MaxEquationsPerShape"/>.</summary>
    internal static LimitId EquationsPerShapeId { get; } = new("MaxEquationsPerShape");

    /// <summary>Gets the identifier of <see cref="MaxEnhancedPathCommandsPerShape"/>.</summary>
    internal static LimitId EnhancedPathCommandsPerShapeId { get; } = new("MaxEnhancedPathCommandsPerShape");

    /// <summary>Gets the identifier of <see cref="MaxSvgPathCommandsPerShape"/>.</summary>
    internal static LimitId SvgPathCommandsPerShapeId { get; } = new("MaxSvgPathCommandsPerShape");

    /// <summary>Gets the identifier of <see cref="MaxListNestingDepth"/>.</summary>
    internal static LimitId ListNestingDepthId { get; } = new("MaxListNestingDepth");

    /// <summary>Gets the identifier of <see cref="MaxTimingNodesPerSlide"/>, which is the <c>MaxTimingNodes</c> of the catalog.</summary>
    internal static LimitId TimingNodesId => LimitIds.MaxTimingNodes;

    /// <summary>Gets the identifier of <see cref="MaxTimingDepth"/>.</summary>
    internal static LimitId TimingDepthId { get; } = new("MaxTimingDepth");

    /// <summary>Gets the identifier of <see cref="MaxBase64PayloadBytes"/>.</summary>
    internal static LimitId Base64PayloadBytesId { get; } = new("MaxBase64PayloadBytes");

    /// <summary>Gets the identifier of <see cref="MaxChartTableCells"/>.</summary>
    internal static LimitId ChartTableCellsId { get; } = new("MaxChartTableCells");

    /// <summary>Gets the limits with their defaults (FR-ODP-450).</summary>
    internal static OdpLimits Default { get; } = new();

    /// <summary>
    /// Gets the deepest nesting of subdocuments, such as a chart inside a chart (default 4): the subdocument at level
    /// <c>MaxSubdocumentDepth + 1</c> is refused. The document itself is level 0.
    /// </summary>
    internal int MaxSubdocumentDepth { get; init; } = DefaultMaxSubdocumentDepth;

    /// <summary>Gets the longest chain of parent styles that style resolution follows (default 64).</summary>
    internal int MaxStyleChainDepth { get; init; } = DefaultMaxStyleChainDepth;

    /// <summary>Gets the most <c>draw:equation</c> elements of one custom shape (default 1,000).</summary>
    internal int MaxEquationsPerShape { get; init; } = DefaultMaxEquationsPerShape;

    /// <summary>Gets the most commands of the enhanced path of one shape (default 100,000).</summary>
    internal int MaxEnhancedPathCommandsPerShape { get; init; } = DefaultMaxEnhancedPathCommandsPerShape;

    /// <summary>Gets the most commands of the SVG path (<c>svg:d</c>) of one shape (default 1,000,000).</summary>
    internal int MaxSvgPathCommandsPerShape { get; init; } = DefaultMaxSvgPathCommandsPerShape;

    /// <summary>Gets the deepest nesting of <c>text:list</c> elements (default 10).</summary>
    internal int MaxListNestingDepth { get; init; } = DefaultMaxListNestingDepth;

    /// <summary>Gets the most nodes of the animation timing tree of one slide (default 100,000; <c>MaxTimingNodes</c> of the catalog).</summary>
    internal long MaxTimingNodesPerSlide { get; init; } = DefaultMaxTimingNodesPerSlide;

    /// <summary>Gets the deepest nesting of timing nodes (default 32).</summary>
    internal int MaxTimingDepth { get; init; } = DefaultMaxTimingDepth;

    /// <summary>Gets the most bytes that the base64 content of one element may decode to (default 1 GiB).</summary>
    internal long MaxBase64PayloadBytes { get; init; } = DefaultMaxBase64PayloadBytes;

    /// <summary>Gets the most cells of the local table of one chart (default 1,000,000).</summary>
    internal long MaxChartTableCells { get; init; } = DefaultMaxChartTableCells;

    /// <summary>
    /// Takes the limit that the catalog of spec 05 has from the limits of an operation (<c>MaxTimingNodes</c>) and leaves the others at their
    /// defaults.
    /// </summary>
    /// <param name="limits">The limits of the operation.</param>
    /// <returns>The ODP limits; the result of <see cref="Validate"/> is not checked.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
    internal static OdpLimits From(ResourceLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        return new OdpLimits { MaxTimingNodesPerSlide = limits.MaxTimingNodes };
    }

    /// <summary>Checks the limits: every one must be greater than zero.</summary>
    /// <exception cref="ArgumentException">A limit is invalid; <see cref="ArgumentException.ParamName"/> is its name.</exception>
    internal void Validate()
    {
        RequirePositive(MaxSubdocumentDepth, nameof(MaxSubdocumentDepth));
        RequirePositive(MaxStyleChainDepth, nameof(MaxStyleChainDepth));
        RequirePositive(MaxEquationsPerShape, nameof(MaxEquationsPerShape));
        RequirePositive(MaxEnhancedPathCommandsPerShape, nameof(MaxEnhancedPathCommandsPerShape));
        RequirePositive(MaxSvgPathCommandsPerShape, nameof(MaxSvgPathCommandsPerShape));
        RequirePositive(MaxListNestingDepth, nameof(MaxListNestingDepth));
        RequirePositive(MaxTimingNodesPerSlide, nameof(MaxTimingNodesPerSlide));
        RequirePositive(MaxTimingDepth, nameof(MaxTimingDepth));
        RequirePositive(MaxBase64PayloadBytes, nameof(MaxBase64PayloadBytes));
        RequirePositive(MaxChartTableCells, nameof(MaxChartTableCells));
    }

    /// <summary>
    /// Stops the load when an observed value is above a limit: reports PS0511 and throws <see cref="ResourceLimitExceededException"/> naming the
    /// limit (FR-ODP-450).
    /// </summary>
    /// <param name="reporter">The reporter of the operation.</param>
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

    /// <summary>Checks the level of a subdocument that is about to be read (the document itself is level 0).</summary>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <param name="level">The level of the subdocument.</param>
    /// <param name="location">Where the subdocument starts, or <see langword="null"/>.</param>
    /// <exception cref="ResourceLimitExceededException"><paramref name="level"/> is above <see cref="MaxSubdocumentDepth"/>.</exception>
    internal void RequireSubdocumentDepth(DiagnosticsReporter reporter, int level, DiagnosticLocation? location = null)
    {
        Require(reporter, SubdocumentDepthId, MaxSubdocumentDepth, level, location);
    }

    /// <summary>Checks the length of the chain of parent styles that a style resolution has followed.</summary>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <param name="depth">The number of styles in the chain.</param>
    /// <param name="location">Where the chain starts, or <see langword="null"/>.</param>
    /// <exception cref="ResourceLimitExceededException"><paramref name="depth"/> is above <see cref="MaxStyleChainDepth"/>.</exception>
    internal void RequireStyleChainDepth(DiagnosticsReporter reporter, int depth, DiagnosticLocation? location = null)
    {
        Require(reporter, StyleChainDepthId, MaxStyleChainDepth, depth, location);
    }

    /// <summary>Checks the number of equations that one custom shape has collected.</summary>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <param name="count">The number of equations.</param>
    /// <param name="location">Where the equation is, or <see langword="null"/>.</param>
    /// <exception cref="ResourceLimitExceededException"><paramref name="count"/> is above <see cref="MaxEquationsPerShape"/>.</exception>
    internal void RequireEquations(DiagnosticsReporter reporter, long count, DiagnosticLocation? location = null)
    {
        Require(reporter, EquationsPerShapeId, MaxEquationsPerShape, count, location);
    }

    /// <summary>Checks the number of enhanced-path commands that one shape has collected.</summary>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <param name="count">The number of commands.</param>
    /// <param name="location">Where the path is, or <see langword="null"/>.</param>
    /// <exception cref="ResourceLimitExceededException"><paramref name="count"/> is above <see cref="MaxEnhancedPathCommandsPerShape"/>.</exception>
    internal void RequireEnhancedPathCommands(DiagnosticsReporter reporter, long count, DiagnosticLocation? location = null)
    {
        Require(reporter, EnhancedPathCommandsPerShapeId, MaxEnhancedPathCommandsPerShape, count, location);
    }

    /// <summary>Checks the number of SVG path commands that one shape has collected.</summary>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <param name="count">The number of commands.</param>
    /// <param name="location">Where the path is, or <see langword="null"/>.</param>
    /// <exception cref="ResourceLimitExceededException"><paramref name="count"/> is above <see cref="MaxSvgPathCommandsPerShape"/>.</exception>
    internal void RequireSvgPathCommands(DiagnosticsReporter reporter, long count, DiagnosticLocation? location = null)
    {
        Require(reporter, SvgPathCommandsPerShapeId, MaxSvgPathCommandsPerShape, count, location);
    }

    /// <summary>Checks the nesting depth of a <c>text:list</c> (the outermost list is depth 1).</summary>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <param name="depth">The depth.</param>
    /// <param name="location">Where the list is, or <see langword="null"/>.</param>
    /// <exception cref="ResourceLimitExceededException"><paramref name="depth"/> is above <see cref="MaxListNestingDepth"/>.</exception>
    internal void RequireListDepth(DiagnosticsReporter reporter, int depth, DiagnosticLocation? location = null)
    {
        Require(reporter, ListNestingDepthId, MaxListNestingDepth, depth, location);
    }

    /// <summary>Checks the number of timing nodes that one slide has collected.</summary>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <param name="count">The number of nodes.</param>
    /// <param name="location">Where the node is, or <see langword="null"/>.</param>
    /// <exception cref="ResourceLimitExceededException"><paramref name="count"/> is above <see cref="MaxTimingNodesPerSlide"/>.</exception>
    internal void RequireTimingNodes(DiagnosticsReporter reporter, long count, DiagnosticLocation? location = null)
    {
        Require(reporter, TimingNodesId, MaxTimingNodesPerSlide, count, location);
    }

    /// <summary>Checks the nesting depth of a timing node (the root node is depth 1).</summary>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <param name="depth">The depth.</param>
    /// <param name="location">Where the node is, or <see langword="null"/>.</param>
    /// <exception cref="ResourceLimitExceededException"><paramref name="depth"/> is above <see cref="MaxTimingDepth"/>.</exception>
    internal void RequireTimingDepth(DiagnosticsReporter reporter, int depth, DiagnosticLocation? location = null)
    {
        Require(reporter, TimingDepthId, MaxTimingDepth, depth, location);
    }

    /// <summary>Checks the decoded size that the base64 content of one element has reached.</summary>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <param name="bytes">The decoded size in bytes.</param>
    /// <param name="location">Where the element is, or <see langword="null"/>.</param>
    /// <exception cref="ResourceLimitExceededException"><paramref name="bytes"/> is above <see cref="MaxBase64PayloadBytes"/>.</exception>
    internal void RequireBase64Bytes(DiagnosticsReporter reporter, long bytes, DiagnosticLocation? location = null)
    {
        Require(reporter, Base64PayloadBytesId, MaxBase64PayloadBytes, bytes, location);
    }

    /// <summary>Checks the number of cells that the local table of one chart has collected.</summary>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <param name="count">The number of cells.</param>
    /// <param name="location">Where the table is, or <see langword="null"/>.</param>
    /// <exception cref="ResourceLimitExceededException"><paramref name="count"/> is above <see cref="MaxChartTableCells"/>.</exception>
    internal void RequireChartTableCells(DiagnosticsReporter reporter, long count, DiagnosticLocation? location = null)
    {
        Require(reporter, ChartTableCellsId, MaxChartTableCells, count, location);
    }

    /// <summary>
    /// Gets the limit that bounds the decoded size of one base64 payload, and its identifier: <see cref="MaxBase64PayloadBytes"/> or the
    /// <c>MaxEntryUncompressedBytes</c> of the operation, whichever is smaller (the catalog limit when they are equal).
    /// </summary>
    /// <param name="limits">The limits of the operation.</param>
    /// <param name="limit">The identifier of the limit that applies.</param>
    /// <returns>The most bytes that one payload may decode to.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
    internal long GetBase64PayloadBound(ResourceLimits limits, out LimitId limit)
    {
        ArgumentNullException.ThrowIfNull(limits);
        if (MaxBase64PayloadBytes < limits.MaxEntryUncompressedBytes)
        {
            limit = Base64PayloadBytesId;
            return MaxBase64PayloadBytes;
        }

        limit = LimitIds.MaxEntryUncompressedBytes;
        return limits.MaxEntryUncompressedBytes;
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

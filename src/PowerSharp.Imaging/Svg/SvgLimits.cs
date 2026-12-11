// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// The limits that the SVG loader enforces, with the one rule for what happens when one is exceeded (spec 14 section 8.2, section 6.9.11,
/// FR-IMG-500, FR-IMG-703, TR-IMG-013).
/// </summary>
/// <remarks>
/// <para>
/// Exceeding a limit reports PS1416 (once per limit) and then either keeps what was produced or fails, as <see cref="ImageLimits.Action"/>
/// says: <see cref="LimitAction.Clamp"/> (the default) drops the excess (the subtree that is too deep, every element after the last one
/// that is allowed, the document after the characters that entities may produce) and loading goes on with the tree so far;
/// <see cref="LimitAction.Fail"/> throws <see cref="ResourceLimitExceededException"/> naming the limit (PS0511). A limit that leaves
/// nothing to keep (the characters of entities before the root element, the size of the document) always fails.
/// </para>
/// <para>
/// <c>MaxSvgElements</c> and <c>MaxXmlPartBytes</c> are catalog limits of chapter 05 and are named by their <see cref="LimitIds"/>
/// members; <c>MaxSvgDepth</c> and <c>MaxSvgEntityCharacters</c> are registered by chapter 14 only (spec 14 section 8.2) and have no
/// <see cref="ResourceLimits"/> property, so they are named by identifiers that this class holds.
/// </para>
/// </remarks>
internal sealed class SvgLimits
{
    private readonly DiagnosticsReporter _reporter;
    private readonly ImageLimits _limits;

    /// <summary>Initializes the limits of one load.</summary>
    /// <param name="limits">The image limits of the load.</param>
    /// <param name="reporter">The reporter of the load.</param>
    internal SvgLimits(ImageLimits limits, DiagnosticsReporter reporter)
    {
        _limits = limits;
        _reporter = reporter;
    }

    /// <summary>Gets the identifier of <c>MaxSvgDepth</c>, the deepest element nesting (a limit of chapter 14).</summary>
    internal static LimitId DepthId { get; } = new("MaxSvgDepth");

    /// <summary>Gets the identifier of <c>MaxSvgEntityCharacters</c>, the characters that entity expansion may produce (a limit of chapter 14).</summary>
    internal static LimitId EntityCharactersId { get; } = new("MaxSvgEntityCharacters");

    /// <summary>Gets the most elements of one document (<c>MaxSvgElements</c>).</summary>
    internal int MaxElements => _limits.MaxSvgElements;

    /// <summary>Gets the deepest element nesting (<c>MaxSvgDepth</c>).</summary>
    internal int MaxDepth => _limits.MaxSvgDepth;

    /// <summary>Gets the most characters that entity expansion may produce (<c>MaxSvgEntityCharacters</c>).</summary>
    internal long MaxEntityCharacters => _limits.MaxEntityCharacters;

    /// <summary>Gets a value that tells whether exceeding a limit fails the load instead of dropping the excess.</summary>
    internal bool IsStrict => _limits.Action == LimitAction.Fail;

    /// <summary>
    /// Records that a limit was exceeded: reports PS1416 and, for strict limits or when <paramref name="mustFail"/> is set, throws.
    /// A return means that the loader drops the excess and goes on.
    /// </summary>
    /// <param name="id">The limit.</param>
    /// <param name="configured">The configured value.</param>
    /// <param name="observed">The value that was observed, which is above <paramref name="configured"/>.</param>
    /// <param name="location">Where it happened, or <see langword="null"/>.</param>
    /// <param name="mustFail">Whether there is nothing to keep, so that the load fails whatever the action is.</param>
    /// <exception cref="ResourceLimitExceededException">The limits are strict or <paramref name="mustFail"/> is set.</exception>
    internal void Exceeded(LimitId id, long configured, long observed, DiagnosticLocation? location, bool mustFail = false)
    {
        if (_reporter.IsEnabled(DiagnosticDescriptors.ImageLimitReached))
        {
            _reporter.Report(DiagnosticDescriptors.ImageLimitReached, location, deduplicationKey: id.Name);
        }

        if (mustFail || IsStrict)
        {
            _reporter.ThrowLimitExceeded(id, configured, observed, location);
        }
    }

    /// <summary>Refuses the load because of a limit that cannot be clamped, such as the size of the document: reports PS1416 and throws.</summary>
    /// <param name="id">The limit.</param>
    /// <param name="configured">The configured value.</param>
    /// <param name="observed">The value that was observed.</param>
    /// <param name="location">Where it happened, or <see langword="null"/>.</param>
    /// <exception cref="ResourceLimitExceededException">Always.</exception>
    [DoesNotReturn]
    internal void Refuse(LimitId id, long configured, long observed, DiagnosticLocation? location)
    {
        if (_reporter.IsEnabled(DiagnosticDescriptors.ImageLimitReached))
        {
            _reporter.Report(DiagnosticDescriptors.ImageLimitReached, location, deduplicationKey: id.Name);
        }

        _reporter.ThrowLimitExceeded(id, configured, observed, location);
    }
}

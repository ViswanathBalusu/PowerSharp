// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp;

/// <summary>
/// Decides which <see cref="PreservedPayload"/> a writer emits for its target format (T01.05.03, FR-ARC-021, spec 01
/// section 6.4): a payload is emitted only into the format that produced it; any other is dropped, and
/// <c>PS0102 ContentNotConvertible</c> is reported once per payload kind and element name.
/// </summary>
/// <remarks>
/// <para>
/// A policy belongs to one save operation: it remembers which (kind, element name) pairs it has reported, so the same
/// content that occurs on a hundred slides is reported once. The element name is the expanded name of the payload
/// (<c>{namespace}local</c>, or the record name of a binary record), so two kinds of content with the same local name in
/// different namespaces are reported separately. The message names the kind and the name (for a part its content type), never the content. A policy is not thread-safe; a save operation uses it from one thread.
/// </para>
/// <para>
/// A writer for a target that has no preserved format of its own (PDF, SVG, images, HTML, Markdown) passes
/// <see langword="null"/> as the target format and drops every payload.
/// </para>
/// </remarks>
internal sealed class PreservationPolicy
{
    private readonly DiagnosticsReporter _reporter;
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);

    /// <summary>Creates the policy of one save operation.</summary>
    /// <param name="targetFormat">The format that is written, or <see langword="null"/> for a target that keeps no preserved content.</param>
    /// <param name="reporter">Receives <c>PS0102</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    internal PreservationPolicy(PreservedFormat? targetFormat, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        TargetFormat = targetFormat;
        _reporter = reporter;
    }

    /// <summary>Gets the format that is written, or <see langword="null"/> when the target keeps no preserved content.</summary>
    internal PreservedFormat? TargetFormat { get; }

    /// <summary>Gets the number of payloads this policy has dropped.</summary>
    internal int DroppedCount { get; private set; }

    /// <summary>Asks whether a writer emits a payload; a payload of another format is dropped and reported.</summary>
    /// <param name="payload">The payload at the writer's current anchor.</param>
    /// <param name="location">Where the writer is (the part), or <see langword="null"/>; it is shown with <c>PS0102</c>.</param>
    /// <returns><see langword="true"/> when the writer emits the payload.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="payload"/> is <see langword="null"/>.</exception>
    internal bool ShouldEmit(PreservedPayload payload, DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (TargetFormat is { } target && payload.Format == target)
        {
            return true;
        }

        DroppedCount++;
        string key = KeyOf(payload);
        Report(key, payload.Kind.ToString(), NameOf(payload), location);

        return false;
    }

    /// <summary>Drops a part of the source package that the target cannot keep, reporting <c>PS0102</c> once per content type.</summary>
    /// <param name="contentType">The content type of the part.</param>
    /// <param name="location">The part, or <see langword="null"/>.</param>
    internal void DropPart(string contentType, DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(contentType);
        DroppedCount++;
        string key = "Part:" + contentType;
        Report(key, "Part", contentType, location);
    }

    /// <summary>Selects the payloads a writer emits, in their order; the others are dropped and reported.</summary>
    /// <param name="payloads">The payloads of a node, for example the ones at one anchor.</param>
    /// <param name="location">Where the writer is, or <see langword="null"/>.</param>
    /// <returns>The payloads of the target format; empty when there are none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="payloads"/> is <see langword="null"/>.</exception>
    internal IReadOnlyList<PreservedPayload> Select(IEnumerable<PreservedPayload> payloads, DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        var kept = new List<PreservedPayload>();
        foreach (PreservedPayload payload in payloads)
        {
            if (ShouldEmit(payload, location))
            {
                kept.Add(payload);
            }
        }

        return kept;
    }

    // The kind and the name say what was dropped; nothing of the content itself is reported.
    private void Report(string key, string kind, string name, DiagnosticLocation? location)
    {
        if (_reported.Add(key) && _reporter.IsEnabled(DiagnosticDescriptors.ContentNotConvertible))
        {
            _reporter.Report(DiagnosticDescriptors.ContentNotConvertible, location, [new("kind", kind), new("name", MessageText.Sanitize(name))], key);
        }
    }

    private static string KeyOf(PreservedPayload payload)
    {
        return ((int)payload.Kind).ToString(CultureInfo.InvariantCulture) + ":" + payload.Kind + ":" + NameOf(payload);
    }

    private static string NameOf(PreservedPayload payload)
    {
        return payload.NamespaceUri is { Length: > 0 } uri ? "{" + uri + "}" + payload.LocalName : payload.LocalName;
    }
}

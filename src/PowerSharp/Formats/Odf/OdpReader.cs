// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Formats.Odf;

/// <summary>
/// The cancellation points of ODP, OTP and FODP reading that the XML reader does not provide (FR-ODP-455, FR-DIA-190, FR-DIA-191): the reader
/// looks at the signals at once before it starts a page and before it starts a subdocument, and a loop over pieces of one node ticks a text
/// checkpoint.
/// </summary>
/// <remarks>
/// <para>
/// <b>Nodes.</b> FR-ODP-455 asks for a look at least once per 10,000 XML nodes. Every ODF part is read through <c>SafeXml</c> or
/// <c>OdfXmlReaderFactory</c>, whose reader counts the nodes it hands out and looks at the signals every
/// <see cref="CancellationCheckpoint.DefaultInterval"/> (1,024) of them (spec 05 FR-DIA-191), so a loop over <c>XmlReader.Read</c> needs no
/// checkpoint of its own. <c>OdfNoExecutionTests</c> forbids building an XML reader in any other way, which keeps that true.
/// </para>
/// <para>
/// <b>What the reader cannot count.</b> A text node, a base64 payload and an attribute value are one node however large they are, so the loops
/// that copy or decode them in pieces tick a checkpoint themselves: the base64 decoder and <see cref="CreateTextCheckpoint"/>. A single call of
/// <see cref="System.Xml.XmlReader.Skip"/> has no place for a checkpoint; its work is bounded by the XML limits of the operation (the size of the
/// part, the depth and the lengths of names and values).
/// </para>
/// <para>
/// The checkpoints are those of <see cref="OperationScope.CreateCheckpoint"/>: a cancelled caller token raises
/// <see cref="OperationCanceledException"/> whose token is the caller's (FR-DIA-192), a spent <c>MaxDuration</c> raises
/// <see cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"/> with PS0512 (FR-DIA-166), and an abort request of the reporter
/// raises <see cref="PowerSharp.Primitives.Diagnostics.DiagnosticAbortedException"/>. Cleanup is the scope's business: the readers hold no
/// resource that the scope does not release.
/// </para>
/// </remarks>
internal static class OdpReader
{
    /// <summary>The number of pieces of a text node between two looks at the cancellation signals (a piece is a few thousand characters).</summary>
    internal const int TextCheckpointInterval = 16;

    /// <summary>Creates the checkpoint that a loop over the pieces of one text node ticks once per piece.</summary>
    /// <param name="scope">The operation scope.</param>
    /// <returns>A checkpoint that looks at the signals every <see cref="TextCheckpointInterval"/> ticks; it belongs to one loop on one thread and must not be copied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    internal static CancellationCheckpoint CreateTextCheckpoint(OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return scope.CreateCheckpoint(TextCheckpointInterval);
    }

    /// <summary>Looks at the cancellation signals now, before a page (slide or master page) is read or written.</summary>
    /// <param name="scope">The operation scope.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The caller's token is cancelled.</exception>
    internal static void CheckPage(OperationScope scope)
    {
        Check(scope);
    }

    /// <summary>Looks at the cancellation signals now, before a subdocument (an embedded object or chart) is read or written.</summary>
    /// <param name="scope">The operation scope.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The caller's token is cancelled.</exception>
    internal static void CheckSubdocument(OperationScope scope)
    {
        Check(scope);
    }

    private static void Check(OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        scope.CreateCheckpoint(1).Check();
    }
}

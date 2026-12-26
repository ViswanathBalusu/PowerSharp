// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Security.Signatures;

/// <summary>What a caller did to the signatures of a presentation since it was loaded (<see cref="SignatureCollection"/>).</summary>
/// <remarks>
/// It is a node of its own because a request to sign and a removal change no part of the document: <see cref="Formats.Pptx.SourcePartTracker"/> knows the type and marks no part, so that the
/// signatures that stay remain valid. Outside a transaction the changes are not versioned, as before there were operations. In a transaction they are, which is what makes the batch a change
/// that can be undone, and <see cref="PresentationVersion.HasContentChanged"/> leaves them out.
/// </remarks>
internal sealed class SignatureEdits : ModelNode
{
    private SignatureEditState _state = SignatureEditState.Initial;

    /// <summary>Gets the state. It is replaced, never changed.</summary>
    internal SignatureEditState State => _state;

    internal override string DiagnosticName => "the signatures of the presentation";

    /// <summary>Replaces the state.</summary>
    /// <param name="queued">The requests of the next save.</param>
    /// <param name="removals">What was removed of the loaded document.</param>
    internal void Change(ImmutableList<SignatureRequest> queued, SignatureRemovals removals)
    {
        ArgumentNullException.ThrowIfNull(queued);
        ArgumentNullException.ThrowIfNull(removals);
        if (ModelJournal.Find(this, out bool isVersioned) is null || !isVersioned)
        {
            _state = _state with { Queued = queued, Removals = removals };
            return;
        }

        ModelProperty.WillSet(this, ref _state);
        _state = new SignatureEditState(queued, removals);
        OnChanged(ChangeKind.Property);
    }
}

/// <summary>The state of the signatures.</summary>
/// <param name="Queued">The requests of the next save.</param>
/// <param name="Removals">What was removed of the loaded document.</param>
internal sealed record SignatureEditState(ImmutableList<SignatureRequest> Queued, SignatureRemovals Removals)
{
    /// <summary>Gets the state after a load.</summary>
    internal static SignatureEditState Initial { get; } = new([], new SignatureRemovals([], [], false));
}

/// <summary>What was removed of the loaded document.</summary>
/// <param name="Parts">The signature parts of a package.</param>
/// <param name="Places">The places in the list of an OpenDocument or binary file, whose signatures are in no part of their own.</param>
/// <param name="IsCleared">Whether all signatures were removed.</param>
internal sealed record SignatureRemovals(ImmutableHashSet<PartName> Parts, ImmutableHashSet<int> Places, bool IsCleared);

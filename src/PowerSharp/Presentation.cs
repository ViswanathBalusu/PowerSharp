// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The root of the document model: a presentation and everything it owns (spec 01 section 6.1, spec 07 section 3.4).
/// Every <see cref="ModelNode"/> of the tree reaches its presentation through <see cref="ModelNode.Presentation"/>.
/// </summary>
/// <remarks>
/// This is the skeleton the model-node infrastructure (T01.04.01) needs. The entry points (<c>Create</c>,
/// <c>Load</c>, <c>Save</c>), the page collections and the other members of spec 07 section 3.4 are added by the
/// document-model tasks of E07.
/// </remarks>
public sealed class Presentation
{
    private readonly PresentationVersion _versionStamp = new();

    /// <summary>Initializes an empty presentation. The public entry points are the static factory methods of E07.</summary>
    internal Presentation()
    {
    }

    /// <summary>
    /// Gets the version of the presentation: a counter that increases by one on every mutation of the model, never
    /// decreases and is not reset by undo. Two reads that return the same value saw the same model (spec 01 section 6.3,
    /// FR-ARC-031); agents pass it back as <c>ifMatchVersion</c> to reject edits made against a stale read.
    /// </summary>
    public long Version => _versionStamp.Current;

    /// <summary>Gets the version stamp and change feed that every mutation of the model reports to.</summary>
    internal PresentationVersion VersionStamp => _versionStamp;
}

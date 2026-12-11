// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Vba;

namespace PowerSharp;

/// <summary>
/// The root of the document model: a presentation and everything it owns (spec 01 section 6.1, spec 07 section 3.4).
/// Every <see cref="ModelNode"/> of the tree reaches its presentation through <see cref="ModelNode.Presentation"/>.
/// </summary>
/// <remarks>
/// The entry points (<c>Create</c>, <c>Load</c>, <c>Save</c>, <c>Inspect</c>) and disposal are in
/// <c>Presentation.EntryPoints.cs</c> (T01.09.02). The page collections and the other members of spec 07 section 3.4
/// are added by the document-model tasks of E07.
/// </remarks>
public sealed partial class Presentation
{
    private readonly PresentationVersion _versionStamp = new();
    private VbaProject? _vbaProject;

    /// <summary>Initializes an empty presentation. The public entry points are <c>Create</c> and <c>Load</c>.</summary>
    internal Presentation()
    {
    }

    /// <summary>
    /// Gets the version of the presentation: a counter that increases by one on every mutation of the model, never
    /// decreases and is not reset by undo. Two reads that return the same value saw the same model (spec 01 section 6.3,
    /// FR-ARC-031); agents pass it back as <c>ifMatchVersion</c> to reject edits made against a stale read.
    /// </summary>
    public long Version => _versionStamp.Current;

    /// <summary>
    /// Gets or sets the embedded VBA project, or <see langword="null"/> when the presentation has none (spec 33
    /// FR-VBA-003). Assigning <see langword="null"/> removes the project from the model and is the explicit way to drop
    /// macros while staying in a macro-enabled format (FR-VBA-103). Use <see cref="EnsureVbaProject"/> to create a
    /// project on a presentation that has none.
    /// </summary>
    /// <remarks>
    /// The lazy parse of a loaded project (FR-VBA-004, NFR-VBA-003) follows with the VBA reader of E33 S33.01. The VBA
    /// project does not yet derive from the model node base type, so assigning it does not change <see cref="Version"/>.
    /// </remarks>
    public VbaProject? VbaProject
    {
        get => _vbaProject;
        set => _vbaProject = value;
    }

    /// <summary>
    /// Returns the VBA project of the presentation, creating an empty one with the default name <c>VBAProject</c> and the
    /// host code page 1252 when there is none (FR-VBA-003, FR-VBA-087).
    /// </summary>
    /// <returns>The existing project, or the newly created project, which is now <see cref="VbaProject"/>.</returns>
    public VbaProject EnsureVbaProject()
    {
        return _vbaProject ??= new VbaProject();
    }

    /// <summary>Removes the VBA project from the model; the same as assigning <see langword="null"/> to <see cref="VbaProject"/> (FR-VBA-103).</summary>
    /// <returns><see langword="true"/> when a project was removed; <see langword="false"/> when there was none.</returns>
    public bool RemoveVbaProject()
    {
        if (_vbaProject is null)
        {
            return false;
        }

        _vbaProject = null;
        return true;
    }

    /// <summary>Gets the version stamp and change feed that every mutation of the model reports to.</summary>
    internal PresentationVersion VersionStamp => _versionStamp;
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Resources;

/// <summary>
/// A typed reference into one table of <see cref="DisplayListResources{TPath, TPaint, TStroke, TImage, TGlyphRun, TSubList, TLink, TTag}"/>
/// (IR-DLS-003). Implemented by the eight resource ID structs only.
/// </summary>
public interface IResourceId
{
    /// <summary>Gets the zero-based position of the resource in its table.</summary>
    int Index { get; }
}

/// <summary>Identifies a path (geometry) resource by its position in the path table of the display list's resources (IR-DLS-003).</summary>
/// <remarks>
/// A distinct type per kind, so that one kind cannot be passed where another is expected. The default value refers to the first
/// entry; an ID is valid only for the tables it was issued for, and a table rejects an index outside its range.
/// </remarks>
/// <param name="Index">The zero-based position in the table.</param>
public readonly record struct PathId(int Index) : IResourceId;

/// <summary>Identifies a paint resource by its position in the paint table of the display list's resources (IR-DLS-003).</summary>
/// <inheritdoc cref="PathId" path="/remarks"/>
/// <param name="Index">The zero-based position in the table.</param>
public readonly record struct PaintId(int Index) : IResourceId;

/// <summary>Identifies a stroke style resource by its position in the stroke table of the display list's resources (IR-DLS-003).</summary>
/// <inheritdoc cref="PathId" path="/remarks"/>
/// <param name="Index">The zero-based position in the table.</param>
public readonly record struct StrokeId(int Index) : IResourceId;

/// <summary>Identifies an image resource by its position in the image table of the display list's resources (IR-DLS-003).</summary>
/// <inheritdoc cref="PathId" path="/remarks"/>
/// <param name="Index">The zero-based position in the table.</param>
public readonly record struct ImageId(int Index) : IResourceId;

/// <summary>Identifies a glyph run resource by its position in the glyph-run table of the display list's resources (IR-DLS-003).</summary>
/// <inheritdoc cref="PathId" path="/remarks"/>
/// <param name="Index">The zero-based position in the table.</param>
public readonly record struct GlyphRunId(int Index) : IResourceId;

/// <summary>Identifies a nested display list (sub-list) by its position in the sub-list table of the display list's resources (IR-DLS-003).</summary>
/// <inheritdoc cref="PathId" path="/remarks"/>
/// <param name="Index">The zero-based position in the table.</param>
public readonly record struct SubListId(int Index) : IResourceId;

/// <summary>Identifies a link target by its position in the link table of the display list's resources (IR-DLS-003).</summary>
/// <inheritdoc cref="PathId" path="/remarks"/>
/// <param name="Index">The zero-based position in the table.</param>
public readonly record struct LinkId(int Index) : IResourceId;

/// <summary>Identifies a structure tag by its position in the tag table of the display list's resources (IR-DLS-003).</summary>
/// <inheritdoc cref="PathId" path="/remarks"/>
/// <param name="Index">The zero-based position in the table.</param>
public readonly record struct TagId(int Index) : IResourceId;

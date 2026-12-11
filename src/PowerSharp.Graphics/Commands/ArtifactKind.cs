// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Commands;

/// <summary>
/// The kind of content enclosed by <see cref="Opcode.BeginArtifact"/> and <see cref="Opcode.EndArtifact"/>: content that is
/// not part of the logical structure (spec 03 section 4.1), written by PDF export as the artifact type of ISO 32000-2 §14.8.2.2.
/// </summary>
/// <remarks>The numeric values are stable; they are stored in the command and in the binary encoding.</remarks>
public enum ArtifactKind
{
    /// <summary>Background content such as a slide background or master decoration.</summary>
    Background = 0,

    /// <summary>Pagination content such as slide numbers, dates and footers.</summary>
    Pagination = 1,

    /// <summary>Layout content such as rules and boxes that only structure the page visually.</summary>
    Layout = 2,
}

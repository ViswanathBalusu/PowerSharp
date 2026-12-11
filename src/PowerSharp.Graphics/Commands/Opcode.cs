// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Commands;

/// <summary>
/// The kind of a display-list <see cref="Command"/>: every command of spec 03 section 4.1 plus the element annotations of
/// FR-DLS-019 (IR-DLS-001, IR-DLS-004).
/// </summary>
/// <remarks>
/// <para>
/// The numeric values are stable: they are the opcode byte of the binary encoding (spec 03 section 8) and never change
/// meaning within a major version. New opcodes are appended. <see cref="None"/> is the value of a default
/// <see cref="Command"/> and never appears in a built display list.
/// </para>
/// <para>
/// Scoped commands come in pairs that the builder keeps balanced (FR-DLS-012): <see cref="PushTransform"/> and
/// <see cref="PopTransform"/>, <see cref="PushClip"/> or <see cref="PushClipGlyphs"/> and <see cref="PopClip"/>,
/// <see cref="PushLayer"/> and <see cref="PopLayer"/>, <see cref="BeginTag"/> and <see cref="EndTag"/>,
/// <see cref="BeginArtifact"/> and <see cref="EndArtifact"/>, <see cref="BeginElement"/> and <see cref="EndElement"/>.
/// </para>
/// </remarks>
public enum Opcode : byte
{
    /// <summary>Not a command: the opcode of <c>default(Command)</c>. Readers reject it.</summary>
    None = 0,

    /// <summary>Pre-multiplies the current transform by a matrix (fields: <see cref="PushTransformView"/>).</summary>
    PushTransform = 1,

    /// <summary>Restores the transform saved by the matching <see cref="PushTransform"/>; no fields.</summary>
    PopTransform = 2,

    /// <summary>Intersects the clip with a path (fields: <see cref="PushClipView"/>).</summary>
    PushClip = 3,

    /// <summary>Intersects the clip with the outlines of a glyph run (fields: <see cref="PushClipGlyphsView"/>).</summary>
    PushClipGlyphs = 4,

    /// <summary>Restores the clip saved by the matching <see cref="PushClip"/> or <see cref="PushClipGlyphs"/>; no fields.</summary>
    PopClip = 5,

    /// <summary>Starts an offscreen group composited when it is popped (fields: <see cref="PushLayerView{TLayer}"/>).</summary>
    PushLayer = 6,

    /// <summary>Composites the group started by the matching <see cref="PushLayer"/>; no fields.</summary>
    PopLayer = 7,

    /// <summary>Fills a path with a paint (fields: <see cref="FillPathView"/>).</summary>
    FillPath = 8,

    /// <summary>Strokes a path with a stroke style and a paint (fields: <see cref="StrokePathView"/>).</summary>
    StrokePath = 9,

    /// <summary>Draws a raster or vector image resource (fields: <see cref="DrawImageView"/>).</summary>
    DrawImage = 10,

    /// <summary>Draws text as a glyph run (fields: <see cref="DrawGlyphRunView"/>).</summary>
    DrawGlyphRun = 11,

    /// <summary>Draws a reusable sub-list under a matrix (fields: <see cref="DrawListView"/>).</summary>
    DrawList = 12,

    /// <summary>Opens a logical structure element for PDF/UA and HTML (fields: <see cref="BeginTagView"/>).</summary>
    BeginTag = 13,

    /// <summary>Closes the structure element opened by the matching <see cref="BeginTag"/>; no fields.</summary>
    EndTag = 14,

    /// <summary>Opens content that is not part of the logical structure (fields: <see cref="BeginArtifactView"/>).</summary>
    BeginArtifact = 15,

    /// <summary>Closes the artifact opened by the matching <see cref="BeginArtifact"/>; no fields.</summary>
    EndArtifact = 16,

    /// <summary>Marks a clickable region; draws nothing (fields: <see cref="LinkView"/>).</summary>
    Link = 17,

    /// <summary>Opens an element annotation carrying a canonical element ref; draws nothing (FR-DLS-019, fields: <see cref="BeginElementView"/>).</summary>
    BeginElement = 18,

    /// <summary>Closes the element annotation opened by the matching <see cref="BeginElement"/>; no fields.</summary>
    EndElement = 19,
}

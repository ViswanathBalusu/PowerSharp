// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Binary;

/// <summary>The settings of <see cref="PsdlWriter.Write(DisplayList, System.Buffers.IBufferWriter{byte}, PsdlWriteOptions)"/> (docs/formats/psdl.md sections 5.12, 8 and 10).</summary>
public sealed class PsdlWriteOptions
{
    /// <summary>Gets the options that use every default: images numbered by their <see cref="Resources.ImageId"/> and the glyph-run information written.</summary>
    public static PsdlWriteOptions Default { get; } = new PsdlWriteOptions();

    /// <summary>
    /// Gets the image handles to store, or <see langword="null"/> for <see cref="ImageHandleTable.Create(DisplayList)"/>, which gives image
    /// <c>i</c> the handle <c>i</c>. A table must have been created for the list that is written.
    /// </summary>
    public ImageHandleTable? ImageHandles { get; init; }

    /// <summary>
    /// Gets a value that tells whether the optional glyph-run information (<c>RUN_INFO</c>, <c>GLYPH_INFO</c> and <c>RUN_TEXT</c>: the face
    /// identity, glyph IDs, advances, offsets, clusters and source text of every run) is written; <see langword="true"/> by default. Without it
    /// the file can be drawn, because glyphs are stored as outlines and matrices, but a managed decoder cannot turn it back into glyph runs.
    /// </summary>
    public bool IncludeGlyphRunInfo { get; init; } = true;
}

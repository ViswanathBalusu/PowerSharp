// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// What the writer of the document, pages and text asks for and does not write itself: drawings with their pictures, objects, sounds, actions, animations, transitions and further
/// round-trip records. The writers of those add it by overriding the members.
/// </summary>
/// <remarks>
/// This class writes the least that makes a page whole: a drawing with the placeholders and text boxes (<see cref="PlaceholderDrawing"/>) and nothing else. So a file of this class alone
/// loses all other shapes, and saving does not use it.
/// </remarks>
internal class PptContentStage
{
    /// <summary>Gets the index of a bullet picture in the picture list of the document tags.</summary>
    /// <param name="picture">The picture.</param>
    /// <returns>The index, or <see langword="null"/> when the file does not get the picture; the paragraph then has a bullet character.</returns>
    internal virtual int? GetBulletPicture(ImageReference picture)
    {
        return null;
    }

    /// <summary>Writes the <c>InteractiveInfo</c> container of a link of a text.</summary>
    /// <param name="writer">The writer, in the client text box.</param>
    /// <param name="link">The link.</param>
    /// <param name="isHover">Whether the link acts when the pointer is over the text.</param>
    /// <returns><see langword="false"/> when nothing was written; the range is then not written either.</returns>
    internal virtual bool WriteInteractiveInfo(RecordWriter writer, Hyperlink link, bool isHover)
    {
        return false;
    }

    /// <summary>Writes the <c>DrawingContainer</c> of a page.</summary>
    /// <param name="writer">The writer, in the page.</param>
    /// <param name="page">The page.</param>
    /// <param name="context">The save.</param>
    internal virtual void WriteDrawing(RecordWriter writer, PptPageEntry page, PptWriteContext context)
    {
        PlaceholderDrawing.Write(writer, page, context);
    }

    /// <summary>Writes further records of a shape. The writer calls it once for each shape of a page.</summary>
    /// <param name="writer">The writer, in the client data of the shape.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="page">Its page.</param>
    internal virtual void WriteShapeRecords(RecordWriter writer, Shape shape, PptPageEntry page)
    {
    }

    /// <summary>Fills in the transition of a <c>SlideShowSlideInfoAtom</c>. The writer calls it once for each slide, master and layout.</summary>
    /// <param name="body">The 16 bytes of the atom, with the flags that the slide itself has.</param>
    /// <param name="page">The page.</param>
    /// <returns><see langword="true"/> when the page has a transition, so that the atom is written.</returns>
    internal virtual bool FillShowInfo(Span<byte> body, PptPageEntry page)
    {
        return false;
    }

    /// <summary>Gets whether <see cref="WritePageExtensions"/> writes something for a page.</summary>
    /// <param name="page">The page.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    internal virtual bool HasPageExtensions(PptPageEntry page)
    {
        return false;
    }

    /// <summary>Writes the records of a page that belong to the data of its <c>___PPT10</c> tag, such as the timeline.</summary>
    /// <param name="writer">The writer, in the data.</param>
    /// <param name="page">The page.</param>
    internal virtual void WritePageExtensions(RecordWriter writer, PptPageEntry page)
    {
    }

    /// <summary>Writes further round-trip records of a page. The writer calls it once for each page, behind its own round-trip records.</summary>
    /// <param name="writer">The writer, in the page.</param>
    /// <param name="page">The page.</param>
    internal virtual void WritePageRecords(RecordWriter writer, PptPageEntry page)
    {
    }

    /// <summary>Writes the <c>ExObjList</c> container of the document when there are external objects.</summary>
    /// <param name="writer">The writer, in the document container.</param>
    internal virtual void WriteExternalObjects(RecordWriter writer)
    {
    }

    /// <summary>Writes the <c>SoundCollection</c> container of the document when there are sounds.</summary>
    /// <param name="writer">The writer, in the document container.</param>
    internal virtual void WriteSounds(RecordWriter writer)
    {
    }

    /// <summary>Writes the picture store of the drawing group when there are pictures.</summary>
    /// <param name="writer">The writer, in the <c>OfficeArtDggContainer</c>.</param>
    internal virtual void WritePictures(RecordWriter writer)
    {
    }
}

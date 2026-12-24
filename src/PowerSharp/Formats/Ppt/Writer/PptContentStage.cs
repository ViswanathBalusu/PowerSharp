// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// What the writer of the document, pages and text asks for and does not write itself: drawings with their pictures, objects, sounds, actions, animations, transitions and further
/// round-trip records. The writers of those add it by overriding the members.
/// </summary>
/// <remarks>
/// This class writes the shapes of a page with their formatting and text (<see cref="DrawingWriter"/>), but no picture and no link. <see cref="PptDrawingStage"/> adds those.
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

    /// <summary>Adds the picture of a frame or fill to the picture store.</summary>
    /// <param name="blip">The picture.</param>
    /// <returns>Its index, from 1, or 0 when the file does not get it.</returns>
    internal virtual uint AddPicture(Blip blip)
    {
        return 0;
    }

    /// <summary>Adds a picture that no image of the presentation has to the picture store.</summary>
    /// <param name="picture">The bytes of the picture.</param>
    /// <returns>Its index, from 1, or 0 when the file does not get it.</returns>
    internal virtual uint AddPicture(ReadOnlyMemory<byte> picture)
    {
        return 0;
    }

    /// <summary>Adds the bitmap of a pattern to the picture store.</summary>
    /// <param name="pattern">The pattern.</param>
    /// <returns>Its index, from 1, or 0 when the file does not get it; the fill then has the foreground color.</returns>
    internal virtual uint AddPattern(PresetPattern pattern)
    {
        return 0;
    }

    /// <summary>Gives the <c>Pictures</c> stream. The writer asks for it when everything else is written.</summary>
    /// <returns>The stream, or <see langword="null"/> when there are no pictures.</returns>
    internal virtual IBlobSource? GetPictureStream()
    {
        return null;
    }

    /// <summary>Writes the records of the document that belong to the data of its <c>___PPT9</c> tag: the pictures of bullets and the screen tips of links.</summary>
    /// <param name="writer">The writer, in the data.</param>
    internal virtual void WriteDocumentExtensions9(RecordWriter writer)
    {
    }

    /// <summary>Writes the <c>InteractiveInfo</c> container of a link of a text or an action of a shape.</summary>
    /// <param name="writer">The writer, in the client text box or the client data.</param>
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
        DrawingWriter.Write(writer, page, context);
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

    /// <summary>Adds the media or the OLE object of a shape to the external objects. A shape that is asked for again gives the same answer.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The identifier of the object; 0 for a shape without one, and for one that the format has no form for.</returns>
    internal virtual uint AddObject(Shape shape)
    {
        return 0;
    }

    /// <summary>Adds a control of a slide to the external objects. A control that is asked for again gives the same answer.</summary>
    /// <param name="control">The control.</param>
    /// <param name="page">The page of its slide.</param>
    /// <returns>The identifier of the object; 0 for a control that the format has no form for.</returns>
    internal virtual uint AddControl(ActiveXControl control, PptPageEntry page)
    {
        return 0;
    }

    /// <summary>Allocates the persist objects of the storages. The writer calls it once, when all pages are written and before the document is.</summary>
    /// <param name="allocate">Allocates an identifier.</param>
    internal virtual void AllocateStorages(Func<PersistObjectKind, uint> allocate)
    {
    }

    /// <summary>Writes the storages as persist objects. The writer calls it once, behind the pages.</summary>
    /// <param name="persist">Registers the objects.</param>
    /// <param name="writer">The writer of the stream.</param>
    internal virtual void WriteStorages(PersistWriter persist, RecordWriter writer)
    {
    }

    /// <summary>Writes further records of the information list of the document.</summary>
    /// <param name="writer">The writer, in the list.</param>
    internal virtual void WriteInformation(RecordWriter writer)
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

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Pictures;

/// <summary>
/// Writes a <see cref="PictureFrame"/> as <c>p:pic</c> (spec 14 section 5.1, SR-IMG-001 to SR-IMG-008, FR-IMG-020, T14.01.04), the counterpart of <see cref="PicReader"/>: the writer of
/// <see cref="ShapeTreeWriteSeams.Element"/> for pictures.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> The children are written in schema order: <c>p:nvPicPr</c>, <c>p:blipFill</c>, <c>p:spPr</c>, an optional <c>p:style</c> and an optional <c>p:extLst</c> (SR-IMG-001). The
/// non-visual container is written by <see cref="NonVisualPropertiesWriter"/>, which writes <c>preferRelativeResize</c> when it is false or the file had it (SR-IMG-003) and the
/// <c>a:picLocks</c> element through <see cref="LockWriter"/> when a lock is set or the element was loaded (SR-IMG-004, FR-IMG-020). <c>p:blipFill</c> is written by
/// <see cref="BlipWriter"/> with what the reader of the picture kept for it (<see cref="PicPreservation.FillDetails"/>); a picture made through the API stretches its image with
/// <c>&lt;a:stretch&gt;&lt;a:fillRect/&gt;&lt;/a:stretch&gt;</c> because its fill says so (SR-IMG-007, FR-IMG-009), and a picture whose <c>p:blipFill</c> was missing and whose fill is still
/// empty is written as <c>&lt;p:blipFill/&gt;</c>, which keeps the output schema-valid (SR-IMG-002). The image relationships are made by the <see cref="IBlipWriteHost"/>; this writer writes no
/// part.
/// </para>
/// <para>
/// <b>Shape properties.</b> <c>p:spPr</c> and <c>p:style</c> that the read kept verbatim go back verbatim. Otherwise they come from the writers that the seams register for
/// <see cref="ShapeElementKind.Pic"/>, or, for <c>p:spPr</c>, are generated as the shape-tree writer generates them: <c>bwMode</c>, the transform of the transform table and the content of
/// <see cref="ShapeTreeWriteSeams.ShapePropertiesContent"/>. Without that content writer, the geometry is written here through <see cref="GeometryMapping"/>, the mapping that every shape with <c>p:spPr</c> shares
/// (SR-SHP-061): the preset or custom geometry that the geometry table holds, the formatting of the picture (<see cref="PictureFrame.Format"/>, through <see cref="ShapeFormatWriter"/>), the children of <c>p:spPr</c> that the read kept, and <c>rect</c> for a picture that was not read and is not a placeholder (FR-IMG-009). A picture in a placeholder whose transform was changed and whose bounds equal the inherited ones is written without
/// <c>a:xfrm</c>, as PowerPoint writes it (SR-IMG-008); the inherited bounds come from the function that the writer is given.
/// </para>
/// <para>
/// <b>Media.</b> A frame of chapter 15 that derives from <see cref="PictureFrame"/> is written by the writer of its own class when one is registered before this one; otherwise it is written
/// as a picture, and the media elements of <c>p:nvPr</c>, which the read kept, go back with it.
/// </para>
/// <para>One writer serves the part that its blip host belongs to, on one thread.</para>
/// </remarks>
internal sealed class PicWriter
{
    private const string P = PptxNames.PresentationMl;
    private const string SpPr = "spPr";
    private const string Style = "style";

    // The children that the writer always generates in front of p:spPr and p:style: p:nvPicPr and p:blipFill.
    private const int GeneratedBefore = 2;

    private static readonly PptxAttributeOrder s_bwModeOrder = new("bwMode");

    // p:nvPicPr and p:blipFill are always generated, so their slots match no payload and a repeated element of either stays where the read found it; p:spPr and p:style are recognized, so that a
    // child the read kept whole is not generated again.
    private static readonly (string, string)[] s_slots = [(string.Empty, "#nvPicPr"), (string.Empty, "#blipFill"), (P, SpPr), (P, Style)];

    private readonly record struct Misplaced(PreservedPayload? Properties, PreservedPayload? Style);

    private readonly IBlipWriteHost _blipHost;
    private readonly ShapeFormatWriter _format;
    private readonly PicReader? _reader;
    private readonly Func<Shape, ShapeFrame?>? _inheritedFrame;

    /// <summary>Initializes the writer of the pictures of one part.</summary>
    /// <param name="blipHost">The relationships of the part that is written, which <c>p:blipFill</c> needs.</param>
    /// <param name="reader">The reader that read the pictures of the part, whose preservation the writer puts back, or <see langword="null"/> for a part that was not read.</param>
    /// <param name="inheritedFrame">
    /// Gives the frame that a placeholder shape would have without a transform of its own (the placeholder of its layout or master), or <see langword="null"/> when it has none; it is
    /// <see langword="null"/> itself when the caller cannot tell, and a placeholder picture then keeps the transform it has.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="blipHost"/> is <see langword="null"/>.</exception>
    public PicWriter(IBlipWriteHost blipHost, PicReader? reader = null, Func<Shape, ShapeFrame?>? inheritedFrame = null)
    {
        ArgumentNullException.ThrowIfNull(blipHost);
        _blipHost = blipHost;
        _format = new ShapeFormatWriter(blipHost);
        _reader = reader;
        _inheritedFrame = inheritedFrame;
    }

    /// <summary>
    /// Registers the writer with the shape-tree seams. A writer that is registered already for whole shape elements is asked first and keeps the shapes it writes (the frames of chapter 15),
    /// this one writes the pictures that it leaves.
    /// </summary>
    /// <param name="seams">The seams of the shape-tree write.</param>
    /// <exception cref="ArgumentNullException"><paramref name="seams"/> is <see langword="null"/>.</exception>
    public void Register(ShapeTreeWriteSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        ShapeChildWriter? previous = seams.Element;
        seams.Element = previous is null ? Write : (services, shape) => previous(services, shape) || Write(services, shape);
    }

    /// <summary>Registers the namespaces that the fills of the pictures of a tree use on the root of the part (FR-PPTX-061).</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="tree">The shape tree.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void RegisterNamespaces(NamespaceOrder namespaces, ShapeTree tree)
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        ArgumentNullException.ThrowIfNull(tree);
        foreach (Shape shape in tree.Descendants())
        {
            if (shape is PictureFrame frame)
            {
                BlipWriter.RegisterNamespaces(namespaces, frame.Fill, GetPreservation(frame)?.FillDetails);
            }
        }
    }

    /// <summary>Writes a picture where the writer is.</summary>
    /// <param name="services">The services of the shape-tree write.</param>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when the shape is a picture frame and was written; <see langword="false"/> otherwise, before anything was written.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The picture holds a hyperlink and the seams have no hyperlink host.</exception>
    public bool Write(ShapeWriteServices services, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(shape);
        if (shape is not PictureFrame frame)
        {
            return false;
        }

        PptxXmlWriter writer = services.Writer;
        PicPreservation? kept = GetPreservation(frame);
        List<PreservedPayload> own = ShapeTreeWriter.GetOwnPayloads(services, frame);
        var misplaced = new Misplaced(TakeMisplaced(own, SpPr), TakeMisplaced(own, Style));
        writer.StartElement("p", PptxNames.Pic);
        services.WriteAttributes(own);
        var children = new PreservedChildWriter(services, own, s_slots);

        children.Before(0, counting: true);
        NonVisualPropertiesWriter.Write(services, ShapeElementKind.Pic, frame);
        children.After(counting: true);

        children.Before(1, counting: true);
        BlipWriter.WriteBlipFill(writer, frame.Fill, _blipHost, GetFillDetails(frame, kept), elementPrefix: "p");
        children.After(counting: true);

        WriteProperties(services, children, frame, misplaced.Properties);
        WriteStyle(services, children, frame, misplaced.Style);
        children.Finish();
        _ = services.WriteExtensions("p", P, PptxNames.Pic, frame, own, kept?.Extensions ?? services.GetExtensionLayout(frame));
        writer.EndElement();
        return true;
    }

    // A p:spPr or p:style that the read kept whole and that stood in front of the children that the writer generates before it (a file with its children out of order) is taken out of the
    // list, so that it is written in its place in the schema order (SR-IMG-001); one that stood in order stays at its anchor, among the unknown children around it.
    private static PreservedPayload? TakeMisplaced(List<PreservedPayload> own, string localName)
    {
        for (int i = 0; i < own.Count; i++)
        {
            PreservedPayload payload = own[i];
            if (payload.Kind == PreservedKind.Element
                && string.Equals(payload.LocalName, localName, StringComparison.Ordinal)
                && string.Equals(payload.NamespaceUri, P, StringComparison.Ordinal))
            {
                PreservedAnchor anchor = payload.Anchor;
                if (anchor.Kind == PreservedAnchorKind.BeforeChild && anchor.ChildIndex < GeneratedBefore)
                {
                    own.RemoveAt(i);
                    return payload;
                }

                return null;
            }
        }

        return null;
    }

    // What the read kept of the fill, with the images that the preserved content of the blip refers to now: ImageCollection.ReplaceEverywhere replaces them too (FR-IMG-049).
    private static FillReadDetails? GetFillDetails(PictureFrame frame, PicPreservation? kept)
    {
        return kept?.FillDetails is { Blip: { } blip } details && frame.Presentation is { } presentation
            ? details.WithBlip(blip.WithPreservedImages((id, image) => presentation.Images.GetPreservedImage(frame, id, image)))
            : kept?.FillDetails;
    }

    private PicPreservation? GetPreservation(PictureFrame frame)
    {
        return _reader is not null && _reader.TryGetPreservation(frame, out PicPreservation? kept) ? kept : null;
    }

    // ---- p:spPr ----

    private void WriteProperties(ShapeWriteServices services, PreservedChildWriter children, PictureFrame frame, PreservedPayload? misplaced)
    {
        if (misplaced is { } late)
        {
            children.Before(2, counting: false);
            services.WritePayload(late);
            return;
        }

        if (children.Contains(2))
        {
            return;
        }

        children.Before(2, counting: true);
        if (!services.Seams.TryGetChild(ShapeElementKind.Pic, SpPr, out ShapeChildWriter? registered) || !registered(services, frame))
        {
            PptxXmlWriter writer = services.Writer;
            writer.StartElement("p", SpPr, s_bwModeOrder);
            if (frame.BlackWhiteModeToken is { } token)
            {
                writer.WriteAttribute("bwMode", token);
            }

            GeometryMapping.WriteAttributes(services, frame);
            ShapeFormatWriter.WriteAttributes(services, frame);
            WriteTransform(services, frame);
            if (services.Seams.ShapePropertiesContent is not { } content)
            {
                WriteGeometry(services, frame);
            }
            else
            {
                _ = content(services, frame);
            }

            writer.EndElement();
        }

        children.After(counting: true);
    }

    // SR-IMG-008: a placeholder picture whose changed transform equals what it inherits has no a:xfrm.
    private void WriteTransform(ShapeWriteServices services, PictureFrame frame)
    {
        ShapeTransformTable? transforms = services.State.Transforms;
        if (transforms?.Get(frame) is not { } transform)
        {
            return;
        }

        if (transforms.TryGetEntry(frame, out ShapeTransformTable.Entry? entry) && entry.ReadTransform != transform && EqualsInherited(frame, transform))
        {
            return;
        }

        TransformWriter.Write(services, "a", "xfrm", frame, transform);
    }

    private bool EqualsInherited(PictureFrame frame, DeclaredTransform transform)
    {
        if (frame.Placeholder is null || (transform.Rotation is { } rotation && rotation != Angle.Zero) || transform.FlipHorizontal == true || transform.FlipVertical == true)
        {
            return false;
        }

        if (transform.IsEmpty || (transform.Offset is null && transform.Extent is null))
        {
            return true;
        }

        if (_inheritedFrame?.Invoke(frame) is not { } inherited)
        {
            return false;
        }

        return (transform.Offset is not { } offset || offset == inherited.Offset) && (transform.Extent is not { } extent || extent == inherited.Extent);
    }

    // The content of p:spPr of a picture that no content writer writes: the geometry of the table, preset or custom, as the other shapes with p:spPr have it (SR-SHP-061), its formatting, and
    // the children that the read kept; rect for a picture that was not read (FR-IMG-009).
    private void WriteGeometry(ShapeWriteServices services, PictureFrame frame)
    {
        _ = GeometryMapping.WriteContent(services, frame, _format.WriteContent, addDefault: GetPreservation(frame) is null);
    }

    // ---- p:style ----

    private static void WriteStyle(ShapeWriteServices services, PreservedChildWriter children, PictureFrame frame, PreservedPayload? misplaced)
    {
        if (misplaced is { } late)
        {
            children.Before(3, counting: false);
            services.WritePayload(late);
            return;
        }

        if (children.Contains(3) || !services.Seams.TryGetChild(ShapeElementKind.Pic, Style, out ShapeChildWriter? registered))
        {
            return;
        }

        children.Before(3, counting: true);
        if (registered(services, frame))
        {
            children.After(counting: true);
        }
    }
}

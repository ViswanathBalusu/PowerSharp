// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.Omml;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.DrawingML;

/// <summary>
/// Writes the formatting of a shape into its <c>p:spPr</c>, behind the geometry, and the <c>p:grpSpPr</c> of a group, the inverse of <see cref="ShapeFormatReader"/> (spec 10 sections 3.3 and 5, IR-FMT-003, FR-FMT-003,
/// SR-FMT-110, SR-FMT-111). <see cref="Register"/> puts it in the seams of the shape-tree write; <see cref="PowerSharp.Formats.Pptx.Pictures.PicWriter"/> has one of its own for a write without those seams.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> The children are written in the order of <c>CT_ShapeProperties</c> and <c>CT_GroupShapeProperties</c>: the fill, <c>a:ln</c>, the effects, <c>a:scene3d</c>, <c>a:sp3d</c> and <c>a:extLst</c>; a group has no
/// <c>a:ln</c> and no <c>a:sp3d</c> and starts with its <c>a:xfrm</c>. A member that is <see langword="null"/> writes nothing, so that it is inherited; <see cref="Fill.None"/> and <see cref="EffectList.Empty"/> write <c>a:noFill</c>
/// and an empty <c>a:effectLst</c>. The children that the read kept go back at their anchors, and the extensions in the order of the file. Formatting that was read and not changed is written as it was.
/// </para>
/// <para>
/// <b>Attributes.</b> Attributes in ignored namespaces that stood on a child of <c>p:spPr</c> are written on <c>p:spPr</c> (<see cref="WriteAttributes(ShapeWriteServices, Shape)"/>), each name once; the formatting does not know which
/// child had them.
/// </para>
/// <para>
/// <b>Relationships.</b> A picture fill creates its image relationships through the <see cref="IBlipWriteHost"/> of the part that is written. Without one, a shape that has an image or a link cannot be written
/// (<see cref="InvalidOperationException"/>).
/// </para>
/// <para>One writer serves the part that its blip host belongs to, on one thread.</para>
/// </remarks>
internal sealed class ShapeFormatWriter
{
    private const string A = DrawingColorWriter.DefaultPrefix;
    private const string GrpSpPr = "grpSpPr";

    private static readonly PptxAttributeOrder s_bwModeOrder = new("bwMode");

    private readonly IBlipWriteHost _blipHost;

    /// <summary>Initializes the writer of the formatting of the shapes of one part.</summary>
    /// <param name="blipHost">What creates the image relationships of the part, or <see langword="null"/> when the caller has none.</param>
    public ShapeFormatWriter(IBlipWriteHost? blipHost = null)
    {
        _blipHost = blipHost ?? MissingWriteHost.Instance;
    }

    /// <summary>
    /// Registers the writer of the content of <c>p:spPr</c>, the geometry through <see cref="GeometryMapping"/> with the formatting behind it, and the writer of the <c>p:grpSpPr</c> of groups.
    /// </summary>
    /// <param name="seams">The seams of the shape-tree write.</param>
    /// <exception cref="ArgumentNullException"><paramref name="seams"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A writer of one of them is registered already.</exception>
    public void Register(ShapeTreeWriteSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        if (seams.ShapePropertiesContent is not null)
        {
            throw new InvalidOperationException("A writer of the content of p:spPr is registered already.");
        }

        _ = seams.RegisterChild(ShapeElementKind.GrpSp, GrpSpPr, WriteGroup);
        seams.ShapePropertiesContent = GeometryMapping.CreateContentWriter(WriteContent);
    }

    /// <summary>Plans the preserved content of the formatting of a shape, before the root of the part is written.</summary>
    /// <param name="session">The write of the part.</param>
    /// <param name="shape">The shape.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Plan(PageWriteSession session, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (GetFormat(shape).Node is { HasPreserved: true } node)
        {
            _ = session.Save.Plan(session.Emitter, node);
        }
    }

    /// <summary>Registers on the root of the part the namespaces that the formatting of a shape uses (FR-PPTX-061).</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="shape">The shape.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void RegisterNamespaces(NamespaceOrder namespaces, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        Members format = GetFormat(shape);
        FillWriter.RegisterNamespaces(namespaces, format.Fill, format.Details.Fill);
        LineWriter.RegisterNamespaces(namespaces, format.Line, format.Details.Line);
        if (format.Effects is EffectDag dag)
        {
            EffectDagMapping.RegisterNamespaces(namespaces, dag.Root);
        }
        else
        {
            EffectListWriter.RegisterNamespaces(namespaces, format.Effects as EffectList, format.Details.Effects);
        }

        if (format.Scene3D is not null || format.Shape3D is not null)
        {
            ThreeDWriter.RegisterNamespaces(namespaces);
        }
    }

    /// <summary>Writes the attributes that the read kept on the formatting of a shape into the start tag of its <c>p:spPr</c>, behind those of <see cref="GeometryMapping.WriteAttributes"/>; a name that is there already is left out.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The shape.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void WriteAttributes(ShapeWriteServices services, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (GetFormat(shape).Node is not { HasPreserved: true } node)
        {
            return;
        }

        var names = new HashSet<(string? NamespaceUri, string LocalName)>();
        if (services.State.Geometries is { } geometries && geometries.TryGetEntry(shape, out ShapeGeometryTable.Entry? entry) && !entry.PropertiesPreserved.IsDefault)
        {
            foreach (PreservedPayload payload in entry.PropertiesPreserved)
            {
                if (payload.Kind == PreservedKind.Attribute)
                {
                    _ = names.Add((payload.NamespaceUri, payload.LocalName));
                }
            }
        }

        WriteAttributes(services, node, names);
    }

    /// <summary>Writes the formatting of a shape where the writer is, in <c>p:spPr</c> behind the geometry: the content writer of <see cref="GeometryMapping.CreateContentWriter"/>.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when anything was written.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The shape has a picture fill with an image or a link, and the writer has no blip host.</exception>
    public bool WriteContent(ShapeWriteServices services, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(services);
        Members format = GetFormat(shape);
        return (format.Node is ShapeFormat || services.MathPicture is not null) && Write(services, shape, format);
    }

    /// <summary>Writes the <c>p:grpSpPr</c> of a group where the writer is: <c>bwMode</c>, the transform and the formatting.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when the shape is a group and the element was written.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The group has a picture fill with an image or a link, and the writer has no blip host.</exception>
    public bool WriteGroup(ShapeWriteServices services, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(shape);
        if (shape is not GroupShape group)
        {
            return false;
        }

        PptxXmlWriter writer = services.Writer;
        writer.StartElement("p", GrpSpPr, s_bwModeOrder);
        if (group.BlackWhiteModeToken is { } token)
        {
            writer.WriteAttribute("bwMode", token);
        }

        Members format = GetFormat(group);
        if (format.Node is { HasPreserved: true } node)
        {
            WriteAttributes(services, node, []);
        }

        _ = Write(services, group, format);
        writer.EndElement();
        return true;
    }

    private static void WriteAttributes(ShapeWriteServices services, ModelNode node, HashSet<(string? NamespaceUri, string LocalName)> names)
    {
        var attributes = new List<PreservedPayload>();
        foreach (PreservedPayload payload in node.Preserved)
        {
            // One with a place belongs to an element inside this one, which can have an attribute of the same name.
            if (payload.Kind == PreservedKind.Attribute && (payload.Mce?.Placement is not null || names.Add((payload.NamespaceUri, payload.LocalName))))
            {
                attributes.Add(payload);
            }
        }

        services.WriteAttributes(attributes);
    }

    // The children of the element from the fill on, or from the transform of a group on, with what the read kept between them.
    private bool Write(ShapeWriteServices services, Shape shape, Members format)
    {
        PptxXmlWriter writer = services.Writer;
        ShapeFormatReadDetails details = format.Details;
        IBlipWriteHost part = ReferenceEquals(details, ShapeFormatReadDetails.Empty) ? _blipHost : KeptImageWriteHost.For(_blipHost, shape);
        List<PreservedPayload> kept = format.Node?.PreservedOrNull is { } content ? [.. content] : [];
        var children = new PreservedChildWriter(services, kept);
        bool wrote = kept.Exists(static payload => payload.Kind is not (PreservedKind.Attribute or PreservedKind.Extension));
        if (shape is GroupShape group)
        {
            Begin(ShapeFormatParts.Transform);
            if (services.State.Transforms?.GetGroup(group) is { } transform)
            {
                TransformWriter.WriteGroup(services, group, transform);
            }

            End(ShapeFormatParts.Transform);
        }

        Begin(ShapeFormatParts.Fill);
        if (services.MathPicture is { } picture)
        {
            MathShapeWrapperWriter.WritePictureFill(writer, picture);
            wrote = true;
        }
        else
        {
            wrote |= FillWriter.Write(writer, format.Fill, part, details.Fill, A);
        }

        End(ShapeFormatParts.Fill);

        // A group has neither a line nor a shape 3D, so its members are null.
        Begin(ShapeFormatParts.Line);
        wrote |= LineWriter.Write(writer, format.Line, details.Line, A, blipHost: part);
        End(ShapeFormatParts.Line);

        Begin(ShapeFormatParts.Effects);
        wrote |= format.Effects is EffectDag dag
            ? EffectDagMapping.Write(writer, dag, part)
            : EffectListWriter.Write(writer, format.Effects as EffectList, part, details.Effects, A);
        EffectDagMapping.ReportReplaced(writer, details.EffectGraph, format.Effects);
        End(ShapeFormatParts.Effects);

        Begin(ShapeFormatParts.Scene3D);
        wrote |= ThreeDWriter.WriteScene(writer, format.Scene3D, details.Scene3D, A, part);
        End(ShapeFormatParts.Scene3D);

        Begin(ShapeFormatParts.Shape3D);
        wrote |= ThreeDWriter.WriteShape(writer, format.Shape3D, details.Shape3D, A, part);
        End(ShapeFormatParts.Shape3D);

        if (format.Node is { } owner)
        {
            // The list is the last child of the schema: every kept child that the file did not have behind its list comes first.
            children.Before(0, counting: true);
            wrote |= shape is GroupShape
                ? services.WriteExtensions(A, PptxNames.PresentationMl, GrpSpPr, owner, kept, details.Extensions)
                : services.WriteExtensions(A, PptxNames.DrawingMl, "spPr", owner, kept, details.Extensions);
        }

        children.Finish();
        return wrote;

        void Begin(ShapeFormatParts part)
        {
            children.Before(0, counting: details.Has(part));
        }

        void End(ShapeFormatParts part)
        {
            children.After(counting: details.Has(part));
        }
    }

    private static Members GetFormat(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ShapeFormat? format = shape switch
        {
            AutoShape autoShape => autoShape.FormatOrNull,
            Connector connector => connector.FormatOrNull,
            PictureFrame picture => picture.FormatOrNull,
            _ => null,
        };
        if (format is not null)
        {
            return new Members(format, format.Fill, format.Line, format.Effects, format.Scene3D, format.Shape3D, format.ReadDetails);
        }

        return shape is GroupShape { FormatOrNull: { } group }
            ? new Members(group, group.Fill, null, group.Effects, group.Scene3D, null, group.ReadDetails)
            : new Members(null, null, null, null, null, null, ShapeFormatReadDetails.Empty);
    }

    // The declared members of the formatting of a shape or a group; the node is null for a shape without formatting.
    private readonly record struct Members(
        ModelNode? Node,
        Fill? Fill,
        LineProperties? Line,
        EffectProperties? Effects,
        Scene3D? Scene3D,
        Shape3D? Shape3D,
        ShapeFormatReadDetails Details);

    // The blip host of a write that has no part: only a picture fill asks it for a relationship, which it cannot give.
    private sealed class MissingWriteHost : IBlipWriteHost
    {
        public static MissingWriteHost Instance { get; } = new();

        public string? AddImageRelationship(ImageReference image, BlipImageRole role)
        {
            throw NoHost();
        }

        public string AddLinkRelationship(Uri link)
        {
            throw NoHost();
        }

        // A relationship that led nowhere on read has no part to be kept in.
        public string? KeepUnresolvedRelationship(string id)
        {
            return null;
        }

        private static InvalidOperationException NoHost()
        {
            return new InvalidOperationException("A shape with a picture fill needs the blip host of the part that is written to create the relationships of its images.");
        }
    }
}

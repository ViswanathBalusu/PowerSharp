// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Xml;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Effective;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>
/// Reads one child of <c>p:spPr</c> that <see cref="GeometryMapping"/> does not own: the fill, line, effects and 3D of chapter 10, the seam of the reader of the shape properties.
/// </summary>
/// <param name="services">The services of the shape-tree read.</param>
/// <param name="reader">The reader of the part, on the start tag of the child.</param>
/// <param name="shape">The shape that owns the shape properties; the current frame of the recorder targets it.</param>
/// <returns>
/// <see langword="true"/> when the reader read the child, which then counts as a known child of <c>p:spPr</c> for the anchors of what is preserved; <see langword="false"/> to have the mapping preserve the
/// child verbatim, which the reader may do only before it reads anything. What a reader that returns <see langword="true"/> keeps of the child is its own: it is not written by this mapping.
/// </returns>
internal delegate bool ShapePropertiesChildReader(ShapeReadServices services, PptxPartReader reader, Shape shape);

/// <summary>
/// The one mapping of the geometry part of <c>p:spPr</c> (<c>CT_ShapeProperties</c>, ECMA-376 Part 1 section 20.1.2.2.35), for <c>p:sp</c>, <c>p:cxnSp</c> and <c>p:pic</c> alike (spec 09 section 3.5, SR-SHP-061, SR-SHP-050,
/// SR-SHP-052): <c>a:prstGeom</c> through <see cref="PresetGeometryReader"/> and <see cref="PresetGeometryWriter"/>, <c>a:custGeom</c> through <see cref="CustomGeometryReader"/> and <see cref="CustomGeometryWriter"/>, both
/// kept on the shape (<see cref="Shape.DeclaredGeometry"/>), with what only the file knows in the <see cref="ShapeGeometryTable"/>. <c>p:graphicFrame</c> has no <c>p:spPr</c> and no geometry (<c>p:xfrm</c> only), and neither have groups, whose <c>p:grpSpPr</c> holds a transform and no outline; this
/// mapping refuses all of them (<see cref="Allows(ShapeElementKind)"/>, <see cref="Allows(Shape)"/>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> <see cref="CreatePropertiesReader"/> builds the reader of <c>p:spPr</c> that is registered with the shape-tree seams for the three elements (<see cref="Register"/>). It reads <c>bwMode</c> (SR-SHP-027),
/// the first <c>a:xfrm</c> into the <see cref="ShapeTransformTable"/> (SR-SHP-040), and the first <c>a:prstGeom</c> or <c>a:custGeom</c> into the <see cref="ShapeGeometryTable"/>; a second geometry is not part of the schema and
/// is preserved. Everything else in the element is the content of chapter 10 (fill, line, effects, 3D, extensions): it is offered to the <see cref="ShapePropertiesChildReader"/> that chapter registers, and kept verbatim at its anchor
/// when none is registered or it declines. The anchors count <c>a:xfrm</c>, the geometry and the children that the content reader read, so the writer puts each kept child back between the same neighbours. A transform
/// that is absent is reported with PS0903 for a shape that is not a placeholder (SR-SHP-042).
/// </para>
/// <para>
/// <b>Preservation.</b> The attributes of <c>p:spPr</c> other than <c>bwMode</c>, those in ignored namespaces included, and the children that were kept belong to the element, not to the shape: the table keeps them apart
/// (<see cref="ShapeGeometryTable.Entry.PropertiesPreserved"/>), the shape-tree writer leaves them out of the shape's own children, and they go back inside <c>p:spPr</c> (<see cref="WriteAttributes"/> in the start tag,
/// <see cref="WriteContent"/> among the children). What the transform and geometry readers kept stays with their own entries.
/// </para>
/// <para>
/// <b>Writing.</b> <see cref="CreateContentWriter"/> is the writer of <see cref="ShapeTreeWriteSeams.ShapePropertiesContent"/>, which the shape-tree writer and <see cref="PowerSharp.Formats.Pptx.Pictures.PicWriter"/> call after <c>a:xfrm</c>: it writes
/// the geometry of the shape (preset or custom, which of the two the model says), then the kept children of <c>p:spPr</c> that follow, and in between calls the content writer of chapter 10, which is the seam for
/// fill, line, effects and 3D. The order is that of the schema: <c>a:xfrm</c>, the geometry, then the content. A shape that was not read, is not a placeholder and has no geometry gets the geometry
/// that the model gives it, <c>rect</c> (FR-SHP-061, FR-IMG-009) or <c>line</c> for a connector: PowerPoint draws nothing for a <c>p:sp</c> without geometry and does not open a file that has a <c>p:cxnSp</c> without it. A shape that is not a shape with <c>p:spPr</c> is refused: nothing is written for it, whatever the table holds.
/// </para>
/// <para>
/// <b>Limits of the seam.</b> The anchors of children that chapter 10 reads are not known to the writer: a kept child that stood after one of them is written after the content that chapter 10 writes, and a kept
/// child that stood in front of <c>a:xfrm</c> is written behind it. An <c>mc:AlternateContent</c> block and an element in an ignored namespace are handed to the writer of the part in front of all children instead, and that writer finds
/// their place among the children of this mapping and those of chapter 10 (<see cref="BranchTrackingXmlWriter"/>).
/// </para>
/// </remarks>
internal static class GeometryMapping
{
    private const string A = PptxNames.DrawingMl;
    private const string BwMode = "bwMode";

    private static readonly PptxElementHandlerTable s_noRows = new([]);

    private static readonly object s_owner = new();

    private static readonly Func<string, string, bool> s_isKnownAttribute = static (namespaceUri, name) => namespaceUri.Length == 0 && string.Equals(name, BwMode, StringComparison.Ordinal);

    /// <summary>Tells whether an element carries geometry in its <c>p:spPr</c> (SR-SHP-061).</summary>
    /// <param name="owner">The element that holds the shape properties.</param>
    /// <returns><see langword="true"/> for <c>p:sp</c>, <c>p:cxnSp</c> and <c>p:pic</c>; <see langword="false"/> for every other element, <c>p:graphicFrame</c> and <c>p:grpSp</c> among them.</returns>
    public static bool Allows(ShapeElementKind owner)
    {
        return owner is ShapeElementKind.Sp or ShapeElementKind.CxnSp or ShapeElementKind.Pic;
    }

    /// <summary>Tells whether a shape carries geometry (SR-SHP-061).</summary>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> for auto shapes, connectors and picture frames; <see langword="false"/> for groups, graphic frames, content parts and unknown shapes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public static bool Allows(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return shape is AutoShape or Connector or PictureFrame;
    }

    /// <summary>Registers the reader of <c>p:spPr</c> for <c>p:sp</c>, <c>p:cxnSp</c> and <c>p:pic</c>.</summary>
    /// <param name="seams">The seams of the shape-tree read.</param>
    /// <param name="transforms">The table that receives the transforms.</param>
    /// <param name="geometries">The table that receives the geometry and what <c>p:spPr</c> kept.</param>
    /// <param name="content">The reader of the other children of <c>p:spPr</c> (chapter 10), or <see langword="null"/> to keep them verbatim.</param>
    /// <param name="reportMissingTransform"><see langword="true"/> to report PS0903 for a shape that has no <c>a:xfrm</c> and is not a placeholder (SR-SHP-042).</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="content"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A reader of <c>p:spPr</c> is registered for one of the elements already.</exception>
    public static void Register(
        ShapeTreeSeams seams,
        ShapeTransformTable transforms,
        ShapeGeometryTable geometries,
        ShapePropertiesChildReader? content = null,
        bool reportMissingTransform = true)
    {
        ArgumentNullException.ThrowIfNull(seams);
        foreach (ShapeElementKind owner in (ReadOnlySpan<ShapeElementKind>)[ShapeElementKind.Sp, ShapeElementKind.CxnSp, ShapeElementKind.Pic])
        {
            _ = seams.RegisterChild(owner, "spPr", CreatePropertiesReader(owner, transforms, geometries, content, reportMissingTransform));
        }
    }

    /// <summary>Creates the reader of the <c>p:spPr</c> of one kind of element for <see cref="ShapeTreeSeams.RegisterChild"/>.</summary>
    /// <param name="owner">The element that holds the shape properties.</param>
    /// <param name="transforms">The table that receives the transform.</param>
    /// <param name="geometries">The table that receives the geometry and what <c>p:spPr</c> kept.</param>
    /// <param name="content">The reader of the other children of <c>p:spPr</c> (chapter 10), or <see langword="null"/> to keep them verbatim.</param>
    /// <param name="reportMissingTransform"><see langword="true"/> to report PS0903 for a shape that has no <c>a:xfrm</c> and is not a placeholder (SR-SHP-042).</param>
    /// <returns>The reader, which takes every <c>p:spPr</c> it is called for.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="transforms"/> or <paramref name="geometries"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="owner"/> does not carry geometry (<see cref="Allows(ShapeElementKind)"/>): <c>p:graphicFrame</c> never receives geometry.</exception>
    public static ShapeChildReader CreatePropertiesReader(
        ShapeElementKind owner,
        ShapeTransformTable transforms,
        ShapeGeometryTable geometries,
        ShapePropertiesChildReader? content = null,
        bool reportMissingTransform = true)
    {
        ArgumentNullException.ThrowIfNull(transforms);
        ArgumentNullException.ThrowIfNull(geometries);
        if (!Allows(owner))
        {
            throw new ArgumentOutOfRangeException(nameof(owner), owner, "Only p:sp, p:cxnSp and p:pic hold geometry in p:spPr.");
        }

        return (services, reader, shape) => new PropertiesWalk(services, reader, shape, transforms, geometries, content, reportMissingTransform).Read();
    }

    /// <summary>Creates the writer of <see cref="ShapeTreeWriteSeams.ShapePropertiesContent"/>: the geometry, the kept children of <c>p:spPr</c> and the content of chapter 10.</summary>
    /// <param name="content">The writer of the fill, line, effects and 3D (chapter 10), called after the geometry, or <see langword="null"/>.</param>
    /// <returns>The writer.</returns>
    public static ShapeChildWriter CreateContentWriter(ShapeChildWriter? content = null)
    {
        return (services, shape) => WriteContent(services, shape, content, addDefault: true);
    }

    /// <summary>Writes what follows <c>a:xfrm</c> in <c>p:spPr</c> (see <see cref="CreateContentWriter"/>).</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="content">The writer of the content of chapter 10, or <see langword="null"/>.</param>
    /// <param name="addDefault"><see langword="true"/> to give a shape without geometry, a placeholder aside, its default when the read did not see its <c>p:spPr</c>; see <see cref="WriteGeometry"/>.</param>
    /// <returns><see langword="true"/> when anything was written; <see langword="false"/> when the shape has no geometry and nothing was kept, or is not a shape with <c>p:spPr</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="shape"/> is <see langword="null"/>.</exception>
    public static bool WriteContent(ShapeWriteServices services, Shape shape, ShapeChildWriter? content, bool addDefault)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(shape);
        if (!Allows(shape))
        {
            return false;
        }

        ShapeGeometryTable.Entry? entry = null;
        _ = services.State.Geometries?.TryGetEntry(shape, out entry);
        List<PreservedPayload> kept = ShapeWriteServices.Resolve(shape, Own(entry));
        bool hasChildren = HasChildren(kept);
        _ = kept.RemoveAll(payload => IsAhead(services, payload));
        var children = new PreservedChildWriter(services, kept);

        // The transform was written in front of the content; the read counted it as a known child when the file had one.
        if (services.State.Transforms is { } transforms && transforms.TryGetEntry(shape, out ShapeTransformTable.Entry? transform) && transform.ReadTransform is not null)
        {
            children.After(counting: true);
        }

        children.Before(0, counting: true);
        bool wrote = WriteGeometry(services, shape, addDefault);
        children.After(counting: entry?.ReadGeometry is not null);
        if (content is not null)
        {
            wrote |= content(services, shape);
        }

        children.Finish();
        return wrote || hasChildren;
    }

    /// <summary>Writes the geometry element of a shape, when it has one.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The shape.</param>
    /// <param name="addDefault">
    /// <see langword="true"/> to write the default geometry (<see cref="EffectiveGeometryResolver.GetDefault"/>) for a shape that has no geometry and is not a placeholder (FR-SHP-061,
    /// FR-IMG-009); a placeholder inherits its outline, and a shape that was read without geometry, or without <c>p:spPr</c>, keeps that absence. A connector gets it even as a placeholder.
    /// </param>
    /// <returns><see langword="true"/> when <c>a:prstGeom</c> or <c>a:custGeom</c> was written; <see langword="false"/> otherwise, before anything was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="shape"/> is <see langword="null"/>.</exception>
    public static bool WriteGeometry(ShapeWriteServices services, Shape shape, bool addDefault = false)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(shape);
        if (!Allows(shape))
        {
            return false;
        }

        if (PresetGeometryWriter.Write(services, shape) || CustomGeometryWriter.Write(services, shape))
        {
            return true;
        }

        ShapeGeometryTable.Entry? entry = null;
        _ = services.State.Geometries?.TryGetEntry(shape, out entry);
        bool wasReadWithout = entry is null ? shape.IsFromFile : entry.ReadGeometry is null;
        if (addDefault && !wasReadWithout && (shape.Placeholder is null || shape is Connector))
        {
            PresetGeometryWriter.Write(services, shape, EffectiveGeometryResolver.GetDefault(shape));
            return true;
        }

        return false;
    }

    /// <summary>
    /// Writes the attributes that the read kept on <c>p:spPr</c> into its start tag, behind the ones the writer wrote, and then hands over the <c>mc:AlternateContent</c> blocks and ignored
    /// elements that stood among its children.
    /// </summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The shape.</param>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="shape"/> is <see langword="null"/>.</exception>
    public static void WriteAttributes(ShapeWriteServices services, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(shape);
        ShapeGeometryTable.Entry? entry = null;
        _ = services.State.Geometries?.TryGetEntry(shape, out entry);
        List<PreservedPayload> own = ShapeWriteServices.Resolve(shape, Own(entry));
        services.WriteAttributes(own);
        PreservedXmlEmitter emitter = services.Session.Emitter;
        emitter.IsAhead = true;
        try
        {
            foreach (PreservedPayload payload in own)
            {
                if (IsAhead(services, payload))
                {
                    services.WritePayload(payload);
                }
            }
        }
        finally
        {
            emitter.IsAhead = false;
        }
    }

    // Chapter 10 reads and writes children of its own, so the place of what markup compatibility kept among them is not known here; and a block in front of the first child can hold a:xfrm, which is
    // written before the content. These are handed over before all children (spec 21 section 6.3). What the save decided for a block with items of its own, it writes where the anchor says.
    private static bool IsAhead(ShapeWriteServices services, PreservedPayload payload)
    {
        if (payload.Kind != PreservedKind.AlternateContent)
        {
            return payload.Mce?.Placement is { IsIgnored: true };
        }

        return payload.Anchor == PreservedAnchor.BeforeChild(0)
            || !services.Session.Layout.AlternateContent.TryGetBlock(payload, out AlternateContentBlock? block)
            || services.Session.Save.GetAction(block!) is AlternateContentAction.WriteInPlace or AlternateContentAction.WriteRecorded;
    }

    private static ImmutableArray<PreservedPayload> Own(ShapeGeometryTable.Entry? entry)
    {
        return entry is null || entry.PropertiesPreserved.IsDefault ? [] : entry.PropertiesPreserved;
    }

    private static bool HasChildren(List<PreservedPayload> kept)
    {
        foreach (PreservedPayload payload in kept)
        {
            if (payload.Kind != PreservedKind.Attribute)
            {
                return true;
            }
        }

        return false;
    }

    // The state of one read of p:spPr.
    private sealed class PropertiesWalk
    {
        private readonly ShapeReadServices _services;
        private readonly PptxPartReader _reader;
        private readonly Shape _shape;
        private readonly ShapeTransformTable _transforms;
        private readonly ShapeGeometryTable _geometries;
        private readonly ShapePropertiesChildReader? _content;
        private readonly bool _reportMissingTransform;
        private readonly ShapeChildTracker _tracker = new();
        private readonly List<PreservedPayload> _own = [];
        private int _collected;
        private bool _transformSeen;
        private bool _geometrySeen;

        public PropertiesWalk(
            ShapeReadServices services,
            PptxPartReader reader,
            Shape shape,
            ShapeTransformTable transforms,
            ShapeGeometryTable geometries,
            ShapePropertiesChildReader? content,
            bool reportMissingTransform)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(reader);
            ArgumentNullException.ThrowIfNull(shape);
            _services = services;
            _reader = reader;
            _shape = shape;
            _transforms = transforms;
            _geometries = geometries;
            _content = content;
            _reportMissingTransform = reportMissingTransform;
        }

        // Reads the p:spPr that the reader is on; it is always taken.
        public bool Read()
        {
            _ = _reader.MoveToElement();
            if (_reader.NodeType != XmlNodeType.Element)
            {
                throw new ArgumentException("The reader must be on the start tag of p:spPr.", "reader");
            }

            CollectIgnoredAttributes();
            using (_services.Enter(_shape, _tracker))
            {
                if (_reader.GetAttribute(BwMode) is { } token)
                {
                    _shape.SetBlackWhiteModeFromToken(token);
                }

                _collected = _shape.Preserved.Count;
                _ = _services.Recorder.RecordUnknownAttributes(s_isKnownAttribute);
                _ = s_noRows.ReadChildren(_services.Context, _reader, PartKind.Unknown, s_owner, OnChild);
                Collect();
            }

            if (!_transformSeen && _reportMissingTransform)
            {
                _ = TransformReader.ReportAbsent(_reader, _shape);
            }

            _geometries.SetPropertiesRead(_shape, [.. _own]);
            return true;
        }

        private void OnChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            // What markup compatibility kept in front of the child (an ignored element, an mc:AlternateContent block) stands between the children of p:spPr.
            Collect();
            bool known = false;
            if (string.Equals(child.Namespace, A, StringComparison.Ordinal))
            {
                switch (child.LocalName)
                {
                    case "xfrm" when !_transformSeen:
                        _transformSeen = true;
                        _transforms.SetRead(_shape, TransformReader.ReadTransform(_services.Context, reader, _services.Recorder));
                        known = true;
                        break;
                    case "prstGeom" when !_geometrySeen:
                        _geometrySeen = true;
                        _geometries.SetRead(_shape, PresetGeometryReader.Read(_services.Context, reader, _services.Recorder));
                        known = true;
                        break;
                    case "custGeom" when !_geometrySeen:
                        _geometrySeen = true;
                        _geometries.SetRead(_shape, CustomGeometryReader.Read(_services.Context, reader, _services.Recorder));
                        known = true;
                        break;
                    default:
                        break;
                }
            }

            // Chapter 10 reads its own children and keeps what it does not read of them; what it declines, and what nobody reads, is kept here.
            known = known || (_content is not null && _content(_services, reader, _shape));
            if (!known)
            {
                _services.Unhandled(in child, reader);
                Collect();
            }

            // The payloads that the reader of a child left on the shape belong to that child.
            _collected = _shape.Preserved.Count;
            _tracker.Add(known);
        }

        // Takes the attributes of p:spPr in ignored namespaces, which the recorder holds and gives to the next frame. A frame of a scratch node receives those of this element only: held attributes of an earlier
        // element go to the node that owns that element, so they are not taken for attributes of p:spPr.
        private void CollectIgnoredAttributes()
        {
            var scratch = new GroupShape();
            using (_services.Recorder.Enter(scratch))
            {
            }

            if (scratch.PreservedOrNull is not { Count: > 0 } ignored)
            {
                return;
            }

            int before = _shape.Preserved.Count;
            while (ignored.Count > 0)
            {
                PreservedPayload payload = ignored[0];
                ignored.RemoveAt(0);
                _shape.Preserved.Add(payload);
            }

            _collected = before;
            Collect();
        }

        // The payloads that the shape gained since the last child are the element's own.
        private void Collect()
        {
            PreservedContent content = _shape.Preserved;
            for (; _collected < content.Count; _collected++)
            {
                _own.Add(content[_collected]);
            }
        }
    }
}

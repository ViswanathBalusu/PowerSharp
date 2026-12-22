// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Pptx.Shapes;

/// <summary>
/// Writes <c>a:custGeom</c> (<c>CT_CustomGeometry2D</c>, ECMA-376 Part 1 section 20.1.9.8) from <see cref="CustomGeometry"/>, the counterpart of <see cref="CustomGeometryReader"/> (spec 09 section 3.5,
/// SR-SHP-052, SR-SHP-053, SR-SHP-058, SR-SHP-059, SR-SHP-060, FR-SHP-122).
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> The children are written in the order of the schema: <c>a:avLst</c>, <c>a:gdLst</c>, <c>a:ahLst</c>, <c>a:cxnLst</c>, <c>a:rect</c> and <c>a:pathLst</c>, whatever order the file had. Guides,
/// handles, sites, paths and commands are written in the order of the model; the attributes of each element are in schema order.
/// </para>
/// <para>
/// <b>Formulas.</b> A guide is written with <see cref="GuideFormula.Text"/>: the text of the file as long as the formula is unchanged, else the canonical form (FR-SHP-122). Values are literals in invariant digits
/// or guide names (<see cref="GeometryValue.ToString()"/>).
/// </para>
/// <para>
/// <b>Geometry that was read</b> (<see cref="ShapeGeometryTable.Entry.CustomRead"/>). A list is written when the file declared it, even empty, or when the model holds something for it, and not otherwise;
/// <c>a:rect</c> is written when the model has a text rectangle; <c>a:pathLst</c>, which the schema requires, is always written. A path attribute is written when its value is not the default of the schema
/// or when the file declared it at the default (<see cref="DeclaredPathAttributes"/>, SR-SHP-058). What the read kept of each element goes back where it was (<see cref="CustomGeometryRead.Preserved"/>, FR-SHP-028): the attributes
/// behind the ones the writer writes, and the children at the anchors of the read, among the generated ones; a payload the shape does not hold any more is left out.
/// </para>
/// <para>
/// <b>Geometry made through the API</b> (no read for the shape) is written in the form PowerPoint writes (SR-SHP-060): <c>a:avLst</c>, <c>a:gdLst</c>, <c>a:ahLst</c> and <c>a:cxnLst</c> are present even when
/// empty, and a geometry without a text rectangle gets <c>a:rect l="l" t="t" r="r" b="b"</c>. A path attribute at its default is left out.
/// </para>
/// <para>
/// <b>Values.</b> A path size outside <c>ST_PositiveCoordinate</c> is clamped and reported with PS0420, as every coordinate is; a fill mode that is not a member of <see cref="PathFillMode"/> is written as
/// <c>norm</c>.
/// </para>
/// <para>
/// <b>Wiring.</b> <see cref="Write(ShapeWriteServices, Shape)"/> has the shape of <see cref="ShapeChildWriter"/>: the writer of the content of <c>p:spPr</c> (chapter 10) calls <see cref="PresetGeometryWriter"/> after
/// <c>a:xfrm</c> and this writer when that returns <see langword="false"/>.
/// </para>
/// </remarks>
internal static class CustomGeometryWriter
{
    private static readonly PptxAttributeOrder s_guideOrder = new("name", "fmla");
    private static readonly PptxAttributeOrder s_xyHandleOrder = new("gdRefX", "minX", "maxX", "gdRefY", "minY", "maxY");
    private static readonly PptxAttributeOrder s_polarHandleOrder = new("gdRefR", "minR", "maxR", "gdRefAng", "minAng", "maxAng");
    private static readonly PptxAttributeOrder s_pointOrder = new("x", "y");
    private static readonly PptxAttributeOrder s_siteOrder = new("ang");
    private static readonly PptxAttributeOrder s_rectOrder = new("l", "t", "r", "b");
    private static readonly PptxAttributeOrder s_pathOrder = new("w", "h", "fill", "stroke", "extrusionOk");
    private static readonly PptxAttributeOrder s_arcOrder = new("wR", "hR", "stAng", "swAng");

    /// <summary>Writes the custom geometry of a shape, when it has some.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when <c>a:custGeom</c> was written; <see langword="false"/> when the shape has no custom geometry (none, or preset geometry), before anything was written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> or <paramref name="shape"/> is <see langword="null"/>.</exception>
    public static bool Write(ShapeWriteServices services, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(shape);
        if (services.State.Geometries?.Get(shape) is not CustomGeometry geometry)
        {
            return false;
        }

        Write(services, shape, geometry);
        return true;
    }

    /// <summary>Writes <c>a:custGeom</c> for a geometry, with what the read of the shape kept for it.</summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The shape that holds the geometry, whose payloads the read recorded.</param>
    /// <param name="geometry">The geometry.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Write(ShapeWriteServices services, Shape shape, CustomGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(geometry);
        CustomGeometryRead? read = null;
        if (services.State.Geometries is { } table && table.TryGetCustomRead(shape, out CustomGeometryRead found))
        {
            read = found;
        }

        var walk = new Walk(services, shape, read);
        walk.Write(geometry);
    }

    private static bool Declares(CustomGeometryRead? read, CustomGeometryChildren child)
    {
        return read is null || (read.Value.Children & child) != 0;
    }

    private static string FillToken(PathFillMode mode)
    {
        return mode switch
        {
            PathFillMode.None => "none",
            PathFillMode.Lighten => "lighten",
            PathFillMode.LightenLess => "lightenLess",
            PathFillMode.Darken => "darken",
            PathFillMode.DarkenLess => "darkenLess",
            _ => "norm",
        };
    }

    // The state of one write of a:custGeom.
    private sealed class Walk
    {
        private readonly ShapeWriteServices _services;
        private readonly PptxXmlWriter _writer;
        private readonly Shape _shape;
        private readonly CustomGeometryRead? _read;
        private readonly GeometryElementContent _content;

        public Walk(ShapeWriteServices services, Shape shape, CustomGeometryRead? read)
        {
            _services = services;
            _writer = services.Writer;
            _shape = shape;
            _read = read;
            _content = new GeometryElementContent(services, shape, GeometryElementContent.Custom);
        }

        public void Write(CustomGeometry geometry)
        {
            _writer.StartElement("a", "custGeom");
            List<PreservedPayload> kept = Kept(CustomGeometryElement.Geometry, 0);
            _services.WriteAttributes(kept);
            var children = new PreservedChildWriter(_services, kept);

            // A geometry made through the API is written in the form of PowerPoint; one that was read keeps the lists the file had (SR-SHP-060).
            WriteGuideList(children, "avLst", CustomGeometryElement.AdjustList, CustomGeometryChildren.AdjustList, geometry.AdjustValues);
            WriteGuideList(children, "gdLst", CustomGeometryElement.GuideList, CustomGeometryChildren.GuideList, geometry.Guides);
            WriteList(children, "ahLst", CustomGeometryElement.HandleList, CustomGeometryChildren.HandleList, geometry.Handles, WriteHandle);
            WriteList(children, "cxnLst", CustomGeometryElement.SiteList, CustomGeometryChildren.SiteList, geometry.ConnectionSites, WriteSite);
            WriteTextRect(children, geometry.TextRect);
            WriteList(children, "pathLst", CustomGeometryElement.PathList, CustomGeometryChildren.PathList, geometry.Paths, WritePath, required: true);

            children.Finish();
            _writer.EndElement();
        }

        // The payloads of an element as the shape holds them now.
        private List<PreservedPayload> Kept(CustomGeometryElement element, int index)
        {
            return ShapeWriteServices.Resolve(_shape, _read?.PreservedOf(element, index));
        }

        private void WriteGuideList(PreservedChildWriter parent, string name, CustomGeometryElement element, CustomGeometryChildren child, IReadOnlyList<GeometryGuide> guides)
        {
            string list = GeometryElementContent.Custom + "/" + name;
            WriteList(parent, name, element, child, guides, (guide, _) => WriteGuide(list, guide));
        }

        // One list of the geometry: written when the schema requires it, when it is not empty, and, if the geometry was made through the API or the file declared it, also when it is empty.
        private void WriteList<T>(
            PreservedChildWriter parent,
            string name,
            CustomGeometryElement element,
            CustomGeometryChildren child,
            IReadOnlyList<T> items,
            Action<T, int> writeItem,
            bool required = false)
        {
            if (!required && items.Count == 0 && !Declares(_read, child))
            {
                return;
            }

            parent.Before(0, counting: true);
            _writer.StartElement("a", name);
            List<PreservedPayload> kept = Kept(element, 0);
            _services.WriteAttributes(kept);
            var children = new PreservedChildWriter(_services, kept);
            for (int i = 0; i < items.Count; i++)
            {
                children.Before(0, counting: true);
                writeItem(items[i], i);
                children.After(counting: true);
            }

            children.Finish();
            _writer.EndElement();
            parent.After(counting: true);
        }

        private void WriteGuide(string list, GeometryGuide guide)
        {
            _writer.StartElement("a", "gd", s_guideOrder);
            _writer.WriteAttribute("name", PresetGeometryWriter.Encode(guide.Name));
            _writer.WriteAttribute("fmla", guide.Formula.Text);
            _content.WriteGuide(list, guide.Name);
            _writer.EndElement();
        }

        // The path of an element whose content is kept, when it is still the one that was read at its index.
        private string? PathOf<T>(string list, string element, int index, T item, IReadOnlyList<T>? read)
        {
            return !_content.IsEmpty && read is not null && index < read.Count && Equals(read[index], item) ? GeometryElementContent.At(list, element, index) : null;
        }

        private void WriteHandle(AdjustHandle handle, int index)
        {
            string? path = PathOf(CustomGeometryReader.HandleList, handle is XYHandle ? "ahXY" : "ahPolar", index, handle, _read?.Geometry.Handles);
            switch (handle)
            {
                case XYHandle xy:
                    _writer.StartElement("a", "ahXY", s_xyHandleOrder);
                    WriteName("gdRefX", xy.GuideX);
                    WriteValue("minX", xy.MinX);
                    WriteValue("maxX", xy.MaxX);
                    WriteName("gdRefY", xy.GuideY);
                    WriteValue("minY", xy.MinY);
                    WriteValue("maxY", xy.MaxY);
                    WritePoints(path, "pos", xy.Position);
                    _writer.EndElement();
                    break;
                case PolarHandle polar:
                    _writer.StartElement("a", "ahPolar", s_polarHandleOrder);
                    WriteName("gdRefR", polar.GuideRadius);
                    WriteValue("minR", polar.MinRadius);
                    WriteValue("maxR", polar.MaxRadius);
                    WriteName("gdRefAng", polar.GuideAngle);
                    WriteValue("minAng", polar.MinAngle);
                    WriteValue("maxAng", polar.MaxAngle);
                    WritePoints(path, "pos", polar.Position);
                    _writer.EndElement();
                    break;
                default:
                    break;
            }
        }

        private void WriteSite(ConnectionSite site, int index)
        {
            _writer.StartElement("a", "cxn", s_siteOrder);
            _writer.WriteAttribute("ang", site.Angle.ToString());
            string? path = PathOf(CustomGeometryReader.SiteList, "cxn", index, site, _read?.Geometry.ConnectionSites);
            WritePoints(path, "pos", site.Position);
            _writer.EndElement();
        }

        private void WriteTextRect(PreservedChildWriter parent, GeometryTextRect? rect)
        {
            // A geometry that was read has the rectangle of its model: a file without one is not given one (SR-SHP-060 is the form of API-made geometry).
            if (rect is null && _read is not null)
            {
                return;
            }

            parent.Before(0, counting: true);
            _writer.StartElement("a", "rect", s_rectOrder);
            if (rect is { } set)
            {
                _writer.WriteAttribute("l", set.Left.ToString());
                _writer.WriteAttribute("t", set.Top.ToString());
                _writer.WriteAttribute("r", set.Right.ToString());
                _writer.WriteAttribute("b", set.Bottom.ToString());
            }
            else
            {
                _writer.WriteAttribute("l", "l");
                _writer.WriteAttribute("t", "t");
                _writer.WriteAttribute("r", "r");
                _writer.WriteAttribute("b", "b");
            }

            List<PreservedPayload> kept = Kept(CustomGeometryElement.TextRect, 0);
            _services.WriteAttributes(kept);
            var children = new PreservedChildWriter(_services, kept);
            children.Finish();
            _writer.EndElement();
            parent.After(counting: true);
        }

        private void WritePath(GeometryPath path, int index)
        {
            DeclaredPathAttributes declared = DeclaredPathAttributes.None;
            if (_read is { } read && !read.PathAttributes.IsDefault && index < read.PathAttributes.Length)
            {
                declared = read.PathAttributes[index];
            }

            _writer.StartElement("a", "path", s_pathOrder);
            _writer.WriteCoordinate("w", new Length(path.Width), CoordinateType.PositiveCoordinate, (declared & DeclaredPathAttributes.Width) != 0 ? null : Length.Zero);
            _writer.WriteCoordinate("h", new Length(path.Height), CoordinateType.PositiveCoordinate, (declared & DeclaredPathAttributes.Height) != 0 ? null : Length.Zero);
            _writer.WriteAttribute("fill", FillToken(path.Fill), (declared & DeclaredPathAttributes.Fill) != 0 ? null : "norm");
            _writer.WriteBoolean("stroke", path.Stroke, (declared & DeclaredPathAttributes.Stroke) != 0 ? null : true);
            _writer.WriteBoolean("extrusionOk", path.ExtrusionOk, (declared & DeclaredPathAttributes.ExtrusionOk) != 0 ? null : true);

            List<PreservedPayload> kept = Kept(CustomGeometryElement.Path, index);
            _services.WriteAttributes(kept);
            var commands = new PreservedChildWriter(_services, kept);
            string? list = _content.IsEmpty ? null : GeometryElementContent.At(CustomGeometryReader.PathList, "path", index);
            IReadOnlyList<PathCommand>? declaredCommands = _read is { } known && index < known.Geometry.Paths.Count ? known.Geometry.Paths[index].Commands : null;
            for (int i = 0; i < path.Commands.Count; i++)
            {
                PathCommand command = path.Commands[i];
                commands.Before(0, counting: true);
                WriteCommand(command, list is null ? null : PathOf(list, NameOf(command), i, command, declaredCommands));
                commands.After(counting: true);
            }

            commands.Finish();
            _writer.EndElement();
        }

        private static string NameOf(PathCommand command)
        {
            return command switch
            {
                MoveToCommand => "moveTo",
                LineToCommand => "lnTo",
                ArcToCommand => "arcTo",
                QuadraticBezierToCommand => "quadBezTo",
                CubicBezierToCommand => "cubicBezTo",
                _ => "close",
            };
        }

        private void WriteCommand(PathCommand command, string? path)
        {
            switch (command)
            {
                case MoveToCommand move:
                    _writer.StartElement("a", "moveTo");
                    WritePoints(path, "pt", move.Point);
                    _writer.EndElement();
                    break;
                case LineToCommand line:
                    _writer.StartElement("a", "lnTo");
                    WritePoints(path, "pt", line.Point);
                    _writer.EndElement();
                    break;
                case ArcToCommand arc:
                    _writer.StartElement("a", "arcTo", s_arcOrder);
                    _writer.WriteAttribute("wR", arc.WidthRadius.ToString());
                    _writer.WriteAttribute("hR", arc.HeightRadius.ToString());
                    _writer.WriteAttribute("stAng", arc.StartAngle.ToString());
                    _writer.WriteAttribute("swAng", arc.SwingAngle.ToString());
                    _content.WriteLeaf(path);
                    _writer.EndElement();
                    break;
                case QuadraticBezierToCommand quad:
                    _writer.StartElement("a", "quadBezTo");
                    WritePoints(path, "pt", quad.Control, quad.End);
                    _writer.EndElement();
                    break;
                case CubicBezierToCommand cubic:
                    _writer.StartElement("a", "cubicBezTo");
                    WritePoints(path, "pt", cubic.Control1, cubic.Control2, cubic.End);
                    _writer.EndElement();
                    break;
                case CloseCommand:
                    _writer.StartElement("a", "close");
                    _content.WriteLeaf(path);
                    _writer.EndElement();
                    break;
                default:
                    break;
            }
        }

        // The points of an element, with what was kept for the element and for each of them.
        private void WritePoints(string? path, string element, params ReadOnlySpan<GeometryPoint> points)
        {
            _content.WriteAttributes(path);
            _content.WriteChildren(path, 0, isLast: false);
            for (int i = 0; i < points.Length; i++)
            {
                _writer.StartElement("a", element, s_pointOrder);
                _writer.WriteAttribute("x", points[i].X.ToString());
                _writer.WriteAttribute("y", points[i].Y.ToString());
                _content.WriteLeaf(path is null ? null : GeometryElementContent.At(path, element, i));
                _writer.EndElement();
                _content.WriteChildren(path, i + 1, isLast: i == points.Length - 1);
            }
        }

        private void WriteName(string attribute, string? name)
        {
            if (name is not null)
            {
                _writer.WriteAttribute(attribute, PresetGeometryWriter.Encode(name));
            }
        }

        private void WriteValue(string attribute, GeometryValue? value)
        {
            if (value is { } present)
            {
                _writer.WriteAttribute(attribute, present.ToString());
            }
        }
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Arrangement;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>The kind of shape that <see cref="AddShapeOperation"/> creates.</summary>
public enum AddShapeKind
{
    /// <summary>A preset shape.</summary>
    AutoShape,

    /// <summary>A text box.</summary>
    TextBox,

    /// <summary>A straight line between two points.</summary>
    Line,

    /// <summary>A connector between two ends.</summary>
    Connector,
}

/// <summary>How <see cref="AddShapeOperation"/> routes a connector.</summary>
public enum AddShapeRouting
{
    /// <summary>A straight line.</summary>
    Straight,

    /// <summary>Right angles.</summary>
    Elbow,

    /// <summary>Curves.</summary>
    Curved,

    /// <summary>Around other shapes; falls back to elbow with <c>PSA0918</c> when there is no way around them.</summary>
    Smart,
}

/// <summary>One end of a new connector: a shape with a connection site, or a point.</summary>
public sealed record ConnectorTargetJson
{
    /// <summary>Gets the ref of the shape the end is glued to.</summary>
    public string? Shape { get; init; }

    /// <summary>Gets the connection site, or <see langword="null"/> (<c>"auto"</c> in JSON) for the nearest one.</summary>
    [JsonConverter(typeof(SiteIndexConverter))]
    public int? Site { get; init; }

    /// <summary>Gets the horizontal position of a free end.</summary>
    public LengthJson? X { get; init; }

    /// <summary>Gets the vertical position of a free end.</summary>
    public LengthJson? Y { get; init; }
}

/// <summary>Creates an auto shape, text box, line or connector (spec 09 section 12.3, FR-SHP-410).</summary>
public sealed record AddShapeOperation() : DeckOperation("addShape")
{
    /// <summary>Gets the ref of the slide, layout, master, notes slide or group that receives the shape.</summary>
    public required string Parent { get; init; }

    /// <summary>Gets the kind of shape.</summary>
    [JsonConverter(typeof(AddShapeKindConverter))]
    public required AddShapeKind Kind { get; init; }

    /// <summary>Gets the <c>ST_ShapeType</c> token of an auto shape (default <c>rect</c>) or connector.</summary>
    public string? Preset { get; init; }

    /// <summary>Gets the frame of an auto shape or text box.</summary>
    public BoundsJson? Bounds { get; init; }

    /// <summary>Gets the start of a line.</summary>
    public PointJson? From { get; init; }

    /// <summary>Gets the end of a line.</summary>
    public PointJson? To { get; init; }

    /// <summary>Gets the start of a connector.</summary>
    public ConnectorTargetJson? Start { get; init; }

    /// <summary>Gets the end of a connector.</summary>
    public ConnectorTargetJson? End { get; init; }

    /// <summary>Gets the route of a connector.</summary>
    [JsonConverter(typeof(AddShapeRoutingConverter))]
    public AddShapeRouting? Routing { get; init; }

    /// <summary>Gets the adjust values, by name.</summary>
    public IReadOnlyDictionary<string, long>? Adjustments { get; init; }

    /// <summary>Gets the clockwise rotation in degrees, -3600 to 3600.</summary>
    [JsonPropertyName("rotation")]
    public double? Degrees { get; init; }

    /// <summary>Gets whether the shape is flipped horizontally.</summary>
    public bool? FlipH { get; init; }

    /// <summary>Gets whether the shape is flipped vertically.</summary>
    public bool? FlipV { get; init; }

    /// <summary>Gets the name, 1 to 255 characters.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the alternative text, up to 4,000 characters.</summary>
    public string? AltText { get; init; }

    /// <summary>Gets the title of the alternative text, up to 255 characters.</summary>
    public string? AltTitle { get; init; }

    /// <summary>Gets whether the shape is decorative.</summary>
    public bool? Decorative { get; init; }

    /// <summary>Gets the text of an auto shape or text box.</summary>
    public TextContentJson? Text { get; init; }

    /// <summary>Gets the z position among the shapes of the parent; 0 is the back and the default is the front.</summary>
    public int? ZIndex { get; init; }

    /// <summary>
    /// Gets the snapping options: the edges and middles of an auto shape or a text box snap to the other shapes of the parent and to the slide, its size
    /// unchanged; lines and connectors do not snap. The result data lists the guides.
    /// </summary>
    public SnapJson? Snap { get; init; }
}

internal sealed class AddShapeKindConverter() : JsonStringEnumConverter<AddShapeKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class AddShapeRoutingConverter() : JsonStringEnumConverter<AddShapeRouting>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal static class AddShapeOperations
{
    private const int MaxName = 255;
    private const int MaxAltText = 4_000;

    private static readonly PresetShape[] s_connectorPresets =
    [
        PresetShape.StraightConnector1,
        PresetShape.BentConnector2, PresetShape.BentConnector3, PresetShape.BentConnector4, PresetShape.BentConnector5,
        PresetShape.CurvedConnector2, PresetShape.CurvedConnector3, PresetShape.CurvedConnector4, PresetShape.CurvedConnector5,
    ];

    public static void Validate(AddShapeOperation operation, ValidationContext context)
    {
        CheckMembers(operation, context);
        CheckValues(operation, context);
        PresetShape preset = CheckPreset(operation, context);
        ShapeCollection? parent = CheckParent(operation.Parent, "/parent", context);
        SlideSize slide = context.Presentation.SlideSize;
        SnapOperations.Validate(operation.Snap, context, slide.Width);
        if (parent is not null && operation.ZIndex is { } index && (index < 0 || index > parent.Count))
        {
            context.Report(PsaCodes.ValueOutOfRange, "/zIndex", "zIndex is outside the shapes of the parent.", null, ["0 to " + Number(parent.Count)], Number(index), "Use a position from 0 (back) to the count of shapes, or leave zIndex out.");
        }

        Rect2D bounds = default;
        bool framed = operation.Bounds is { } box && box.TryResolve(context, "/bounds", slide, out bounds);
        if (operation.Kind == AddShapeKind.Line && operation.From is { } from && operation.To is { } to)
        {
            bool a = from.TryResolve(context, "/from", slide, out Point2D first);
            bool b = to.TryResolve(context, "/to", slide, out Point2D second);
            if (a && b)
            {
                CheckDistance(context, first, second, "/to");
            }
        }

        if (operation.Kind == AddShapeKind.Connector)
        {
            CheckEnd(context, operation.Start, "/start", parent, slide);
            CheckEnd(context, operation.End, "/end", parent, slide);
        }

        if (operation.Text is { } text)
        {
            TextContent.Validate(text, context, "/text");
        }

        CheckAdjustments(operation, context, preset, framed ? bounds : default);

        if (parent is not null && operation.Name is { } name && parent.Count > 0 && NameIsUsed(parent[0].Tree!.Shapes, name))
        {
            _ = ShapeOperationErrors.Report(context, "/name", ShapeOperationErrors.DuplicateShapeName(name, name + " 2"));
        }

        if (operation.Decorative == true && (operation.AltText is not null || operation.AltTitle is not null))
        {
            _ = ShapeOperationErrors.Report(context, "/decorative", ShapeOperationErrors.DecorativeWithAltText());
        }
    }

    public static void Apply(AddShapeOperation operation, ApplyContext context)
    {
        ShapeCollection parent = ParentOf(context.ResolveReference<object>(operation.Parent))!;
        SlideSize slide = context.Presentation.SlideSize;
        PresetShape preset = operation.Preset is { } token && PresetShapeTokens.TryParse(token, out PresetShape parsed) ? parsed : PresetShape.Unknown;
        Rect2D box = default;
        if (operation.Kind is AddShapeKind.AutoShape or AddShapeKind.TextBox)
        {
            box = BoundsOf(operation, slide);
            if (SnapOperations.Wanted(operation.Snap))
            {
                box = Snap(operation, context, parent, box, slide);
            }
        }

        Shape shape = operation.Kind switch
        {
            AddShapeKind.AutoShape => parent.InsertAutoShape(operation.ZIndex ?? parent.Count, preset == PresetShape.Unknown ? PresetShape.Rectangle : preset, box),
            AddShapeKind.TextBox => parent.AddTextBox(box),
            AddShapeKind.Line => parent.AddLine(PointOf(operation.From!, slide), PointOf(operation.To!, slide)),
            _ => AddConnector(operation, context, parent, slide, preset),
        };

        if (operation.Adjustments is { Count: > 0 } adjustments)
        {
            var geometry = (PresetGeometry)shape.CurrentGeometry;
            foreach ((string name, long value) in adjustments.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
            {
                geometry = geometry.WithAdjustment(name, value);
            }

            shape.DeclaredGeometry = geometry;
        }

        if (operation.Degrees is not null || operation.FlipH is not null || operation.FlipV is not null)
        {
            Angle? rotation = operation.Degrees is { } degrees ? Angle.FromDegrees(degrees).Normalize() : null;
            shape.Transform = new DeclaredTransform(null, null, rotation, operation.FlipH, operation.FlipV);
        }

        if (operation.Name is { } newName)
        {
            shape.Name = newName;
        }

        if (operation.AltText is { } altText)
        {
            shape.AltText = altText;
        }

        if (operation.AltTitle is { } altTitle)
        {
            shape.AltTextTitle = altTitle;
        }

        if (operation.Decorative == true)
        {
            shape.IsDecorative = true;
        }

        if (operation.Text is { } text && shape is AutoShape { TextBody: { } body })
        {
            TextContent.Apply(text, body, context);
        }

        if (operation.ZIndex is { } index && operation.Kind != AddShapeKind.AutoShape && index < parent.Count - 1)
        {
            parent.Move(parent.Count - 1, index);
        }

        context.ReportCreated(ElementRef.Of(shape));
    }

    private static Connector AddConnector(AddShapeOperation operation, ApplyContext context, ShapeCollection parent, SlideSize slide, PresetShape preset)
    {
        Shape? start = operation.Start!.Shape is { } a ? context.ResolveReference<Shape>(a) : null;
        Shape? end = operation.End!.Shape is { } b ? context.ResolveReference<Shape>(b) : null;
        Connector connector = parent.AddStraightConnector();
        ResolvedEnd[] starts = Candidates(start, operation.Start, operation.End, slide);
        ResolvedEnd[] ends = Candidates(end, operation.End, operation.Start, slide);
        bool sameShape = start is not null && ReferenceEquals(start, end) && operation.Start.Site is null && operation.End.Site is null;
        (int i, int j) = Rerouter.FindNearest(starts, ends, sameShape);
        ResolvedEnd from = start is null ? ResolvedEnd.Free(starts[i].X, starts[i].Y, ends[j].X, ends[j].Y) : starts[i];
        ResolvedEnd to = end is null ? ResolvedEnd.Free(ends[j].X, ends[j].Y, from.X, from.Y) : ends[j];
        ConnectorRouting routing = RoutingOf(operation, preset);
        connector.Start = start is null ? null : new ConnectionEnd(start.Id, operation.Start.Site ?? i);
        connector.End = end is null ? null : new ConnectionEnd(end.Id, operation.End.Site ?? j);
        ConnectorRouter.Apply(connector, ConnectorRouter.Route(from, to, routing, connector.CurrentGeometry));
        if (preset != PresetShape.Unknown && ((PresetGeometry)connector.CurrentGeometry).Preset != preset)
        {
            connector.DeclaredGeometry = PresetGeometry.Create(preset);
        }

        if (operation.Routing == AddShapeRouting.Smart && !SmartRouter.TryRoute(connector))
        {
            ShapeOperationErrors.Report(context, "/routing", ShapeOperationErrors.SmartRoutingFellBack("no route leads around the shapes"));
        }

        if (operation.Name is null)
        {
            string name = context.Presentation.ShapeNaming.GetPresetName(((PresetGeometry)connector.CurrentGeometry).Preset);
            connector.Name = connector.HasId ? name + " " + Number(connector.Id - 1) : name;
        }

        return connector;
    }

    // The sites of a shape, or the one point of a free end.
    private static ResolvedEnd[] Candidates(Shape? shape, ConnectorTargetJson end, ConnectorTargetJson other, SlideSize slide)
    {
        if (shape is not null)
        {
            ResolvedEnd[] sites = ConnectionResolver.ResolveAll(shape);
            return end.Site is { } index ? [sites[index]] : sites;
        }

        Point2D point = new(end.X!.Resolve(slide.Width), end.Y!.Resolve(slide.Height));
        Point2D toward = other.Shape is null ? new Point2D(other.X!.Resolve(slide.Width), other.Y!.Resolve(slide.Height)) : point;
        return [ResolvedEnd.Free(point.X.Emu, point.Y.Emu, toward.X.Emu, toward.Y.Emu)];
    }

    private static ConnectorRouting RoutingOf(AddShapeOperation operation, PresetShape preset)
    {
        return operation.Routing switch
        {
            AddShapeRouting.Straight => ConnectorRouting.Straight,
            AddShapeRouting.Elbow or AddShapeRouting.Smart => ConnectorRouting.Elbow,
            AddShapeRouting.Curved => ConnectorRouting.Curved,
            _ => preset == PresetShape.Unknown ? ConnectorRouting.Straight : FamilyOf(preset),
        };
    }

    private static ConnectorRouting FamilyOf(PresetShape preset)
    {
        return preset == PresetShape.StraightConnector1 ? ConnectorRouting.Straight
            : preset is >= PresetShape.BentConnector2 and <= PresetShape.BentConnector5 ? ConnectorRouting.Elbow
            : ConnectorRouting.Curved;
    }

    private static void CheckMembers(AddShapeOperation operation, ValidationContext context)
    {
        AddShapeKind kind = operation.Kind;
        bool framed = kind is AddShapeKind.AutoShape or AddShapeKind.TextBox;
        Need(context, "bounds", operation.Bounds is not null, framed, framed);
        Need(context, "from", operation.From is not null, kind == AddShapeKind.Line, kind == AddShapeKind.Line);
        Need(context, "to", operation.To is not null, kind == AddShapeKind.Line, kind == AddShapeKind.Line);
        Need(context, "start", operation.Start is not null, kind == AddShapeKind.Connector, kind == AddShapeKind.Connector);
        Need(context, "end", operation.End is not null, kind == AddShapeKind.Connector, kind == AddShapeKind.Connector);
        Need(context, "routing", operation.Routing is not null, false, kind == AddShapeKind.Connector);
        Need(context, "preset", operation.Preset is not null, false, kind is AddShapeKind.AutoShape or AddShapeKind.Connector);
        Need(context, "text", operation.Text is not null, false, framed);
    }

    private static void Need(ValidationContext context, string member, bool given, bool required, bool allowed)
    {
        if (required && !given)
        {
            context.Report(PsaCodes.SchemaViolation, "/" + member, "addShape of this kind needs " + member + ".", null, [member], "none", "Give " + member + ".");
        }
        else if (given && !allowed)
        {
            context.Report(PsaCodes.SchemaViolation, "/" + member, "addShape of this kind does not take " + member + ".", null, ["no " + member], member, "Leave " + member + " out.");
        }
    }

    private static void CheckValues(AddShapeOperation operation, ValidationContext context)
    {
        if (operation.Degrees is { } degrees && !(degrees >= -3600 && degrees <= 3600))
        {
            context.Report(PsaCodes.ValueOutOfRange, "/rotation", "rotation is -3600 to 3600 degrees.", null, ["-3600 to 3600"], degrees.ToString(CultureInfo.InvariantCulture), "Give degrees from -3600 to 3600.");
        }

        CheckNames(context, operation.Name, operation.AltText, operation.AltTitle);
    }

    /// <summary>Checks the name and the alternative texts of a new shape of any kind.</summary>
    internal static void CheckNames(ValidationContext context, string? shapeName, string? altText, string? altTitle)
    {
        if (shapeName is { } name && (name.Length is 0 or > MaxName || name.Any(char.IsControl)))
        {
            context.Report(PsaCodes.ValueOutOfRange, "/name", "A name is 1 to 255 characters without control characters.", null, ["1 to 255 characters"], Number(name.Length) + " characters", "Give a shorter name without control characters.");
        }

        CheckText(context, altText, "/altText", MaxAltText);
        CheckText(context, altTitle, "/altTitle", MaxName);
    }
    private static void CheckText(ValidationContext context, string? value, string pointer, int limit)
    {
        if (value is not null && (value.Length > limit || value.Contains('\0', StringComparison.Ordinal)))
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer, "The text is too long or holds U+0000.", null, ["up to " + Number(limit) + " characters"], Number(value.Length) + " characters", "Shorten the text.");
        }
    }

    private static PresetShape CheckPreset(AddShapeOperation operation, ValidationContext context)
    {
        if (operation.Preset is not { } token)
        {
            return PresetShape.Unknown;
        }

        if (!PresetShapeTokens.TryParse(token, out PresetShape preset))
        {
            var nearest = PresetCatalog.Suggest(token).Select(static entry => (entry.Token, entry.Name)).ToList();
            _ = ShapeOperationErrors.Report(context, "/preset", ShapeOperationErrors.UnknownPreset(token, nearest));
            return PresetShape.Unknown;
        }

        if (operation.Kind != AddShapeKind.Connector)
        {
            return preset;
        }

        if (!s_connectorPresets.Contains(preset))
        {
            context.Report(PsaCodes.ValueOutOfRange, "/preset", "The preset is not a connector preset.", null, s_connectorPresets.Select(PresetShapeTokens.ToToken).ToArray(), token, "Use a connector preset such as bentConnector3.");
            return PresetShape.Unknown;
        }

        if (operation.Routing is not null && RoutingOf(operation, preset) != FamilyOf(preset))
        {
            context.Report(PsaCodes.ValueOutOfRange, "/preset", "The preset does not match the routing.", null, ["a preset of the routing"], token, "Leave preset or routing out, or make them agree.");
        }

        return preset;
    }

    internal static ShapeCollection? ParentOf(object node)
    {
        return node switch
        {
            GroupShape group => group.Shapes,
            Slide slide => slide.Shapes.Shapes,
            SlideLayout layout => layout.Shapes.Shapes,
            SlideMaster master => master.Shapes.Shapes,
            NotesSlide notes => notes.Shapes.Shapes,
            _ => null,
        };
    }

    internal static ShapeCollection? CheckParent(string parent, string pointer, ValidationContext context)
    {
        if (!context.TryResolveTarget(parent, pointer, out object? node))
        {
            return null;
        }

        ShapeCollection? shapes = ParentOf(node);
        if (shapes is null)
        {
            string found = node is Shape shape ? shape.Kind.ToString() : node.GetType().Name;
            _ = ShapeOperationErrors.Report(context, pointer, ShapeOperationErrors.ParentCannotHoldShapes(found, ["slide", "layout", "master", "notes", "group"]));
        }

        return shapes;
    }

    private static void CheckEnd(ValidationContext context, ConnectorTargetJson? end, string pointer, ShapeCollection? parent, SlideSize slide)
    {
        if (end is null)
        {
            return;
        }

        bool point = end.X is not null && end.Y is not null;
        if (end.Shape is null ? !point || end.Site is not null : end.X is not null || end.Y is not null)
        {
            context.Report(PsaCodes.SchemaViolation, pointer, "An end is a shape with a site, or a point with x and y.", null, ["shape and site", "x and y"], "a mix or a part", "Give {shape, site} or {x, y}.");
            return;
        }

        if (end.Shape is null)
        {
            _ = BoundsJson.TryResolveCoordinate(context, end.X!, pointer + "/x", slide.Width, out _);
            _ = BoundsJson.TryResolveCoordinate(context, end.Y!, pointer + "/y", slide.Height, out _);
            return;
        }

        if (!context.TryResolveTarget(end.Shape, pointer + "/shape", out Shape? shape))
        {
            return;
        }

        string target = ElementRef.Of(shape).ToString();
        if (parent is not null && parent.Count > 0 && !ReferenceEquals(shape.Tree, parent[0].Tree))
        {
            _ = ShapeOperationErrors.Report(context, pointer + "/shape", ShapeOperationErrors.DifferentParents([(target, shape.Tree!.DiagnosticName)]), target);
            return;
        }

        int sites = ConnectionResolver.ResolveAll(shape).Length;
        if (sites == 0)
        {
            context.Report(PsaCodes.WrongTargetKind, pointer + "/shape", "The shape has no connection sites.", target, ["a shape with connection sites"], shape.Kind.ToString(), "Connect to a shape that has connection sites, or give a point.");
        }
        else if (end.Site is { } site && (uint)site >= (uint)sites)
        {
            _ = ShapeOperationErrors.Report(context, pointer + "/site", ShapeOperationErrors.SiteOutOfRange(site, sites), target);
        }
    }

    private static void CheckDistance(ValidationContext context, Point2D first, Point2D second, string pointer)
    {
        foreach (long distance in (ReadOnlySpan<long>)[(second.X - first.X).Abs().Emu, (second.Y - first.Y).Abs().Emu])
        {
            if (distance > Length.MaxCoordinate.Emu)
            {
                _ = ShapeOperationErrors.Report(context, pointer, ShapeOperationErrors.CoordinateOutOfRange(distance));
                return;
            }
        }
    }

    private static void CheckAdjustments(AddShapeOperation operation, ValidationContext context, PresetShape preset, Rect2D bounds)
    {
        if (operation.Adjustments is not { Count: > 0 } adjustments || (operation.Preset is not null && preset == PresetShape.Unknown))
        {
            return;
        }

        if (preset == PresetShape.Unknown)
        {
            // Without a preset, the router chooses the geometry of a connector, so there is no list of names to check against.
            preset = operation.Kind == AddShapeKind.Line ? PresetShape.Line
                : operation.Kind == AddShapeKind.Connector ? PresetShape.StraightConnector1
                : PresetShape.Rectangle;
        }

        IReadOnlyList<AdjustmentInfo> infos = PresetGeometry.Create(preset).DescribeAdjustments(bounds.Width, bounds.Height);
        var ranges = infos.Select(static info => new AdjustmentRange(info.Name, info.DefaultValue, info.Minimum ?? -GeometryValue.MaxLiteralMagnitude, info.Maximum ?? GeometryValue.MaxLiteralMagnitude)).ToList();
        string name = PresetShapeTokens.ToToken(preset);
        foreach ((string key, long value) in adjustments.OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            int index = ranges.FindIndex(range => string.Equals(range.Name, key, StringComparison.Ordinal));
            if (index < 0)
            {
                _ = ShapeOperationErrors.Report(context, "/adjustments", ShapeOperationErrors.UnknownAdjustment(key, name, ranges));
            }
            else if (value < ranges[index].Minimum || value > ranges[index].Maximum)
            {
                _ = ShapeOperationErrors.Report(context, "/adjustments/" + key, ShapeOperationErrors.AdjustmentOutOfRange(ranges[index], value, name));
            }
        }
    }

    private static bool NameIsUsed(ShapeCollection shapes, string name)
    {
        var open = new Stack<ShapeCollection>();
        open.Push(shapes);
        while (open.TryPop(out ShapeCollection? level))
        {
            foreach (Shape shape in level)
            {
                if (string.Equals(shape.Name, name, StringComparison.Ordinal))
                {
                    return true;
                }

                if (shape is GroupShape group)
                {
                    open.Push(group.Shapes);
                }
            }
        }

        return false;
    }

    private static Rect2D Snap(AddShapeOperation operation, ApplyContext context, ShapeCollection parent, Rect2D box, SlideSize slide)
    {
        bool inGroup = context.ResolveReference<object>(operation.Parent) is GroupShape;
        var candidates = SmartGuides.Collect(parent, [], inGroup ? null : new Size2D(slide.Width, slide.Height));
        var frame = new GuideRect(box.X.Emu, box.Y.Emu, box.Width.Emu, box.Height.Emu);
        GuideRect covered = SmartGuides.BoundsOf(frame, operation.Degrees ?? 0);
        SnapResult result = SnapSolver.Move(candidates, covered, SnapOperations.Tolerance(operation.Snap!, slide.Width));
        SnapOperations.Report(context, result.Guides);
        return new Rect2D(new Length(frame.X + result.Bounds.X - covered.X), new Length(frame.Y + result.Bounds.Y - covered.Y), box.Width, box.Height);
    }

    private static Rect2D BoundsOf(AddShapeOperation operation, SlideSize slide)
    {
        BoundsJson bounds = operation.Bounds!;
        return new Rect2D(bounds.X.Resolve(slide.Width), bounds.Y.Resolve(slide.Height), bounds.Width.Resolve(slide.Width), bounds.Height.Resolve(slide.Height));
    }

    private static Point2D PointOf(PointJson point, SlideSize slide)
    {
        return new Point2D(point.X.Resolve(slide.Width), point.Y.Resolve(slide.Height));
    }

    private static string Number(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}

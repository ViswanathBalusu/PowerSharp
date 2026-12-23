// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Shapes;

/// <summary>One end of a connector: a shape and one of its connection sites.</summary>
public sealed record ConnectorEndJson
{
    /// <summary>Gets the ref of the shape the end is glued to.</summary>
    public required string Shape { get; init; }

    /// <summary>Gets the index of the connection site, or <see langword="null"/> (<c>"auto"</c> in JSON) for the site nearest to the other end.</summary>
    [JsonConverter(typeof(SiteIndexConverter))]
    public int? Site { get; init; }
}

/// <summary>Glues a connector to two shapes and routes it, adding the connector when none is named (spec 09 section 12.3, FR-SHP-422).</summary>
public sealed record ConnectShapesOperation() : DeckOperation("connectShapes")
{
    /// <summary>Gets the ref of the connector to change, or <see langword="null"/> to add one next to the start shape.</summary>
    public string? Connector { get; init; }

    /// <summary>Gets the start; required for a new connector, else <see langword="null"/> keeps it.</summary>
    public ConnectorEndJson? Start { get; init; }

    /// <summary>Gets the end; required for a new connector, else <see langword="null"/> keeps it.</summary>
    public ConnectorEndJson? End { get; init; }

    /// <summary>Gets the kind of route, or <see langword="null"/> to keep the kind of the connector (straight for a new one).</summary>
    [JsonConverter(typeof(ConnectorRoutingConverter))]
    public ConnectorRouting? Routing { get; init; }

    /// <summary>Gets a value indicating whether a move lock of the existing connector is ignored.</summary>
    public bool OverrideLocks { get; init; }
}

internal sealed class ConnectorRoutingConverter() : JsonStringEnumConverter<ConnectorRouting>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

// "auto" is null; a number is a site index.
internal sealed class SiteIndexConverter : JsonConverter<int?>
{
    public override bool HandleNull => true;

    public override int? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null || (reader.TokenType == JsonTokenType.String && reader.ValueTextEquals("auto")))
        {
            return null;
        }

        return reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out int site)
            ? site
            : throw new JsonException("A connection site is a site index or \"auto\".");
    }

    public override void Write(Utf8JsonWriter writer, int? value, JsonSerializerOptions options)
    {
        if (value is { } site)
        {
            writer.WriteNumberValue(site);
        }
        else
        {
            writer.WriteStringValue("auto");
        }
    }
}

internal static class ConnectShapesOperations
{
    public static void Validate(ConnectShapesOperation operation, ValidationContext context)
    {
        Connector? connector = null;
        if (operation.Connector is null)
        {
            if (operation.Start is null || operation.End is null)
            {
                context.Report(PsaCodes.SchemaViolation, operation.Start is null ? "/start" : "/end", "A new connector needs start and end.", null, ["start and end"], "one missing", "Give start and end, or name an existing connector in connector.");
                return;
            }
        }
        else if (!context.TryResolveTarget(operation.Connector, "/connector", out connector))
        {
            return;
        }
        else if (operation.Start is null && operation.End is null)
        {
            context.Report(PsaCodes.SchemaViolation, "/start", "connectShapes of an existing connector needs start or end.", null, ["start", "end"], "neither", "Give the end to glue, or use rerouteConnector to move both ends to the nearest sites.");
            return;
        }

        if (connector is not null)
        {
            _ = ShapeTargets.CheckLock(context, connector, ShapeLockFlags.Move, "move", operation.OverrideLocks, "/connector");
        }

        Shape? start = CheckEnd(context, operation.Start, "/start", connector);
        Shape? end = CheckEnd(context, operation.End, "/end", connector);
        ShapeTree? tree = connector?.Tree ?? start?.Tree;
        foreach ((Shape? shape, string pointer) in (ReadOnlySpan<(Shape?, string)>)[(start, "/start/shape"), (end, "/end/shape")])
        {
            if (shape is not null && tree is not null && !ReferenceEquals(shape.Tree, tree))
            {
                _ = ShapeOperationErrors.Report(
                    context,
                    pointer,
                    ShapeOperationErrors.DifferentParents([(ElementRef.Of(shape).ToString(), shape.Tree!.DiagnosticName)]),
                    ElementRef.Of(shape).ToString());
            }
        }
    }

    public static void Apply(ConnectShapesOperation operation, ApplyContext context)
    {
        Shape? start = operation.Start is null ? null : context.ResolveReference<Shape>(operation.Start.Shape);
        Shape? end = operation.End is null ? null : context.ResolveReference<Shape>(operation.End.Shape);
        Connector connector = operation.Connector is null
            ? ShapeTargets.SiblingsOf(start!).AddStraightConnector()
            : context.ResolveTarget<Connector>(operation.Connector);
        var changes = ConnectorChanges.Capture(context, [connector.Tree!], [connector]);

        ResolvedEnd? keptStart = start is null ? ConnectionResolver.ResolveAttached(connector, isStart: true) : null;
        ResolvedEnd? keptEnd = end is null ? ConnectionResolver.ResolveAttached(connector, isStart: false) : null;
        (ResolvedEnd freeStart, ResolvedEnd freeEnd) = start is null || end is null ? ConnectionResolver.Complete(connector, keptStart, keptEnd) : default;
        ResolvedEnd[] starts = Candidates(start, operation.Start?.Site, freeStart);
        ResolvedEnd[] ends = Candidates(end, operation.End?.Site, freeEnd);

        // The nearest pair; on one shape the two ends take different sites when "auto" has a choice.
        bool sameShape = start is not null && ReferenceEquals(start, end) && operation.Start!.Site is null && operation.End!.Site is null;
        (int i, int j) = Rerouter.FindNearest(starts, ends, sameShape);
        ResolvedEnd from = start is null && keptStart is null ? ResolvedEnd.Free(starts[i].X, starts[i].Y, ends[j].X, ends[j].Y) : starts[i];
        ResolvedEnd to = end is null && keptEnd is null ? ResolvedEnd.Free(ends[j].X, ends[j].Y, from.X, from.Y) : ends[j];

        ConnectionEnd? glueStart = start is null ? connector.Start : new ConnectionEnd(start.Id, operation.Start!.Site ?? i);
        ConnectionEnd? glueEnd = end is null ? connector.End : new ConnectionEnd(end.Id, operation.End!.Site ?? j);
        ConnectorRouting routing = operation.Routing ?? ConnectorRouter.GetRouting(connector.CurrentGeometry) ?? ConnectorRouting.Straight;
        connector.Start = glueStart;
        connector.End = glueEnd;
        ConnectorRouter.Apply(connector, ConnectorRouter.Route(from, to, routing, connector.CurrentGeometry));
        if (routing == ConnectorRouting.Smart && !SmartRouter.TryRoute(connector))
        {
            ShapeOperationErrors.Report(context, "/routing", ShapeOperationErrors.SmartRoutingFellBack("no route leads around the shapes"));
        }

        if (operation.Connector is null)
        {
            context.ReportCreated(ElementRef.Of(connector));
        }
        else
        {
            changes.Report(context);
        }
    }

    private static ResolvedEnd[] Candidates(Shape? shape, int? site, ResolvedEnd kept)
    {
        if (shape is null)
        {
            return [kept];
        }

        ResolvedEnd[] sites = ConnectionResolver.ResolveAll(shape);
        return site is { } index ? [sites[index]] : sites;
    }

    private static Shape? CheckEnd(ValidationContext context, ConnectorEndJson? end, string pointer, Connector? connector)
    {
        if (end is null || !context.TryResolveTarget(end.Shape, pointer + "/shape", out Shape? shape))
        {
            return null;
        }

        string target = ElementRef.Of(shape).ToString();
        if (ReferenceEquals(shape, connector))
        {
            context.Report(PsaCodes.ValueOutOfRange, pointer + "/shape", "A connector cannot be glued to itself.", target, ["another shape"], target, "Name the shape the end is to be glued to.");
            return null;
        }

        int sites = ConnectionResolver.ResolveAll(shape).Length;
        if (sites == 0)
        {
            context.Report(PsaCodes.WrongTargetKind, pointer + "/shape", "The shape has no connection sites.", target, ["a shape with connection sites"], shape.Kind.ToString(), "Connect to a shape that has connection sites, such as a shape inside a group.");
            return null;
        }

        if (end.Site is { } site && (uint)site >= (uint)sites)
        {
            _ = ShapeOperationErrors.Report(context, pointer + "/site", ShapeOperationErrors.SiteOutOfRange(site, sites), target);
        }

        return shape;
    }
}

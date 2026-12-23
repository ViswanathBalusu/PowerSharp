// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Primitives;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Shapes;

/// <summary>PSL0903: a free connector end that lies near a connection site.</summary>
internal sealed class NearMissConnectorRule : ILintRule
{
    private const string Distance = "maxDistance";

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL0903",
        LintRuleTarget.Slide,
        [new LintThreshold(Distance, 6, 0.1, 100, "The largest distance, in points, between a free end and the site it was meant for.")]);

    public void Check(LintContext context)
    {
        double limit = context.GetThreshold(Distance) * Length.EmuPerPoint;
        List<Shape> shapes = ShapeRules.AllOf(context);
        ConnectorSites? sites = null;
        foreach (Shape shape in shapes)
        {
            if (shape is not Connector connector || ConnectorSites.IsBroken(connector, connector.Start) || ConnectorSites.IsBroken(connector, connector.End)
                || (connector.Start is not null && connector.End is not null))
            {
                continue;
            }

            context.CancellationToken.ThrowIfCancellationRequested();
            sites ??= new ConnectorSites(shapes);
            (ResolvedEnd start, ResolvedEnd end) = ConnectionResolver.Resolve(connector);
            ConnectorEndJson? glueStart = connector.Start is null ? sites.Nearest(start.X, start.Y, limit) : null;
            ConnectorEndJson? glueEnd = connector.End is null ? sites.Nearest(end.X, end.Y, limit) : null;
            if (glueStart is null && glueEnd is null)
            {
                continue;
            }

            var reference = ElementRef.Of(connector);
            context.Report(
                reference,
                glueStart is null ? "Its end lies near a site." : glueEnd is null ? "Its start lies near a site." : "Both ends lie near sites.",
                suggestedOps: [new ConnectShapesOperation { Connector = reference.ToString(), Start = glueStart, End = glueEnd }]);
        }
    }
}

/// <summary>PSL0904: a connector end that names a shape or a site that does not exist.</summary>
internal sealed class BrokenConnectorRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL0904", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        List<Shape> shapes = ShapeRules.AllOf(context);
        ConnectorSites? sites = null;
        foreach (Shape shape in shapes)
        {
            if (shape is not Connector connector)
            {
                continue;
            }

            bool brokenStart = ConnectorSites.IsBroken(connector, connector.Start);
            bool brokenEnd = ConnectorSites.IsBroken(connector, connector.End);
            if (!brokenStart && !brokenEnd)
            {
                continue;
            }

            context.CancellationToken.ThrowIfCancellationRequested();
            sites ??= new ConnectorSites(shapes);
            (ResolvedEnd start, ResolvedEnd end) = ConnectionResolver.Complete(
                connector,
                brokenStart ? null : ConnectionResolver.ResolveAttached(connector, isStart: true),
                brokenEnd ? null : ConnectionResolver.ResolveAttached(connector, isStart: false));
            ConnectorEndJson? glueStart = brokenStart ? Repair(connector, connector.Start!.Value, start, sites) : null;
            ConnectorEndJson? glueEnd = brokenEnd ? Repair(connector, connector.End!.Value, end, sites) : null;
            var reference = ElementRef.Of(connector);
            context.Report(
                reference,
                brokenStart && brokenEnd ? "Both ends are broken." : brokenStart ? "The start is broken." : "The end is broken.",
                suggestedOps: (brokenStart && glueStart is null) || (brokenEnd && glueEnd is null)
                    ? null
                    : [new ConnectShapesOperation { Connector = reference.ToString(), Start = glueStart, End = glueEnd }]);
        }
    }

    // A shape that is there keeps the end at its nearest site; otherwise the nearest site of any shape takes it.
    private static ConnectorEndJson? Repair(Connector connector, ConnectionEnd glue, ResolvedEnd at, ConnectorSites sites)
    {
        return ConnectionResolver.FindTarget(connector, glue) is { } target && ConnectionResolver.ResolveAll(target).Length > 0
            ? new ConnectorEndJson { Shape = ElementRef.Of(target).ToString() }
            : sites.Nearest(at.X, at.Y, double.PositiveInfinity);
    }
}

/// <summary>The connection sites of the shapes of a slide, in slide coordinates.</summary>
internal sealed class ConnectorSites
{
    private readonly List<(Shape Shape, int Site, double X, double Y)> _sites = [];

    public ConnectorSites(List<Shape> shapes)
    {
        foreach (Shape shape in shapes)
        {
            if (shape is Connector or GroupShape || shape.IsHidden)
            {
                continue;
            }

            ResolvedEnd[] ends = ConnectionResolver.ResolveAll(shape);
            for (int i = 0; i < ends.Length; i++)
            {
                _sites.Add((shape, i, ends[i].X, ends[i].Y));
            }
        }
    }

    public static bool IsBroken(Connector connector, ConnectionEnd? glue)
    {
        return glue is { } end
            && (ConnectionResolver.FindTarget(connector, end) is not { } target || ConnectionResolver.Resolve(target, end.SiteIndex) is null);
    }

    public ConnectorEndJson? Nearest(double x, double y, double limit)
    {
        double least = limit;
        (Shape Shape, int Site, double X, double Y)? best = null;
        foreach ((Shape Shape, int Site, double X, double Y) site in _sites)
        {
            double distance = Math.Sqrt(((site.X - x) * (site.X - x)) + ((site.Y - y) * (site.Y - y)));
            if (distance <= least)
            {
                least = distance;
                best = site;
            }
        }

        return best is { } found ? new ConnectorEndJson { Shape = ElementRef.Of(found.Shape).ToString(), Site = found.Site } : null;
    }
}

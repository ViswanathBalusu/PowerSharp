// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Effective;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes;

/// <summary>
/// Finds where the ends of connectors are on the slide: the connection sites (<c>a:cxn</c>) of the shapes they are glued to, through every rotation, flip and group
/// (FR-SHP-181, FR-SHP-188, T09.11.01).
/// </summary>
/// <remarks>
/// Everything is computed from the declared values and not from the values cached per version, because connectors are updated inside the change that moves their shapes.
/// </remarks>
internal static class ConnectionResolver
{
    /// <summary>Gets the ends of a connector. An end that names a missing shape or site is reported with PS0908 and taken as unattached (FR-SHP-182).</summary>
    /// <param name="connector">The connector.</param>
    /// <returns>The ends; an unattached one is where the geometry of the connector has it.</returns>
    public static (ResolvedEnd Start, ResolvedEnd End) Resolve(Connector connector)
    {
        ResolvedEnd? start = ResolveAttached(connector, isStart: true);
        ResolvedEnd? end = ResolveAttached(connector, isStart: false);
        return Complete(connector, start, end);
    }

    /// <summary>Supplies the ends that are not attached from the geometry of the connector.</summary>
    public static (ResolvedEnd Start, ResolvedEnd End) Complete(Connector connector, ResolvedEnd? start, ResolvedEnd? end)
    {
        if (start is { } attachedStart && end is { } attachedEnd)
        {
            return (attachedStart, attachedEnd);
        }

        ShapeTransform transform = GetTransform(connector);
        (double X, double Y) from = start is { } s ? (s.X, s.Y) : transform.TransformPoint(0.0, 0.0);
        (double X, double Y) to = end is { } e ? (e.X, e.Y) : transform.TransformPoint(transform.LocalWidth, transform.LocalHeight);
        return (start ?? ResolvedEnd.Free(from.X, from.Y, to.X, to.Y), end ?? ResolvedEnd.Free(to.X, to.Y, from.X, from.Y));
    }

    /// <summary>Gets one end, or <see langword="null"/> when it is free or its shape or site is missing, which is reported.</summary>
    public static ResolvedEnd? ResolveAttached(Connector connector, bool isStart)
    {
        if ((isStart ? connector.Start : connector.End) is not { } glue)
        {
            return null;
        }

        if (FindTarget(connector, glue) is { } target && Resolve(target, glue.SiteIndex) is { } resolved)
        {
            return resolved;
        }

        Report(connector, isStart);
        return null;
    }

    /// <summary>Gets the shape that an end names: the first one with the ID (FR-SHP-272), unless it is a group, which has no sites, or the connector itself.</summary>
    public static Shape? FindTarget(Connector connector, ConnectionEnd glue)
    {
        return connector.Tree?.FindById(glue.ShapeId) is { } target && target is not GroupShape && !ReferenceEquals(target, connector) ? target : null;
    }

    /// <summary>Gets a connection site of a shape on the slide, or <see langword="null"/> when the shape does not have it.</summary>
    public static ResolvedEnd? Resolve(Shape target, int siteIndex)
    {
        ResolvedEnd[] sites = ResolveAll(target);
        return (uint)siteIndex < (uint)sites.Length ? sites[siteIndex] : null;
    }

    /// <summary>Gets every connection site of a shape on the slide, in the order of the geometry; none for a group.</summary>
    public static ResolvedEnd[] ResolveAll(Shape target)
    {
        if (target is GroupShape)
        {
            return [];
        }

        ShapeTransform transform = GetTransform(target);
        IReadOnlyList<EvaluatedConnectionSite> sites = GeometryEvaluator.Evaluate(target.CurrentGeometry, transform.LocalSize.Width, transform.LocalSize.Height).ConnectionSites;
        (double centerX, double centerY) = transform.TransformPoint(transform.LocalWidth / 2.0, transform.LocalHeight / 2.0);
        var box = new RouteBox(
            centerX - (transform.LocalWidth / 2.0),
            centerY - (transform.LocalHeight / 2.0),
            centerX + (transform.LocalWidth / 2.0),
            centerY + (transform.LocalHeight / 2.0));
        var ends = new ResolvedEnd[sites.Count];
        for (int i = 0; i < ends.Length; i++)
        {
            EvaluatedConnectionSite site = sites[i];
            (double x, double y) = transform.TransformPoint(site.X, site.Y);
            (double sin, double cos) = DeterministicMath.SinCos(site.Direction);
            ends[i] = new ResolvedEnd(x, y, DeterministicMath.Atan2((cos * transform.M12) + (sin * transform.M22), (cos * transform.M11) + (sin * transform.M21)), box, IsAttached: true);
        }

        return ends;
    }

    /// <summary>Gets the transform of a shape to the slide as the model has it now.</summary>
    public static ShapeTransform GetTransform(Shape shape)
    {
        return TransformComposer.GetLocalToSlideTransform(shape, EffectiveFrameResolver.Default.Uncached);
    }

    private static void Report(Connector connector, bool isStart)
    {
        if (connector.Presentation?.EditDiagnostics is not { } reporter || !reporter.IsEnabled(ShapeDiagnostics.ConnectorEndReferencesMissingShape))
        {
            return;
        }

        string? elementRef = HyperlinkQuery.FormatRef(connector);
        reporter.Report(
            ShapeDiagnostics.ConnectorEndReferencesMissingShape,
            deduplicationKey: (isStart ? "PS0908:start:" : "PS0908:end:") + (elementRef ?? connector.DiagnosticName),
            elementRef: elementRef);
    }
}

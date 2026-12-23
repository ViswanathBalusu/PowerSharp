// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Charts;

/// <summary>A pie in space: its slices on a circle around 0 with the diameter 1, and its height.</summary>
internal sealed record PlottedSolidPie(PlottedSeries Series, ImmutableArray<PieSlice> Slices, double Height, ChartProjection Projection);

/// <summary>Draws 3D pie charts (T17.15.03, RR-CHR-155). The disc fills the plot area whatever its slices do.</summary>
internal sealed class Pie3DFamilyRenderer : ChartFamilyRenderer
{
    // A slice of a circle needs more faces than a bar, because it is larger.
    private const int SegmentsPerBarSegment = 3;

    // Nothing in the space of the pie limits how far a slice moves outwards.
    private static readonly ChartRect s_unlimited = new(-1000, -1000, 2000, 2000);

    /// <inheritdoc/>
    public override bool IsAvailable => true;

    /// <inheritdoc/>
    public override bool ClipsItself => true;

    /// <inheritdoc/>
    public override ChartPlotShape PlotShape => ChartPlotShape.Whole;

    /// <inheritdoc/>
    public override object? TakeSeries(ChartSeries series)
    {
        return PieSeriesOptions.Take(series);
    }

    /// <inheritdoc/>
    public override object? Layout(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Group.Series.IsEmpty || context.Layout.PlotInner.IsEmpty || context.Input.Space is not { } space)
        {
            return null;
        }

        // The rotation about the vertical axis is that of the first slice, and the view stays in front.
        PlottedSeries series = context.Group.Series[0];
        var options = PieSeriesOptions.Of(series);
        double height = context.Parameters.Geometry.Pie3DThicknessFraction * (space.HeightPercent ?? 100) / 100;
        double start = PieFamilyRenderer.GetStart((int)space.View.RotationY);
        List<(int, double)> weights = PieGeometry.GetWeights(series.Values);
        int explosion = Math.Max(options.Explosion, options.Points.Values.DefaultIfEmpty(0).Max());
        var circle = new PieSlice(0, 0, 0, 0, PieGeometry.Shrink(0.5, explosion), start, Math.Tau);
        ImmutableArray<PieSlice> slices = [.. PieGeometry.Divide(weights, PieGeometry.GetTotal(weights), circle).Select(slice => PieGeometry.Explode(slice, options.For(slice.Point), s_unlimited))];
        // The circle gets smaller for the slices that are apart, and its thickness with it.
        height *= circle.Radius / 0.5;
        ScenePoint[] rim = [.. Enumerable.Range(0, 144).Select(static i => At(i * Math.Tau / 144)).SelectMany(point => new[] { point, point with { Y = height } })];
        return new PlottedSolidPie(series, slices, height, ChartProjection.Fit(space.View with { RotationY = 0, IsRightAngle = false }, rim, context.Layout.PlotInner));

        static ScenePoint At(double angle)
        {
            (double sin, double cos) = DeterministicMath.SinCos(angle);
            return new ScenePoint(cos / 2, 0, sin / 2);
        }
    }

    /// <inheritdoc/>
    public override ChartPointLocator? Locate(ChartFamilyContext context)
    {
        if (Layout(context) is not PlottedSolidPie pie)
        {
            return null;
        }

        var slices = pie.Slices.ToDictionary(static slice => slice.Point);
        double y = pie.Projection.View.RotationX >= 0 ? pie.Height : 0;
        ChartPointLocator locator = SpaceFamilyRenderer.Locate(context.Group, (series, point) =>
        {
            if (series != 0 || !slices.TryGetValue(point, out PieSlice slice))
            {
                return null;
            }

            // A label outside is beside the outline of the disc, which is the other end of its side at the front.
            ChartPlace edge = pie.Projection.Project(ToSpace(slice, slice.Middle, y));
            ChartPlace other = pie.Projection.Project(ToSpace(slice, slice.Middle, pie.Height - y));
            ChartPlace center = pie.Projection.Project(new ScenePoint(slice.CenterX, y, -slice.CenterY));
            bool isFront = y > 0 ? edge.Y > center.Y : edge.Y < center.Y;
            return new SolidSliceLabelAnchor(center, edge, isFront ? other : edge);
        });
        double part = GetPart(context.Parameters.Geometry);
        locator.Shapes = (series, point) =>
        {
            if (series != 0 || !slices.TryGetValue(point, out PieSlice slice))
            {
                return null;
            }

            System.Numerics.Vector2[] cap = ToPicture(CreateCaps(slice, pie.Height, part).Faces[y > 0 ? 1 : 0].Points);
            var solid = ChartPointShape.OfCorners([.. cap, .. CreateSide(slice, pie.Height, part, hasCuts: false).Faces.Where(face => pie.Projection.IsFacing(face.Points[0], face.Normal)).SelectMany(face => ToPicture(face.Points))]);

            // An outline without dents would cover the other slices.
            return slice.Sweep <= Math.PI ? solid : solid with { Outline = cap };
        };
        return locator;

        System.Numerics.Vector2[] ToPicture(ImmutableArray<ScenePoint> points)
        {
            return [.. points.Select(corner => pie.Projection.Project(corner).ToVector())];
        }
    }

    /// <inheritdoc/>
    public override void Emit(ChartScene scene, PlottedGroup group, object? geometry, ChartDrawStep step)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (step != ChartDrawStep.Series || geometry is not PlottedSolidPie pie)
        {
            return;
        }

        var shading = new FaceShading(pie.Projection, SceneLightKind.Pie, scene.Parameters.Geometry);
        double part = GetPart(scene.Parameters.Geometry);
        scene.DrawShapes(shapes =>
        {
            var painter = new SolidPainter(shapes, pie.Projection, shading);
            int[] order = FaceOrdering.GetOrder([.. pie.Slices.Select(slice => pie.Projection.GetDepth(ToSpace(slice, slice.Middle, 0)))]);
            bool isApart = pie.Slices.Any(static slice => slice.CenterX != 0 || slice.CenterY != 0);

            // From above, the top of the disc hides every side, and from below its bottom does.
            foreach (int index in order)
            {
                shapes.CancellationToken.ThrowIfCancellationRequested();
                PieSlice slice = pie.Slices[index];
                painter.Draw(CreateSide(slice, pie.Height, part, isApart), shapes.Formats.Get(pie.Series, slice.Point).Style with { Line = null });
            }

            foreach (int index in order)
            {
                shapes.CancellationToken.ThrowIfCancellationRequested();
                PieSlice slice = pie.Slices[index];
                ChartElementStyle style = shapes.Formats.Get(pie.Series, slice.Point).Style;
                SceneSolid cap = CreateCaps(slice, pie.Height, part);
                painter.Draw(cap, style with { Line = null });
                if (style.Line is { Fill: not (null or NoFill) })
                {
                    DrawOutline(shapes, painter, pie, slice, part, SpaceLine.Get(new ChartElementStyle(null, style.Line)));
                }
            }
        });
    }

    /// <summary>Gets the round side of a slice, and its two cuts when the slices are apart.</summary>
    internal static SceneSolid CreateSide(PieSlice slice, double height, double part, bool hasCuts)
    {
        ImmutableArray<SolidFace>.Builder faces = ImmutableArray.CreateBuilder<SolidFace>();
        double[] angles = GetAngles(slice, part);
        var center = new ScenePoint(slice.CenterX, 0, -slice.CenterY);
        for (int i = 0; i + 1 < angles.Length; i++)
        {
            // In the plane of a flat chart, angles turn to the right, and the corners of a face run to the right as seen from outside.
            (ScenePoint left, ScenePoint right) = (ToSpace(slice, angles[i + 1], 0), ToSpace(slice, angles[i], 0));
            (double sin, double cos) = DeterministicMath.SinCos((angles[i] + angles[i + 1]) / 2);
            Add(left, right, new ScenePoint(cos, 0, -sin), SolidSide.Front);
        }

        if (hasCuts && slice.Sweep < Math.Tau - 1e-9)
        {
            (double sin, double cos) = DeterministicMath.SinCos(slice.Start);
            Add(ToSpace(slice, slice.Start, 0), center, new ScenePoint(sin, 0, cos), SolidSide.Side);
            (sin, cos) = DeterministicMath.SinCos(slice.End);
            Add(center, ToSpace(slice, slice.End, 0), new ScenePoint(-sin, 0, -cos), SolidSide.Side);
        }

        faces.Reverse();
        return new SceneSolid(faces.ToImmutable(), IsRound: false);

        void Add(ScenePoint left, ScenePoint right, ScenePoint normal, SolidSide side)
        {
            faces.Add(new SolidFace([left, right, right with { Y = height }, left with { Y = height }], normal, side) { IsLitFromBehind = side == SolidSide.Side });
        }
    }

    private static SceneSolid CreateCaps(PieSlice slice, double height, double part)
    {
        ScenePoint[] bottom = [new ScenePoint(slice.CenterX, 0, -slice.CenterY), .. GetAngles(slice, part).Select(angle => ToSpace(slice, angle, 0))];
        return new SceneSolid(
            [new SolidFace([.. bottom], new ScenePoint(0, -1, 0), SolidSide.End), new SolidFace([.. bottom.Select(point => point with { Y = height })], new ScenePoint(0, 1, 0), SolidSide.End)],
            IsRound: false);
    }

    // The edges of the cap, and those of the side that are seen.
    private static void DrawOutline(ChartScene scene, SolidPainter painter, PlottedSolidPie pie, PieSlice slice, double part, ChartElementStyle line)
    {
        foreach (SolidFace face in CreateCaps(slice, pie.Height, part).Faces.Where(face => pie.Projection.IsFacing(face.Points[0], face.Normal)))
        {
            scene.Paint(painter.ToPath(face.Points), line);
        }

        List<SolidFace> seen = [.. CreateSide(slice, pie.Height, part, hasCuts: false).Faces.Where(face => pie.Projection.IsFacing(face.Points[0], face.Normal))];
        for (int first = 0; first < seen.Count;)
        {
            int last = first;
            while (last + 1 < seen.Count && seen[last].Points[1] == seen[last + 1].Points[0])
            {
                last++;
            }

            scene.Paint(painter.ToPath([.. seen[first..(last + 1)].Select(static face => face.Points[0]), seen[last].Points[1], seen[last].Points[2], .. seen[first..(last + 1)].AsEnumerable().Reverse().Select(static face => face.Points[3])]), line);
            first = last + 1;
        }
    }

    private static double GetPart(ChartGeometryParameters parameters)
    {
        return Math.Tau / (Math.Clamp(parameters.CylinderSegments, 3, 360) * SegmentsPerBarSegment);
    }

    private static double[] GetAngles(PieSlice slice, double part)
    {
        int count = (int)Math.Clamp(Math.Ceiling(slice.Sweep / part), 1, 2000);
        return [.. Enumerable.Range(0, count + 1).Select(i => slice.Start + (slice.Sweep * i / count))];
    }

    private static ScenePoint ToSpace(PieSlice slice, double angle, double y)
    {
        (double sin, double cos) = DeterministicMath.SinCos(angle);
        return new ScenePoint(slice.CenterX + (slice.Radius * cos), y, -(slice.CenterY + (slice.Radius * sin)));
    }
}

/// <summary>A slice of a pie in space.</summary>
/// <param name="Center">The middle of the disc.</param>
/// <param name="Edge">The middle of the arc.</param>
/// <param name="Outline">The point of the outline of the pie at the middle of the arc.</param>
internal sealed record SolidSliceLabelAnchor(ChartPlace Center, ChartPlace Edge, ChartPlace Outline) : DataLabelAnchor(false)
{
    /// <inheritdoc/>
    internal override ChartPlace GetMiddle(DataLabelPosition? position, double width, double height, double gap)
    {
        (double x, double y) = (Edge.X - Center.X, Edge.Y - Center.Y);
        double length = Math.Sqrt((x * x) + (y * y));
        if (!(length > 0))
        {
            return Center;
        }

        (double unitX, double unitY) = (x / length, y / length);
        double reach = Math.Min(width / 2 / Math.Max(Math.Abs(unitX), 1e-9), height / 2 / Math.Max(Math.Abs(unitY), 1e-9));
        double distance = position switch
        {
            DataLabelPosition.Center => length / 2,
            DataLabelPosition.OutsideEnd => length + gap + reach,
            _ => (length * SliceLabelAnchor.InsideShare) - reach,
        };
        ChartPlace offset = position == DataLabelPosition.OutsideEnd ? new ChartPlace(Outline.X - Edge.X, Outline.Y - Edge.Y) : default;
        return new ChartPlace(Center.X + offset.X + (unitX * distance), Center.Y + offset.Y + (unitY * distance));
    }

    /// <inheritdoc/>
    internal override ChartPlace GetLeaderStart(ChartRect box)
    {
        return Outline;
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Slides;
using PowerSharp.Formats.Ppt.Geometry;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Odf.Geometry;

/// <summary>
/// Makes custom geometry from an enhanced path (FR-ODP-142, spec 23 section 6.4). Points, modifiers and equations stay formulas of the model, so the shape keeps
/// its adjust values; arcs are computed for the size that the shape has, by the arc conversion of the binary format.
/// </summary>
/// <remarks>
/// <para>
/// Three things were measured in LibreOffice 26.8, where the text of the standard leaves room. The ellipses of <c>T</c> and <c>U</c> run clockwise from the
/// first angle to the second, the whole way round when the two are a full turn apart. The quadrants of one <c>X</c> or <c>Y</c> take turns: the first leaves
/// along one axis, the next along the other. Angles in formulas are radians, those of path commands and handles are degrees.
/// </para>
/// <para>
/// With stretch points that matter for the size of the shape, every coordinate is a number (see <see cref="EnhancedStretch"/>).
/// </para>
/// </remarks>
internal sealed class EnhancedGeometryBuilder
{
    // Arcs start and end between whole units, and paths may have fractions: such paths count in finer units.
    private const int FineUnits = 256;
    private const int QuarterTurn = 5_400_000;
    private const double UnitsPerRadian = 2 * QuarterTurn / Math.PI;

    private readonly OdfGeometrySpace _space;
    private readonly OdfFormulaToGuides _formulas;
    private readonly EnhancedStretch? _stretch;
    private readonly EnhancedPath _path;
    private readonly ResourceLimits _limits;
    private readonly List<GeometryPath> _paths = [];
    private readonly int _scale;
    private List<PathCommand> _commands = [];
    private bool _noFill;
    private bool _noStroke;
    private bool _exceeds;
    private (double X, double Y) _start;
    private (double X, double Y) _current;

    private EnhancedGeometryBuilder(EnhancedPath path, OdfGeometrySpace space, OdfFormulaToGuides formulas, ResourceLimits limits)
    {
        _path = path;
        _space = space;
        _formulas = formulas;
        _limits = limits;
        _stretch = EnhancedStretch.Create(space);
        // The logical units become EMU, which are fine enough, and such a path has no size of its own to count in.
        _scale = _stretch is null && !space.IsLogical && NeedsFineUnits(path) ? FineUnits : 1;
    }

    /// <summary>Gets the space of the shape.</summary>
    public OdfGeometrySpace Space => _space;

    /// <summary>Gets the formulas.</summary>
    public OdfFormulaToGuides Formulas => _formulas;

    /// <summary>Gets a value indicating whether the geometry is that of one size, because of stretch points.</summary>
    public bool IsStretched => _stretch is not null;

    /// <summary>Makes the geometry.</summary>
    /// <param name="source">The element.</param>
    /// <param name="width">The width of the shape.</param>
    /// <param name="height">The height of the shape.</param>
    /// <param name="hasStroke">Whether the shape has a line.</param>
    /// <param name="hasFill">Whether the shape has a fill.</param>
    /// <param name="document">The context of the document.</param>
    /// <returns>The geometry, or <see langword="null"/> when the element has no path that can be drawn.</returns>
    /// <exception cref="ResourceLimitExceededException">The path has more commands than <see cref="OdpLimits.MaxEnhancedPathCommandsPerShape"/> (PS0511).</exception>
    public static CustomGeometry? Build(EnhancedGeometry source, Length width, Length height, bool hasStroke, bool hasFill, OdfReadContext document)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(document);
        if (source.Path is null)
        {
            return null;
        }

        DiagnosticsReporter reporter = document.Scope.Diagnostics;
        EnhancedPath path = EnhancedPathParser.Parse(source.Path, document.Limits, reporter, source.Location);
        if (!path.IsComplete)
        {
            document.Losses.Report(DiagnosticDescriptors.InvalidEnhancedGeometryFormula, source.Location, deduplicationKey: "odf.geometry.path");
        }

        var space = new OdfGeometrySpace(source.ViewBox, width, height, source.StretchX, source.StretchY, hasStroke, hasFill);
        var formulas = new OdfFormulaToGuides(source.Modifiers, source.Equations, space, reporter, source.Location, document.Losses);
        var builder = new EnhancedGeometryBuilder(path, space, formulas, document.Scope.Limits);
        builder.ReadCommands();
        if (builder._paths.Count == 0)
        {
            return null;
        }

        if (builder.IsStretched)
        {
            document.Losses.Report(DiagnosticDescriptors.PathStretchPointsApproximated, source.Location, deduplicationKey: "odf.geometry.stretch");
        }

        return builder.Complete(source);
    }

    /// <summary>Gives a horizontal place of the view box as one of the shape.</summary>
    /// <param name="x">The place.</param>
    /// <returns>The value in EMU.</returns>
    public GeometryValue ToShapeX(OdfExpression x)
    {
        return ToShape(x, true);
    }

    /// <summary>Gives a vertical place of the view box as one of the shape.</summary>
    /// <param name="y">The place.</param>
    /// <returns>The value in EMU.</returns>
    public GeometryValue ToShapeY(OdfExpression y)
    {
        return ToShape(y, false);
    }

    /// <summary>Gives a place that is a guide or number of the view box as one of the shape.</summary>
    /// <param name="value">The place in the view box.</param>
    /// <param name="horizontal">Whether it is a horizontal one.</param>
    /// <returns>The value in EMU.</returns>
    public GeometryValue ScaleToShape(GeometryValue value, bool horizontal)
    {
        if (_space.IsLogical)
        {
            return _formulas.Add(GuideOperator.MultiplyDivide, value, GeometryValue.Of(OdfGeometrySpace.EmuPerLogicalUnit), GeometryValue.Of(1));
        }

        double near = horizontal ? _space.ViewBox.X : _space.ViewBox.Y;
        double extent = horizontal ? _space.ViewBox.Width : _space.ViewBox.Height;
        GeometryValue distance = near == 0 ? value : _formulas.Add(GuideOperator.AddSubtract, value, GeometryValue.Of(0), _formulas.ToValue(OdfExpression.Of(near)));
        return _formulas.Add(GuideOperator.MultiplyDivide, distance, GeometryValue.Guide(horizontal ? "w" : "h"), _formulas.ToValue(OdfExpression.Of(extent)));
    }

    private GeometryValue ToShape(OdfExpression expression, bool horizontal)
    {
        if (_stretch is { } stretch)
        {
            double place = horizontal ? stretch.MapX(_formulas.Evaluate(expression)) : stretch.MapY(_formulas.Evaluate(expression));
            Length side = horizontal ? _space.Width : _space.Height;
            return _formulas.Add(GuideOperator.MultiplyDivide, Literal(place), GeometryValue.Guide(horizontal ? "w" : "h"), GeometryValue.Of(Math.Max(side.Emu, 1)));
        }

        // The edges are guides already.
        if (expression.Kind is OdfExpressionKind.Number or OdfExpressionKind.Constant)
        {
            double value = _formulas.Evaluate(expression);
            if (value == _space.ValueOf(horizontal ? OdfGeometryConstant.Left : OdfGeometryConstant.Top))
            {
                return GeometryValue.Guide(horizontal ? "l" : "t");
            }

            if (value == _space.ValueOf(horizontal ? OdfGeometryConstant.Right : OdfGeometryConstant.Bottom))
            {
                return GeometryValue.Guide(horizontal ? "r" : "b");
            }
        }

        return ScaleToShape(_formulas.ToValue(expression), horizontal);
    }

    private static bool NeedsFineUnits(EnhancedPath path)
    {
        foreach (EnhancedPathCommand command in path.Commands)
        {
            if (command.Command is 'T' or 'U' or 'A' or 'B' or 'W' or 'V' or 'X' or 'Y')
            {
                return true;
            }
        }

        foreach (OdfExpression parameter in path.Parameters)
        {
            if (parameter.Kind == OdfExpressionKind.Number && parameter.Number != Math.Round(parameter.Number))
            {
                return true;
            }
        }

        return false;
    }

    private void ReadCommands()
    {
        foreach (EnhancedPathCommand command in _path.Commands)
        {
            int first = command.First;
            switch (command.Command)
            {
                case 'M':
                    _commands.Add(new MoveToCommand(Point(first)));
                    _start = _current = Numbers(first);
                    break;
                case 'L':
                    LineTo(first);
                    break;
                case 'C':
                    EnsureStarted(first);
                    _commands.Add(new CubicBezierToCommand(Point(first), Point(first + 2), Point(first + 4)));
                    _current = Numbers(first + 4);
                    break;
                case 'Q':
                    EnsureStarted(first);
                    _commands.Add(new QuadraticBezierToCommand(Point(first), Point(first + 2)));
                    _current = Numbers(first + 2);
                    break;
                case 'T' or 'U':
                    AngleEllipse(first, command.Command == 'U');
                    break;
                case 'A' or 'B':
                    BoxArc(first, command.Command == 'B', false);
                    break;
                case 'W' or 'V':
                    BoxArc(first, command.Command == 'V', true);
                    break;
                case 'X' or 'Y':
                    Quadrant(first, command.Command == 'X' ^ (command.Repetition % 2 == 1));
                    break;
                case 'Z':
                    if (_commands.Count > 0)
                    {
                        _commands.Add(new CloseCommand());
                        _current = _start;
                    }

                    break;
                case 'F':
                    _noFill = true;
                    break;
                case 'S':
                    _noStroke = true;
                    break;
                default:
                    EndPath();
                    break;
            }
        }

        EndPath();
    }

    private void EndPath()
    {
        if (_commands.Count > 0)
        {
            if (_paths.Count >= _limits.MaxGeometryPaths)
            {
                _exceeds = true;
            }
            else
            {
                (long width, long height) = _stretch is not null
                    ? (_space.Width.Emu, _space.Height.Emu)
                    : _space.IsLogical ? (0, 0) : (Extent(_space.ViewBox.Width), Extent(_space.ViewBox.Height));
                _paths.Add(new GeometryPath(width, height, _noFill ? PathFillMode.None : PathFillMode.Normal, !_noStroke, true, _commands));
            }

            _commands = [];
        }

        _noFill = false;
        _noStroke = false;
    }

    private long Extent(double size)
    {
        return Math.Max(Literal(size * _scale).Literal, 1);
    }

    private void AngleEllipse(int first, bool startsNew)
    {
        (double centerX, double centerY) = Numbers(first);
        double radiusX = Math.Abs(Parameter(first + 2) * UnitX);
        double radiusY = Math.Abs(Parameter(first + 3) * UnitY);
        double from = Parameter(first + 4);
        double swing = Parameter(first + 5) - from;
        swing = swing % 360 == 0 ? (swing == 0 ? 0 : 360) : ((swing % 360) + 360) % 360;
        double start = from * Math.PI / 180;
        double startAngle = OdfPathGeometry.ToModelAngle(start, radiusX, radiusY);
        double endAngle = OdfPathGeometry.ToModelAngle(start + (swing * Math.PI / 180), radiusX, radiusY);
        (double sin, double cos) = DeterministicMath.SinCos(start);
        Arc(
            new ModelArc(
                centerX + (radiusX * cos),
                centerY + (radiusY * sin),
                radiusX,
                radiusY,
                OdfPathGeometry.NormalizeUnits((long)Math.Round(startAngle * UnitsPerRadian)),
                (long)Math.Round((endAngle - startAngle) * UnitsPerRadian)),
            startsNew);
    }

    private void BoxArc(int first, bool startsNew, bool clockwise)
    {
        (double left, double top) = Numbers(first);
        (double right, double bottom) = Numbers(first + 2);
        Arc(ArcConversion.FromRays((left, top, right, bottom), Numbers(first + 4), Numbers(first + 6), clockwise), startsNew);
    }

    private void Quadrant(int first, bool horizontal)
    {
        (double x, double y) = Numbers(first);
        double radiusX = Math.Abs(x - _current.X);
        double radiusY = Math.Abs(y - _current.Y);
        if (_commands.Count == 0 || radiusX == 0 || radiusY == 0)
        {
            LineTo(first);
            return;
        }

        bool right = x > _current.X;
        bool down = y > _current.Y;
        long start = horizontal ? (down ? 3 : 1) : (right ? 2 : 0);

        // Leaving to the right above the center, or to the left below it, is clockwise.
        long swing = horizontal ? (right == down ? 1 : -1) : (right == down ? -1 : 1);
        _commands.Add(new ArcToCommand(Fine(radiusX), Fine(radiusY), GeometryValue.Of(start * QuarterTurn), GeometryValue.Of(swing * QuarterTurn)));
        _current = (x, y);
    }

    private void Arc(in ModelArc arc, bool startsNew)
    {
        var start = new GeometryPoint(Fine(arc.StartX), Fine(arc.StartY));
        _current = (arc.StartX, arc.StartY);
        if (startsNew || _commands.Count == 0)
        {
            _commands.Add(new MoveToCommand(start));
            _start = _current;
        }
        else
        {
            _commands.Add(new LineToCommand(start));
        }

        if (arc.WidthRadius <= 0 || arc.HeightRadius <= 0 || arc.SwingAngle == 0)
        {
            return;
        }

        _commands.Add(new ArcToCommand(Fine(arc.WidthRadius), Fine(arc.HeightRadius), GeometryValue.Of(arc.StartAngle), GeometryValue.Of(arc.SwingAngle)));
        var segments = new List<EvaluatedSegment>();
        _current = ArcConverter.Append(segments, arc.StartX, arc.StartY, arc.WidthRadius, arc.HeightRadius, arc.StartAngle, arc.SwingAngle);
    }

    private void LineTo(int first)
    {
        if (!EnsureStarted(first))
        {
            _commands.Add(new LineToCommand(Point(first)));
        }

        _current = Numbers(first);
    }

    // A path that starts without a move starts at its first point.
    private bool EnsureStarted(int first)
    {
        if (_commands.Count > 0)
        {
            return false;
        }

        _commands.Add(new MoveToCommand(Point(first)));
        _start = _current = Numbers(first);
        return true;
    }

    private double UnitX => _stretch?.ScaleX ?? 1;

    private double UnitY => _stretch?.ScaleY ?? 1;

    private double Parameter(int index)
    {
        return _formulas.Evaluate(_path.Parameters[index]);
    }

    // A point in the units of the path, before they are made finer.
    private (double X, double Y) Numbers(int first)
    {
        double x = Parameter(first);
        double y = Parameter(first + 1);
        return _stretch is { } stretch
            ? (stretch.MapX(x), stretch.MapY(y))
            : (x - _space.ValueOf(OdfGeometryConstant.Left), y - _space.ValueOf(OdfGeometryConstant.Top));
    }

    private GeometryPoint Point(int first)
    {
        if (_stretch is not null)
        {
            (double x, double y) = Numbers(first);
            return new GeometryPoint(Fine(x), Fine(y));
        }

        return new GeometryPoint(Coordinate(_path.Parameters[first], OdfGeometryConstant.Left), Coordinate(_path.Parameters[first + 1], OdfGeometryConstant.Top));
    }

    private GeometryValue Coordinate(OdfExpression expression, OdfGeometryConstant edge)
    {
        double near = _space.ValueOf(edge);
        int factor = _scale * (_space.IsLogical ? OdfGeometrySpace.EmuPerLogicalUnit : 1);
        if (expression.Kind == OdfExpressionKind.Number || (expression.Kind == OdfExpressionKind.Constant && _space.SideOf(expression.Constant) is null))
        {
            return Literal((_formulas.Evaluate(expression) - near) * factor);
        }

        GeometryValue value = _formulas.ToValue(expression);
        if (value.IsLiteral)
        {
            return Literal((value.Literal - near) * factor);
        }

        if (near != 0)
        {
            value = _formulas.Add(GuideOperator.AddSubtract, value, GeometryValue.Of(0), _formulas.ToValue(OdfExpression.Of(near)));
        }

        return factor == 1 ? value : _formulas.Add(GuideOperator.MultiplyDivide, value, GeometryValue.Of(factor), GeometryValue.Of(1));
    }

    private GeometryValue Fine(double value)
    {
        return Literal(value * _scale * (_stretch is null && _space.IsLogical ? OdfGeometrySpace.EmuPerLogicalUnit : 1));
    }

    private static GeometryValue Literal(double value)
    {
        return GeometryValue.Of((long)Math.Clamp(Math.Round(value, MidpointRounding.AwayFromZero), -GeometryValue.MaxLiteralMagnitude, GeometryValue.MaxLiteralMagnitude));
    }

    private CustomGeometry Complete(EnhancedGeometry source)
    {
        GeometryTextRect? text = EnhancedGeometryExtras.ReadTextRectangle(source, this);
        List<ConnectionSite> sites = EnhancedGeometryExtras.ReadSites(source, this, _limits.MaxGeometryConnectionSites);
        List<AdjustHandle> handles = IsStretched ? [] : EnhancedGeometryExtras.ReadHandles(source, this, _limits.MaxGeometryHandles);
        List<GeometryGuide> guides = _formulas.Guides;
        if (guides.Count > _limits.MaxGeometryGuides)
        {
            _exceeds = true;
            guides.RemoveRange((int)_limits.MaxGeometryGuides, guides.Count - (int)_limits.MaxGeometryGuides);
        }

        return new CustomGeometry(IsStretched ? [] : _formulas.Adjusts, IsStretched ? WithoutAdjusts(guides) : guides, handles, sites, text, _paths) { ExceedsLimit = _exceeds };
    }

    // The numbers of a stretched shape need only the guides of its sites and its text rectangle, which use the size and nothing else.
    private static List<GeometryGuide> WithoutAdjusts(List<GeometryGuide> guides)
    {
        var kept = new List<GeometryGuide>();
        foreach (GeometryGuide guide in guides)
        {
            if (guide.Formula is { Operator: GuideOperator.MultiplyDivide, A.IsLiteral: true, B: { GuideName: "w" or "h" } })
            {
                kept.Add(guide);
            }
        }

        return kept;
    }
}

/// <summary>
/// Stretch points (FR-ODP-148): a shape that is wider than its view box is not stretched but keeps the scale of its height, and everything to the right of
/// <c>draw:path-stretchpoint-x</c> moves along with the right edge; the same goes for one that is higher and the point down.
/// </summary>
/// <param name="ViewBox">The view box.</param>
/// <param name="ScaleX">The EMU in a horizontal unit.</param>
/// <param name="ScaleY">The EMU in a vertical unit.</param>
/// <param name="StretchX">The place after which horizontal places move.</param>
/// <param name="StretchY">The place after which vertical places move.</param>
/// <param name="ExtraX">How far horizontal places move.</param>
/// <param name="ExtraY">How far vertical places move.</param>
internal sealed record EnhancedStretch(OdfViewBox ViewBox, double ScaleX, double ScaleY, double StretchX, double StretchY, double ExtraX, double ExtraY)
{
    /// <summary>Gets the stretch of a shape.</summary>
    /// <param name="space">The space of the shape.</param>
    /// <returns>The stretch, or <see langword="null"/> when the shape has no stretch point for the side that is longer.</returns>
    public static EnhancedStretch? Create(OdfGeometrySpace space)
    {
        ArgumentNullException.ThrowIfNull(space);
        if (space.IsLogical || space.Width <= Length.Zero || space.Height <= Length.Zero)
        {
            return null;
        }

        double x = space.Width.Emu / space.ViewBox.Width;
        double y = space.Height.Emu / space.ViewBox.Height;
        if (space.StretchX is { } stretchX && x > y)
        {
            return new EnhancedStretch(space.ViewBox, y, y, stretchX, double.PositiveInfinity, space.Width.Emu - (space.ViewBox.Width * y), 0);
        }

        return space.StretchY is { } stretchY && y > x
            ? new EnhancedStretch(space.ViewBox, x, x, double.PositiveInfinity, stretchY, 0, space.Height.Emu - (space.ViewBox.Height * x))
            : null;
    }

    /// <summary>Maps a horizontal place.</summary>
    /// <param name="x">The place in the view box.</param>
    /// <returns>The distance from the left edge of the shape in EMU.</returns>
    public double MapX(double x)
    {
        return ((x - ViewBox.X) * ScaleX) + (x > StretchX ? ExtraX : 0);
    }

    /// <summary>Maps a vertical place.</summary>
    /// <param name="y">The place in the view box.</param>
    /// <returns>The distance from the top edge of the shape in EMU.</returns>
    public double MapY(double y)
    {
        return ((y - ViewBox.Y) * ScaleY) + (y > StretchY ? ExtraY : 0);
    }
}

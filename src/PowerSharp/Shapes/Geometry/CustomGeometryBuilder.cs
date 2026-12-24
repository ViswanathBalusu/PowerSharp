// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// Builds <see cref="CustomGeometry"/> from <see cref="Length"/> and <see cref="Angle"/> values: paths of lines, arcs and Bezier
/// curves, connection sites and a text rectangle (spec 09 section 3.5, IR-SHP-008, FR-SHP-162, FR-SHP-163, FR-SHP-167).
/// </summary>
/// <remarks>
/// <para>
/// <b>Coordinates.</b> Every coordinate is a literal: a <see cref="Length"/> is written as its EMU count and an
/// <see cref="Angle"/> as its 60,000ths of a degree (FR-SHP-163). A path begun with a width and a height has its own coordinate
/// space of that size (<c>w</c> and <c>h</c>), which is scaled to the shape, and its coordinates are numbers in that space; a path
/// begun without a size uses the units of the shape (EMU). The builder writes the PowerPoint form of custom geometry: no adjust
/// values, guides or handles (SR-SHP-060).
/// </para>
/// <para>
/// <b>Use.</b> Create the builder with <see cref="CustomGeometry.CreateBuilder"/>, call <see cref="BeginPath"/>, the drawing
/// methods and <see cref="EndPath"/> for each path in paint order, then <see cref="Build"/>. Every method returns the builder, so
/// calls chain. A drawing method called when no path is open throws <see cref="InvalidOperationException"/>; <see cref="BeginPath"/>
/// ends the open path first, and <see cref="Build"/> includes an open path, so <see cref="EndPath"/> may be left out at the end.
/// The builder is not thread-safe; the geometry it builds is immutable.
/// </para>
/// <para>
/// <b>Validation.</b> The methods do not check the content of a command, so that a mistake is reported once, with the path and
/// command index, by <see cref="Build"/>, which runs <see cref="CustomGeometry.Validate"/> (FR-SHP-162).
/// </para>
/// Builds the content of <c>a:custGeom</c> (ECMA-376 Part 1, section 20.1.9).
/// </remarks>
public sealed class CustomGeometryBuilder
{
    private readonly List<GeometryPath> _paths = [];
    private readonly List<ConnectionSite> _connectionSites = [];
    private readonly List<PathCommand> _commands = [];
    private GeometryTextRect? _textRect;
    private bool _pathOpen;
    private long _pathWidth;
    private long _pathHeight;
    private PathFillMode _pathFill;
    private bool _pathStroke;

    internal CustomGeometryBuilder()
    {
    }

    /// <summary>Starts a path; the path that is open, if any, ends first.</summary>
    /// <param name="width">The width of the coordinate space of the path (<c>w</c>), or <see langword="null"/> to use the units of the shape. Give both <paramref name="width"/> and <paramref name="height"/>, or neither.</param>
    /// <param name="height">The height of the coordinate space of the path (<c>h</c>), or <see langword="null"/> to use the units of the shape.</param>
    /// <param name="fill">How the path is filled.</param>
    /// <param name="stroke">Whether the path is stroked.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentException">Only one of <paramref name="width"/> and <paramref name="height"/> is given.</exception>
    public CustomGeometryBuilder BeginPath(Length? width = null, Length? height = null, PathFillMode fill = PathFillMode.Normal, bool stroke = true)
    {
        if (width.HasValue != height.HasValue)
        {
            throw new ArgumentException("Give both the width and the height of the path coordinate space, or neither.", width.HasValue ? nameof(height) : nameof(width));
        }

        FinishOpenPath();
        _pathOpen = true;
        _pathWidth = width?.Emu ?? 0;
        _pathHeight = height?.Emu ?? 0;
        _pathFill = fill;
        _pathStroke = stroke;
        return this;
    }

    /// <summary>Starts a figure at a point (<c>a:moveTo</c>).</summary>
    /// <param name="x">The horizontal coordinate.</param>
    /// <param name="y">The vertical coordinate.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException">No path is open.</exception>
    public CustomGeometryBuilder MoveTo(Length x, Length y)
    {
        return Add(new MoveToCommand(Point(x, y)));
    }

    /// <summary>Draws a straight line from the current point (<c>a:lnTo</c>).</summary>
    /// <param name="x">The horizontal coordinate of the end point.</param>
    /// <param name="y">The vertical coordinate of the end point.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException">No path is open.</exception>
    public CustomGeometryBuilder LineTo(Length x, Length y)
    {
        return Add(new LineToCommand(Point(x, y)));
    }

    /// <summary>Draws an arc of an ellipse that starts at the current point (<c>a:arcTo</c>).</summary>
    /// <param name="widthRadius">The horizontal radius of the ellipse.</param>
    /// <param name="heightRadius">The vertical radius of the ellipse.</param>
    /// <param name="start">The angle of the current point on the ellipse.</param>
    /// <param name="swing">The angle the arc sweeps; positive is clockwise.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException">No path is open.</exception>
    public CustomGeometryBuilder ArcTo(Length widthRadius, Length heightRadius, Angle start, Angle swing)
    {
        return Add(new ArcToCommand(Value(widthRadius), Value(heightRadius), Value(start), Value(swing)));
    }

    /// <summary>Draws a quadratic Bezier curve from the current point (<c>a:quadBezTo</c>).</summary>
    /// <param name="cx">The horizontal coordinate of the control point.</param>
    /// <param name="cy">The vertical coordinate of the control point.</param>
    /// <param name="x">The horizontal coordinate of the end point.</param>
    /// <param name="y">The vertical coordinate of the end point.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException">No path is open.</exception>
    public CustomGeometryBuilder QuadraticBezierTo(Length cx, Length cy, Length x, Length y)
    {
        return Add(new QuadraticBezierToCommand(Point(cx, cy), Point(x, y)));
    }

    /// <summary>Draws a cubic Bezier curve from the current point (<c>a:cubicBezTo</c>).</summary>
    /// <param name="c1x">The horizontal coordinate of the first control point.</param>
    /// <param name="c1y">The vertical coordinate of the first control point.</param>
    /// <param name="c2x">The horizontal coordinate of the second control point.</param>
    /// <param name="c2y">The vertical coordinate of the second control point.</param>
    /// <param name="x">The horizontal coordinate of the end point.</param>
    /// <param name="y">The vertical coordinate of the end point.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException">No path is open.</exception>
    public CustomGeometryBuilder CubicBezierTo(Length c1x, Length c1y, Length c2x, Length c2y, Length x, Length y)
    {
        return Add(new CubicBezierToCommand(Point(c1x, c1y), Point(c2x, c2y), Point(x, y)));
    }

    /// <summary>Closes the current figure with a straight line to its start point (<c>a:close</c>).</summary>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException">No path is open.</exception>
    public CustomGeometryBuilder Close()
    {
        return Add(new CloseCommand());
    }

    /// <summary>Ends the open path, so that it is part of the geometry.</summary>
    /// <returns>The builder.</returns>
    /// <exception cref="InvalidOperationException">No path is open.</exception>
    public CustomGeometryBuilder EndPath()
    {
        if (!_pathOpen)
        {
            throw new InvalidOperationException("No path is open; call BeginPath first.");
        }

        FinishOpenPath();
        return this;
    }

    /// <summary>
    /// Adds a connection site (<c>a:cxn</c>); the sites are numbered in the order they are added (FR-SHP-167). A site is placed in
    /// the coordinate space of the shape (EMU), not in the space of a path.
    /// </summary>
    /// <param name="x">The horizontal coordinate of the site.</param>
    /// <param name="y">The vertical coordinate of the site.</param>
    /// <param name="direction">The outward direction at which a connector leaves the shape.</param>
    /// <returns>The builder.</returns>
    public CustomGeometryBuilder AddConnectionSite(Length x, Length y, Angle direction)
    {
        _connectionSites.Add(new ConnectionSite(Value(direction), Point(x, y)));
        return this;
    }

    /// <summary>Sets the text rectangle (<c>a:rect</c>), in the coordinate space of the shape; a later call replaces an earlier one.</summary>
    /// <param name="left">The left edge.</param>
    /// <param name="top">The top edge.</param>
    /// <param name="right">The right edge.</param>
    /// <param name="bottom">The bottom edge.</param>
    /// <returns>The builder.</returns>
    public CustomGeometryBuilder SetTextRect(Length left, Length top, Length right, Length bottom)
    {
        _textRect = new GeometryTextRect(Value(left), Value(top), Value(right), Value(bottom));
        return this;
    }

    /// <summary>Builds the geometry and validates it (FR-SHP-162). The builder can go on to build more geometry.</summary>
    /// <returns>The custom geometry, with the paths in the order they were begun.</returns>
    /// <exception cref="ArgumentException">The geometry is not valid; the message names the path and the command by zero-based index, as <see cref="CustomGeometry.Validate"/> does.</exception>
    public CustomGeometry Build()
    {
        var paths = new List<GeometryPath>(_paths);
        if (_pathOpen)
        {
            paths.Add(CurrentPath());
        }

        var geometry = new CustomGeometry([], [], [], _connectionSites, _textRect, paths);
        geometry.Validate();
        return geometry;
    }

    private static GeometryValue Value(Length length)
    {
        return GeometryValue.Of(length.Emu);
    }

    private static GeometryValue Value(Angle angle)
    {
        return GeometryValue.Of(angle.Units);
    }

    private static GeometryPoint Point(Length x, Length y)
    {
        return new GeometryPoint(Value(x), Value(y));
    }

    private CustomGeometryBuilder Add(PathCommand command)
    {
        if (!_pathOpen)
        {
            throw new InvalidOperationException("No path is open; call BeginPath first.");
        }

        _commands.Add(command);
        return this;
    }

    private GeometryPath CurrentPath()
    {
        return new GeometryPath(_pathWidth, _pathHeight, _pathFill, _pathStroke, true, _commands);
    }

    // Ends the open path when there is one.
    private void FinishOpenPath()
    {
        if (!_pathOpen)
        {
            return;
        }

        _paths.Add(CurrentPath());
        _commands.Clear();
        _pathOpen = false;
    }
}

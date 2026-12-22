// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>The path of the device context (FR-IMG-399, spec 14 section 6.7.4): figures in device space, collected while the bracket is open.</summary>
internal sealed class PathBracket
{
    /// <summary>The largest distance between a curve and the lines that replace it, in device pixels.</summary>
    internal const float FlatteningTolerance = 0.25f;

    private readonly PathBuilder _builder = new();
    private bool _hasFigure;

    /// <summary>Gets a value that tells whether drawing records add to the path instead of drawing.</summary>
    internal bool IsOpen { get; private set; }

    internal void Begin()
    {
        _ = _builder.Clear();
        _hasFigure = false;
        IsOpen = true;
    }

    internal void End()
    {
        IsOpen = false;
        _hasFigure = false;
    }

    internal void Abort()
    {
        End();
        _ = _builder.Clear();
    }

    /// <summary>Ends the current figure: the next line starts a new one at the current position.</summary>
    internal void Break()
    {
        _hasFigure = false;
    }

    internal void CloseFigure()
    {
        if (_hasFigure)
        {
            _ = _builder.Close();
            _hasFigure = false;
        }
    }

    /// <summary>Adds complete figures.</summary>
    internal void Add(Path path)
    {
        Append(_builder, path);
        _hasFigure = false;
    }

    /// <summary>Continues the current figure with a path, whose first point is where the figure stands.</summary>
    internal void Continue(Path path)
    {
        Append(_builder, path, _hasFigure);
        _hasFigure = path.VerbCount > 1;
    }

    /// <summary>Takes the path out, which leaves the device context without one.</summary>
    internal Path Take()
    {
        var path = _builder.ToPath();
        Abort();
        return path;
    }

    /// <summary>Replaces the path by another one.</summary>
    internal void Replace(Func<Path, Path> change)
    {
        Path changed = change(_builder.ToPath());
        _ = _builder.Clear();
        Append(_builder, changed);
    }

    /// <summary>Appends the verbs of a path to a builder.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="path">The path.</param>
    /// <param name="skipFirstMove">Tells whether the first figure continues the current one.</param>
    internal static void Append(PathBuilder builder, Path path, bool skipFirstMove = false)
    {
        ReadOnlySpan<Vector2> points = path.Points;
        int at = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    if (!skipFirstMove || at > 0)
                    {
                        _ = builder.MoveTo(points[at]);
                    }

                    at++;
                    break;
                case PathVerb.LineTo:
                    _ = builder.LineTo(points[at++]);
                    break;
                case PathVerb.QuadTo:
                    _ = builder.QuadTo(points[at], points[at + 1]);
                    at += 2;
                    break;
                case PathVerb.CubicTo:
                    _ = builder.CubicTo(points[at], points[at + 1], points[at + 2]);
                    at += 3;
                    break;
                default:
                    _ = builder.Close();
                    break;
            }
        }
    }

    /// <summary>Replaces the curves of a path by lines.</summary>
    internal static Path Flatten(Path path)
    {
        var builder = new PathBuilder();
        var line = new System.Buffers.ArrayBufferWriter<Vector2>();
        ReadOnlySpan<Vector2> points = path.Points;
        int at = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            line.ResetWrittenCount();
            switch (verb)
            {
                case PathVerb.MoveTo:
                    _ = builder.MoveTo(points[at++]);
                    break;
                case PathVerb.LineTo:
                    _ = builder.LineTo(points[at++]);
                    break;
                case PathVerb.QuadTo:
                    _ = Flattener.FlattenQuadratic(points[at - 1], points[at], points[at + 1], FlatteningTolerance, line);
                    at += 2;
                    break;
                case PathVerb.CubicTo:
                    _ = Flattener.FlattenCubic(points[at - 1], points[at], points[at + 1], points[at + 2], FlatteningTolerance, line);
                    at += 3;
                    break;
                default:
                    _ = builder.Close();
                    break;
            }

            foreach (Vector2 point in line.WrittenSpan)
            {
                _ = builder.LineTo(point);
            }
        }

        return builder.ToPath();
    }
}

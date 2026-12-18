// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Fonts.OpenType.Cff;

/// <summary>
/// The outline that <see cref="Type2Interpreter"/> builds for one glyph, kept in 16.16 fixed point until the glyph is known to be
/// sound, then sent to an <see cref="ICharstringPathSink"/> in one go. That way a damaged charstring gives an empty outline instead of
/// half a glyph (chapter 12 section 6.1.1).
/// </summary>
/// <remarks>
/// The buffer grows on demand. Its size is bounded by the operation limit of the interpreter (<see cref="Type2Interpreter.MaxOperations"/>),
/// which counts every segment, so no charstring can make it grow without bound. An instance is not thread-safe; use one per thread.
/// </remarks>
internal sealed class CharstringPath
{
    /// <summary>The verb of <see cref="MoveTo"/> in <see cref="Verbs"/>, with two coordinates.</summary>
    public const byte MoveVerb = 0;

    /// <summary>The verb of <see cref="LineTo"/> in <see cref="Verbs"/>, with two coordinates.</summary>
    public const byte LineVerb = 1;

    /// <summary>The verb of <see cref="CubicTo"/> in <see cref="Verbs"/>, with six coordinates.</summary>
    public const byte CubicVerb = 2;

    /// <summary>The verb of <see cref="ClosePath"/> in <see cref="Verbs"/>, without coordinates.</summary>
    public const byte CloseVerb = 3;

    private byte[] _verbs = new byte[32];
    private int[] _coordinates = new int[128];
    private int _verbCount;
    private int _coordinateCount;

    /// <summary>Gets the number of commands (moves, segments and closes) in the buffer.</summary>
    public int CommandCount => _verbCount;

    /// <summary>Gets the number of contours in the buffer.</summary>
    public int ContourCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < _verbCount; i++)
            {
                if (_verbs[i] == MoveVerb)
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>Gets the commands in order: <see cref="MoveVerb"/>, <see cref="LineVerb"/>, <see cref="CubicVerb"/> or <see cref="CloseVerb"/>.</summary>
    public ReadOnlySpan<byte> Verbs => _verbs.AsSpan(0, _verbCount);

    /// <summary>Gets the coordinates of the commands in order, x before y, in 16.16 fixed point.</summary>
    public ReadOnlySpan<int> Coordinates => _coordinates.AsSpan(0, _coordinateCount);

    /// <summary>Empties the buffer.</summary>
    public void Clear()
    {
        _verbCount = 0;
        _coordinateCount = 0;
    }

    /// <summary>Starts a contour.</summary>
    /// <param name="x">The x coordinate, 16.16 fixed point.</param>
    /// <param name="y">The y coordinate, 16.16 fixed point.</param>
    public void MoveTo(int x, int y)
    {
        Add(MoveVerb, 2);
        _coordinates[_coordinateCount++] = x;
        _coordinates[_coordinateCount++] = y;
    }

    /// <summary>Adds a line.</summary>
    /// <param name="x">The x coordinate of the end point, 16.16 fixed point.</param>
    /// <param name="y">The y coordinate of the end point, 16.16 fixed point.</param>
    public void LineTo(int x, int y)
    {
        Add(LineVerb, 2);
        _coordinates[_coordinateCount++] = x;
        _coordinates[_coordinateCount++] = y;
    }

    /// <summary>Adds a cubic curve.</summary>
    /// <param name="x1">The x coordinate of the first control point, 16.16 fixed point.</param>
    /// <param name="y1">The y coordinate of the first control point.</param>
    /// <param name="x2">The x coordinate of the second control point.</param>
    /// <param name="y2">The y coordinate of the second control point.</param>
    /// <param name="x">The x coordinate of the end point.</param>
    /// <param name="y">The y coordinate of the end point.</param>
    public void CubicTo(int x1, int y1, int x2, int y2, int x, int y)
    {
        Add(CubicVerb, 6);
        _coordinates[_coordinateCount++] = x1;
        _coordinates[_coordinateCount++] = y1;
        _coordinates[_coordinateCount++] = x2;
        _coordinates[_coordinateCount++] = y2;
        _coordinates[_coordinateCount++] = x;
        _coordinates[_coordinateCount++] = y;
    }

    /// <summary>Closes the contour.</summary>
    public void ClosePath()
    {
        Add(CloseVerb, 0);
    }

    /// <summary>Sends the outline to a sink, converting each coordinate from 16.16 fixed point to font units.</summary>
    /// <param name="sink">The sink.</param>
    public void Replay(ICharstringPathSink sink)
    {
        ArgumentNullException.ThrowIfNull(sink);
        int c = 0;
        for (int i = 0; i < _verbCount; i++)
        {
            switch (_verbs[i])
            {
                case MoveVerb:
                    sink.MoveTo(ToFloat(_coordinates[c]), ToFloat(_coordinates[c + 1]));
                    c += 2;
                    break;
                case LineVerb:
                    sink.LineTo(ToFloat(_coordinates[c]), ToFloat(_coordinates[c + 1]));
                    c += 2;
                    break;
                case CubicVerb:
                    sink.CubicTo(
                        ToFloat(_coordinates[c]),
                        ToFloat(_coordinates[c + 1]),
                        ToFloat(_coordinates[c + 2]),
                        ToFloat(_coordinates[c + 3]),
                        ToFloat(_coordinates[c + 4]),
                        ToFloat(_coordinates[c + 5]));
                    c += 6;
                    break;
                default:
                    sink.ClosePath();
                    break;
            }
        }
    }

    /// <summary>Converts a 16.16 fixed-point value to font units.</summary>
    /// <param name="value">The fixed-point value.</param>
    /// <returns>The value divided by 65,536, rounded once to <see cref="float"/>.</returns>
    public static float ToFloat(int value)
    {
        return (float)(value / 65536.0);
    }

    private void Add(byte verb, int coordinates)
    {
        if (_verbCount == _verbs.Length)
        {
            Array.Resize(ref _verbs, _verbs.Length * 2);
        }

        if (_coordinateCount + coordinates > _coordinates.Length)
        {
            Array.Resize(ref _coordinates, _coordinates.Length * 2);
        }

        _verbs[_verbCount++] = verb;
    }
}

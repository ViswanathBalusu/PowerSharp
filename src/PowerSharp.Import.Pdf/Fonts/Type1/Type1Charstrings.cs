// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Text;
using PowerSharp.Text.Fonts.OpenType.Cff;

namespace PowerSharp.Import.Pdf.Fonts.Type1;

/// <summary>
/// Runs Type 1 charstrings (Adobe Type 1 Font Format, chapters 6 and 8; T31.11.06, FR-IMP-188): paths, sidebearings and widths, subroutines, flex, hint
/// replacement, <c>div</c>, <c>seac</c>, and the interpolation of multiple master instances (Technical Note #5015, section 3.12). Hints
/// are ignored.
/// </summary>
/// <remarks>
/// A damaged charstring gives an empty outline and keeps the width that it has set. Every operator and number counts against
/// <see cref="TextLimits.MaxCharstringOperations"/> of the glyph. An instance is not thread-safe.
/// </remarks>
/// <param name="program">The font program.</param>
/// <param name="guard">Cancellation of the import.</param>
internal sealed class Type1Charstrings(Type1Program program, LimitGuard guard)
{
    // The specification allows 24 values and 10 nested subroutines; both leave room for fonts that do not keep to that.
    private const int MaxStack = 48;
    private const int MaxDepth = 16;
    private const int FlexPoints = 7;

    private readonly Dictionary<int, byte[]> _subroutines = [];
    private readonly double[] _stack = new double[MaxStack];
    private readonly Stack<double> _postScript = new();
    private readonly List<(double X, double Y)> _flex = [];
    private int _count;
    private int _operations;
    private double _x;
    private double _y;
    private double _sidebearing;
    private double _offsetX;
    private double _offsetY;
    private bool _isFlex;
    private bool _isOpen;
    private bool _isComponent;
    private bool _isDone;

    /// <summary>Gets the outline of the last glyph in character space.</summary>
    public CharstringPath Path { get; } = new();

    /// <summary>Gets the width of the last glyph in character space.</summary>
    public double Width { get; private set; }

    /// <summary>Gets the number of operators and numbers of all glyphs so far.</summary>
    public long TotalOperations { get; private set; }

    /// <summary>Runs the charstring of a glyph.</summary>
    /// <param name="name">The glyph name.</param>
    /// <returns><see langword="false"/> when the font has no such glyph or its charstring is damaged; <see cref="Path"/> is empty then.</returns>
    public bool Run(string name)
    {
        Path.Clear();
        Width = 0;
        _operations = 0;
        _offsetX = 0;
        _offsetY = 0;
        _isComponent = false;
        bool isSound = RunGlyph(name);
        TotalOperations += _operations;
        if (isSound)
        {
            return true;
        }

        Path.Clear();
        return false;
    }

    private static bool IsRepresentable(double value)
    {
        return Math.Abs(value) < 32000;
    }

    private bool RunGlyph(string name)
    {
        if (!program.Charstrings.TryGetValue(name, out ReadOnlyMemory<byte> cipher))
        {
            return false;
        }

        _count = 0;
        _postScript.Clear();
        _flex.Clear();
        _x = 0;
        _y = 0;
        _sidebearing = 0;
        _isFlex = false;
        _isOpen = false;
        _isDone = false;
        bool isSound = Execute(Eexec.Decrypt(cipher.Span, Eexec.CharstringKey, program.RandomBytes), 0);

        // A contour that the charstring leaves open is filled like a closed one.
        Close();
        return isSound;
    }

    private bool Execute(ReadOnlySpan<byte> code, int depth)
    {
        int position = 0;
        while (position < code.Length && !_isDone)
        {
            guard.Tick();
            if (++_operations > TextLimits.MaxCharstringOperations)
            {
                return false;
            }

            int value = code[position++];
            if (value >= 32)
            {
                if (!TryReadNumber(code, value, ref position, out double number) || _count == MaxStack)
                {
                    return false;
                }

                _stack[_count++] = number;
                continue;
            }

            if (value == 11)
            {
                return true;
            }

            if (value == 10)
            {
                if (_count == 0 || depth == MaxDepth || FindSubroutine(_stack[--_count]) is not { } subroutine || !Execute(subroutine, depth + 1))
                {
                    return false;
                }

                continue;
            }

            bool isSound = value == 12 ? position < code.Length && RunEscape(code[position++]) : RunCommand(value);
            if (!isSound)
            {
                return false;
            }
        }

        // Only a subroutine may end without an operator that says so.
        return _isDone || depth > 0;
    }

    private static bool TryReadNumber(ReadOnlySpan<byte> code, int first, ref int position, out double number)
    {
        number = first - 139;
        if (first <= 246)
        {
            return true;
        }

        int length = first == 255 ? 4 : 1;
        if (code.Length - position < length)
        {
            return false;
        }

        ReadOnlySpan<byte> rest = code.Slice(position, length);
        position += length;
        number = first == 255 ? (rest[0] << 24) | (rest[1] << 16) | (rest[2] << 8) | rest[3]
            : first <= 250 ? ((first - 247) * 256) + rest[0] + 108
            : (-(first - 251) * 256) - rest[0] - 108;
        return true;
    }

    private byte[]? FindSubroutine(double number)
    {
        int index = number is >= 0 and <= ushort.MaxValue ? (int)number : -1;
        if (_subroutines.TryGetValue(index, out byte[]? known))
        {
            return known;
        }

        if (!program.Subroutines.TryGetValue(index, out ReadOnlyMemory<byte> cipher))
        {
            return null;
        }

        byte[] code = Eexec.Decrypt(cipher.Span, Eexec.CharstringKey, program.RandomBytes);
        _subroutines.Add(index, code);
        return code;
    }

    // Operators that take their operands from the bottom of the stack and empty it.
    private bool RunCommand(int command)
    {
        ReadOnlySpan<double> s = _stack.AsSpan(0, _count);
        int needed = command switch { 5 or 13 or 21 => 2, 4 or 6 or 7 or 22 => 1, 30 or 31 => 4, 8 => 6, _ => 0 };
        if (_count < needed)
        {
            return false;
        }

        bool isSound = command switch
        {
            1 or 3 => true,
            4 => Move(0, s[0]),
            5 => Line(s[0], s[1]),
            6 => Line(s[0], 0),
            7 => Line(0, s[0]),
            8 => Curve(s[0], s[1], s[2], s[3], s[4], s[5]),
            9 => Close(),
            13 => SetMetrics(s[0], 0, s[1]),
            14 => _isDone = true,
            21 => Move(s[0], s[1]),
            22 => Move(s[0], 0),
            30 => Curve(0, s[0], s[1], s[2], s[3], 0),
            31 => Curve(s[0], 0, s[1], s[2], 0, s[3]),
            _ => false,
        };
        _count = 0;
        return isSound;
    }

    private bool RunEscape(int command)
    {
        switch (command)
        {
            case 0 or 1 or 2:
                _count = 0;
                return true;
            case 6 when _count >= 5:
                return DrawAccented(_stack[0], _stack[1], _stack[2], _stack[3], _stack[4]);
            case 7 when _count >= 4:
                _count = 0;
                return SetMetrics(_stack[0], _stack[1], _stack[2]);
            case 12 when _count >= 2 && _stack[_count - 1] != 0:
                _count--;
                _stack[_count - 1] /= _stack[_count];
                return true;
            case 16 when _count >= 2:
                return CallOther();
            case 17:
                if (_postScript.Count == 0 || _count == MaxStack)
                {
                    return false;
                }

                _stack[_count++] = _postScript.Pop();
                return true;
            case 33 when _count >= 2:
                _x = _stack[0];
                _y = _stack[1];
                _count = 0;
                return true;
            default:
                return false;
        }
    }

    // Section 8.3 (flex), section 8.1 (hint replacement), and the multiple master entries 14 to 18.
    private bool CallOther()
    {
        double number = _stack[--_count];
        double given = _stack[--_count];
        if (given < 0 || given > _count)
        {
            return false;
        }

        int arguments = (int)given;
        _count -= arguments;
        ReadOnlySpan<double> values = _stack.AsSpan(_count, arguments);
        _postScript.Clear();
        switch (number)
        {
            case 0 when arguments == 3:
                if (!EndFlex())
                {
                    return false;
                }

                _postScript.Push(values[2]);
                _postScript.Push(values[1]);
                return true;
            case 1:
                // The curve starts here, before the moves that record its points.
                _isFlex = true;
                _flex.Clear();
                return Open();
            case 2:
                if (_isFlex && _flex.Count < FlexPoints)
                {
                    _flex.Add((_x, _y));
                }

                return true;
            case 14 or 15 or 16 or 17 or 18 when program.WeightVector.Count > 0:
                return Interpolate(number == 18 ? 6 : (int)number - 13, values);
            default:
                // Every other entry hands its arguments back, the first of them on top; for hint replacement that is the subroutine with the hints.
                for (int i = arguments - 1; i >= 0; i--)
                {
                    _postScript.Push(values[i]);
                }

                return true;
        }
    }

    // The values of the first master, then for each value the differences of the other masters.
    private bool Interpolate(int results, ReadOnlySpan<double> values)
    {
        int others = program.WeightVector.Count - 1;
        if (values.Length != results * (others + 1))
        {
            return false;
        }

        for (int i = results - 1; i >= 0; i--)
        {
            double value = values[i];
            for (int master = 0; master < others; master++)
            {
                value += values[results + (i * others) + master] * program.WeightVector[master + 1];
            }

            _postScript.Push(value);
        }

        return true;
    }

    // The first of the seven points is the reference point, which is not part of the outline.
    private bool EndFlex()
    {
        _isFlex = false;
        return _flex.Count == FlexPoints && AddCurve(_flex[1], _flex[2], _flex[3]) && AddCurve(_flex[4], _flex[5], _flex[6]);
    }

    private bool SetMetrics(double sidebearingX, double sidebearingY, double width)
    {
        _x = sidebearingX;
        _y = sidebearingY;
        _sidebearing = sidebearingX;
        if (!_isComponent)
        {
            Width = width;
        }

        return true;
    }

    // Technical Note #5015, chapter 6: adx and ady are the offset between the left sidebearing points of the two characters.
    private bool DrawAccented(double accentSidebearing, double x, double y, double baseCode, double accentCode)
    {
        if (_isComponent || Encodings.Standard[(int)baseCode] is not { } baseName || Encodings.Standard[(int)accentCode] is not { } accentName)
        {
            return false;
        }

        double offset = _sidebearing + x - accentSidebearing;
        _isComponent = true;
        if (!RunGlyph(baseName))
        {
            return false;
        }

        _offsetX = offset;
        _offsetY = y;
        return RunGlyph(accentName);
    }

    private bool Move(double dx, double dy)
    {
        _x += dx;
        _y += dy;
        return _isFlex || Close();
    }

    private bool Line(double dx, double dy)
    {
        if (!Open())
        {
            return false;
        }

        _x += dx;
        _y += dy;
        if (!TryGetFixed(_x, _y, out int x, out int y))
        {
            return false;
        }

        Path.LineTo(x, y);
        return true;
    }

    private bool Curve(double dx1, double dy1, double dx2, double dy2, double dx3, double dy3)
    {
        (double X, double Y) first = (_x + dx1, _y + dy1);
        (double X, double Y) second = (first.X + dx2, first.Y + dy2);
        return AddCurve(first, second, (second.X + dx3, second.Y + dy3));
    }

    private bool AddCurve((double X, double Y) first, (double X, double Y) second, (double X, double Y) end)
    {
        if (!Open() || !TryGetFixed(first.X, first.Y, out int x1, out int y1) || !TryGetFixed(second.X, second.Y, out int x2, out int y2)
            || !TryGetFixed(end.X, end.Y, out int x, out int y))
        {
            return false;
        }

        Path.CubicTo(x1, y1, x2, y2, x, y);
        (_x, _y) = end;
        return true;
    }

    // Contours start with their first segment, so that a move without one leaves no trace.
    private bool Open()
    {
        if (_isOpen)
        {
            return true;
        }

        if (!TryGetFixed(_x, _y, out int x, out int y))
        {
            return false;
        }

        Path.MoveTo(x, y);
        _isOpen = true;
        return true;
    }

    // The current point stays where it is (section 6.4, closepath).
    private bool Close()
    {
        if (_isOpen)
        {
            Path.ClosePath();
            _isOpen = false;
        }

        return true;
    }

    private bool TryGetFixed(double x, double y, out int fixedX, out int fixedY)
    {
        x += _offsetX;
        y += _offsetY;
        bool isSound = IsRepresentable(x) && IsRepresentable(y);
        fixedX = isSound ? (int)Math.Round(x * 65536, MidpointRounding.AwayFromZero) : 0;
        fixedY = isSound ? (int)Math.Round(y * 65536, MidpointRounding.AwayFromZero) : 0;
        return isSound;
    }
}

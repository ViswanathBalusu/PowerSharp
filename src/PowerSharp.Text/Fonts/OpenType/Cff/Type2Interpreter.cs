// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.CompilerServices;

namespace PowerSharp.Text.Fonts.OpenType.Cff;

/// <summary>Why a Type 2 charstring could not be interpreted.</summary>
internal enum CharstringError
{
    /// <summary>The charstring was interpreted.</summary>
    None,

    /// <summary>A number or an operator is cut off at the end of the charstring or subroutine.</summary>
    Truncated,

    /// <summary>The charstring uses a reserved operator, or <c>return</c> outside a subroutine.</summary>
    ReservedOperator,

    /// <summary>More than <see cref="Type2Interpreter.MaxStack"/> operands are on the stack.</summary>
    StackOverflow,

    /// <summary>An operator has fewer operands than it needs.</summary>
    StackUnderflow,

    /// <summary>Subroutines are nested deeper than <see cref="Type2Interpreter.MaxSubroutineDepth"/>.</summary>
    SubroutineDepth,

    /// <summary>A subroutine number is outside its INDEX.</summary>
    SubroutineIndex,

    /// <summary>An arithmetic or storage operator has an operand out of range: division by zero, square root of a negative number, an index outside the stack or the transient array.</summary>
    InvalidOperand,

    /// <summary>An accented character (<c>endchar</c> with four arguments) is used where it is not allowed or names a character the font does not have.</summary>
    InvalidSeac,

    /// <summary>The glyph needs more than <see cref="Type2Interpreter.MaxOperations"/> operations (<c>Font.MaxCharstringOperations</c>).</summary>
    OperationLimit,
}

/// <summary>The four arguments of an <c>endchar</c> that composes an accented character from two Standard encoding characters (TN5177, Appendix C).</summary>
/// <param name="AccentX">The horizontal offset of the accent, 16.16 fixed point.</param>
/// <param name="AccentY">The vertical offset of the accent, 16.16 fixed point.</param>
/// <param name="BaseCode">The Standard encoding code of the base character.</param>
/// <param name="AccentCode">The Standard encoding code of the accent character.</param>
internal readonly record struct SeacComponents(int AccentX, int AccentY, int BaseCode, int AccentCode);

/// <summary>The data a charstring refers to: the subroutines and the width values of its Private DICT.</summary>
/// <param name="GlobalSubrs">The Global Subr INDEX.</param>
/// <param name="LocalSubrs">The Local Subr INDEX of the Private DICT that applies to the glyph.</param>
/// <param name="DefaultWidth"><c>defaultWidthX</c>, 16.16 fixed point.</param>
/// <param name="NominalWidth"><c>nominalWidthX</c>, 16.16 fixed point.</param>
/// <param name="RandomSeed"><c>initialRandomSeed</c> of the Private DICT, the seed of the <c>random</c> operator.</param>
/// <param name="IsCff2">Whether the charstring is of a <c>CFF2</c> table, which the interpreter then runs in the <c>CFF2</c> dialect (<see cref="CharstringVariations"/>).</param>
/// <param name="VariationIndex">The <c>vsindex</c> of the Private DICT of a <c>CFF2</c> glyph: the item variation data its <c>blend</c> operators use until a <c>vsindex</c> operator selects another.</param>
/// <param name="Variations">The region scalars of the instance for <c>blend</c>; <see langword="null"/> when the <c>CFF2</c> table has no variation store, so that <c>blend</c> is an error.</param>
internal readonly record struct CharstringContext(
    CffIndex GlobalSubrs,
    CffIndex LocalSubrs,
    int DefaultWidth,
    int NominalWidth,
    int RandomSeed,
    bool IsCff2 = false,
    int VariationIndex = 0,
    CharstringVariations? Variations = null);

/// <summary>
/// Follows a charstring as the interpreter executes it (the CFF subsetter of chapter 12 section 6.18.3): the bytes of every number and
/// operator in the order they run, with subroutine calls reported instead of their <c>callsubr</c>, <c>callgsubr</c> and <c>return</c>.
/// </summary>
internal interface ICharstringTracer
{
    /// <summary>Receives a number or an operator that ran.</summary>
    /// <param name="bytes">The bytes of the token: a number, or an operator with its escape byte or its hint mask.</param>
    /// <param name="isNumber">Whether the token is a number, which the interpreter pushed on the stack.</param>
    void Token(ReadOnlySpan<byte> bytes, bool isNumber);

    /// <summary>Receives a subroutine call: the number on top of the stack was popped and the subroutine runs next.</summary>
    /// <param name="global">Whether the subroutine is global (<c>callgsubr</c>) or local (<c>callsubr</c>).</param>
    /// <param name="index">The index of the subroutine in its INDEX, after the bias.</param>
    void Call(bool global, int index);
}

/// <summary>
/// The Type 2 charstring interpreter (Adobe Technical Note #5177; chapter 12 FR-LYT-014): it executes every operator of the format
/// (path construction, hints, hint masks, flex, subroutines, arithmetic, storage and conditionals) and writes the outline to a
/// <see cref="CharstringPath"/> in 16.16 fixed point.
/// </summary>
/// <remarks>
/// <para>
/// The interpreter is a loop, not a recursion: subroutine calls push a frame on an inline array of <see cref="MaxSubroutineDepth"/>
/// frames, so the nesting that a font controls never grows the machine stack. The operand stack holds <see cref="MaxStack"/> values,
/// the transient array <see cref="TransientArraySize"/>. Every operator and every path segment counts against
/// <see cref="MaxOperations"/>, which bounds both the time a glyph takes and the size of its outline.
/// </para>
/// <para>
/// All arithmetic is 16.16 fixed point in <see cref="int"/> with 64-bit intermediates; results that leave the range saturate. The
/// <c>random</c> operator draws from a linear congruential generator seeded by <c>initialRandomSeed</c> for each glyph, so the same
/// font gives the same outline everywhere. Width: the first stack-clearing operator may carry an extra first operand, the width
/// relative to <c>nominalWidthX</c>; without it the width is <c>defaultWidthX</c>. Excess operands of a path operator beyond its last
/// complete group are ignored; too few are an error. Reaching the end of a charstring without <c>endchar</c> ends the glyph, and the
/// end of a subroutine without <c>return</c> returns, as common interpreters do.
/// </para>
/// <para>
/// With <see cref="CharstringContext.IsCff2"/> the interpreter runs the <c>CFF2</c> dialect (OpenType 1.9.1, "CFF2", "CFF2 CharString
/// Format"; chapter 12 FR-LYT-015): the operand stack holds <see cref="Cff2MaxStack"/> values; there is no width operand and no transient
/// array; <c>endchar</c>, <c>return</c>, <c>dotsection</c> and the arithmetic, storage and conditional operators are reserved, because a
/// <c>CFF2</c> charstring and subroutine simply end with their data; and <c>vsindex</c> and <c>blend</c> apply the variations of the
/// instance (<see cref="CharstringVariations"/>).
/// </para>
/// </remarks>
internal ref struct Type2Interpreter
{
    /// <summary>The size of the operand stack (TN5177, Appendix B).</summary>
    public const int MaxStack = 48;

    /// <summary>The size of the operand stack of a <c>CFF2</c> charstring (OpenType 1.9.1, "CFF2", "maxstack").</summary>
    public const int Cff2MaxStack = 513;

    /// <summary>The deepest subroutine nesting (TN5177, Appendix B).</summary>
    public const int MaxSubroutineDepth = 10;

    /// <summary>The size of the transient array (TN5177, Appendix B).</summary>
    public const int TransientArraySize = 32;

    /// <summary>The most operations per glyph, operators and segments together: <c>Font.MaxCharstringOperations</c> (chapter 12 section 8.2).</summary>
    public const int MaxOperations = TextLimits.MaxCharstringOperations;

    private const int One = 1 << 16;

    private readonly Span<int> _stack;
    private readonly Span<int> _transient;
    private readonly CharstringContext _context;
    private readonly CharstringPath _path;
    private readonly int _localBias;
    private readonly int _globalBias;
    private readonly int _stackLimit;
    private readonly bool _cff2;
    private ICharstringTracer? _tracer;
    private FrameBuffer _frames;
    private int _vsindex;
    private int _count;
    private int _operations;
    private int _stems;
    private bool _widthParsed;
    private bool _hasWidth;
    private int _width;
    private int _x;
    private int _y;
    private int _originX;
    private int _originY;
    private bool _contourOpen;
    private uint _random;

    /// <summary>Initializes an interpreter.</summary>
    /// <param name="stack">The operand stack, at least <see cref="MaxStack"/> values (<see cref="Cff2MaxStack"/> for <c>CFF2</c>); usually <see langword="stackalloc"/>.</param>
    /// <param name="transient">The transient array, at least <see cref="TransientArraySize"/> values; not used, and may be empty, for <c>CFF2</c>.</param>
    /// <param name="context">The subroutines and width values.</param>
    /// <param name="path">Where the outline goes; it is not cleared.</param>
    public Type2Interpreter(Span<int> stack, Span<int> transient, in CharstringContext context, CharstringPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        _cff2 = context.IsCff2;
        _stackLimit = _cff2 ? Cff2MaxStack : MaxStack;
        if (stack.Length < _stackLimit || (!_cff2 && transient.Length < TransientArraySize))
        {
            throw new ArgumentException("The stack or the transient array is too small.", nameof(stack));
        }

        _stack = stack;
        _transient = transient;
        _context = context;
        _path = path;
        _localBias = Bias(context.LocalSubrs.Count);
        _globalBias = Bias(context.GlobalSubrs.Count);
    }

    /// <summary>Gets the tracer that follows the tokens the interpreter executes, or <see langword="null"/> for none.</summary>
    public ICharstringTracer? Tracer
    {
        readonly get => _tracer;
        init => _tracer = value;
    }

    /// <summary>Gets the operations counted so far, across every <see cref="Run"/> of this interpreter.</summary>
    public readonly int Operations => _operations;

    /// <summary>Gets the width of the last glyph run, 16.16 fixed point: <c>nominalWidthX</c> plus the width operand, or <c>defaultWidthX</c>.</summary>
    public readonly int Width => _hasWidth ? _width : _context.DefaultWidth;

    /// <summary>Gets the number of stem hints the last glyph declared.</summary>
    public readonly int StemCount => _stems;

    /// <summary>Gets the subroutine bias for a subroutine count (TN5177, section 4.7).</summary>
    /// <param name="count">The number of subroutines.</param>
    /// <returns>107, 1131 or 32768.</returns>
    public static int Bias(int count)
    {
        return count < 1240 ? 107 : count < 33900 ? 1131 : 32768;
    }

    /// <summary>Interprets a charstring and appends its outline, moved by an offset, to the path.</summary>
    /// <param name="charstring">The charstring.</param>
    /// <param name="offsetX">The horizontal offset of the outline, 16.16 fixed point (non-zero for the accent of an accented character).</param>
    /// <param name="offsetY">The vertical offset of the outline, 16.16 fixed point.</param>
    /// <param name="allowSeac">Whether <c>endchar</c> may compose an accented character.</param>
    /// <param name="seac">The components of an accented character, when the charstring ended with one.</param>
    /// <returns><see cref="CharstringError.None"/>, or why the charstring is broken; the path then holds a partial outline.</returns>
    public CharstringError Run(ReadOnlyMemory<byte> charstring, int offsetX, int offsetY, bool allowSeac, out SeacComponents? seac)
    {
        seac = null;
        _count = 0;
        _stems = 0;
        _widthParsed = _cff2;
        _hasWidth = false;
        _width = 0;
        _x = 0;
        _y = 0;
        _originX = offsetX;
        _originY = offsetY;
        _contourOpen = false;
        _random = unchecked((uint)_context.RandomSeed);
        _vsindex = _context.VariationIndex;
        if (!_cff2)
        {
            _transient[..TransientArraySize].Clear();
        }

        ReadOnlyMemory<byte> current = charstring;
        ReadOnlySpan<byte> code = current.Span;
        int position = 0;
        int depth = 0;
        while (true)
        {
            if (position >= code.Length)
            {
                if (depth == 0)
                {
                    ClosePath();
                    return CharstringError.None;
                }

                depth--;
                current = _frames[depth].Code;
                position = _frames[depth].Position;
                code = current.Span;
                continue;
            }

            int tokenStart = position;
            int b0 = code[position++];
            if (b0 >= 32 || b0 == 28)
            {
                if (!TryReadNumber(code, b0, ref position, out int value))
                {
                    return CharstringError.Truncated;
                }

                if (_count == _stackLimit)
                {
                    return CharstringError.StackOverflow;
                }

                _stack[_count++] = value;
                _tracer?.Token(code[tokenStart..position], isNumber: true);
                continue;
            }

            if (++_operations > MaxOperations)
            {
                return CharstringError.OperationLimit;
            }

            CharstringError error;
            switch (b0)
            {
                case 1: // hstem
                case 3: // vstem
                case 18: // hstemhm
                case 23: // vstemhm
                    AddStems();
                    break;
                case 19: // hintmask
                case 20: // cntrmask
                    AddStems();
                    int maskBytes = (_stems + 7) / 8;
                    if (code.Length - position < maskBytes)
                    {
                        return CharstringError.Truncated;
                    }

                    position += maskBytes;
                    break;
                case 21: // rmoveto
                    error = MoveTo(2, horizontal: true, vertical: true);
                    if (error != CharstringError.None)
                    {
                        return error;
                    }

                    break;
                case 22: // hmoveto
                    error = MoveTo(1, horizontal: true, vertical: false);
                    if (error != CharstringError.None)
                    {
                        return error;
                    }

                    break;
                case 4: // vmoveto
                    error = MoveTo(1, horizontal: false, vertical: true);
                    if (error != CharstringError.None)
                    {
                        return error;
                    }

                    break;
                case 5: // rlineto
                    error = RLineTo();
                    if (error != CharstringError.None)
                    {
                        return error;
                    }

                    break;
                case 6: // hlineto
                case 7: // vlineto
                    error = AlternatingLineTo(horizontalFirst: b0 == 6);
                    if (error != CharstringError.None)
                    {
                        return error;
                    }

                    break;
                case 8: // rrcurveto
                    error = RRCurveTo();
                    if (error != CharstringError.None)
                    {
                        return error;
                    }

                    break;
                case 24: // rcurveline
                    error = RCurveLine();
                    if (error != CharstringError.None)
                    {
                        return error;
                    }

                    break;
                case 25: // rlinecurve
                    error = RLineCurve();
                    if (error != CharstringError.None)
                    {
                        return error;
                    }

                    break;
                case 26: // vvcurveto
                    error = VVCurveTo();
                    if (error != CharstringError.None)
                    {
                        return error;
                    }

                    break;
                case 27: // hhcurveto
                    error = HHCurveTo();
                    if (error != CharstringError.None)
                    {
                        return error;
                    }

                    break;
                case 30: // vhcurveto
                case 31: // hvcurveto
                    error = AlternatingCurveTo(horizontalFirst: b0 == 31);
                    if (error != CharstringError.None)
                    {
                        return error;
                    }

                    break;
                case 10: // callsubr
                case 29: // callgsubr
                    if (_count < 1)
                    {
                        return CharstringError.StackUnderflow;
                    }

                    CffIndex subrs = b0 == 10 ? _context.LocalSubrs : _context.GlobalSubrs;
                    long number = (long)(_stack[--_count] >> 16) + (b0 == 10 ? _localBias : _globalBias);
                    if (number < 0 || number >= subrs.Count)
                    {
                        return CharstringError.SubroutineIndex;
                    }

                    if (depth == MaxSubroutineDepth)
                    {
                        return CharstringError.SubroutineDepth;
                    }

                    _tracer?.Call(b0 == 29, (int)number);
                    _frames[depth] = new Frame(current, position);
                    depth++;
                    current = subrs.GetItem((int)number);
                    code = current.Span;
                    position = 0;
                    continue;
                case 11: // return
                    if (depth == 0 || _cff2)
                    {
                        return CharstringError.ReservedOperator;
                    }

                    depth--;
                    current = _frames[depth].Code;
                    position = _frames[depth].Position;
                    code = current.Span;
                    continue;
                case 15: // vsindex, CFF2 only
                    if (!_cff2)
                    {
                        return CharstringError.ReservedOperator;
                    }

                    if (_count < 1)
                    {
                        return CharstringError.StackUnderflow;
                    }

                    // The operand selects the item variation data of the blends that follow; the stack is cleared.
                    _vsindex = _stack[_count - 1] >> 16;
                    _count = 0;
                    break;
                case 16: // blend, CFF2 only
                    if (!_cff2)
                    {
                        return CharstringError.ReservedOperator;
                    }

                    error = CharstringVariations.Blend(_context.Variations, _vsindex, _stack, ref _count);
                    if (error != CharstringError.None)
                    {
                        return error;
                    }

                    break;
                case 14: // endchar
                    if (_cff2)
                    {
                        return CharstringError.ReservedOperator;
                    }

                    error = EndChar(allowSeac, out seac);
                    if (error == CharstringError.None)
                    {
                        _tracer?.Token(code[tokenStart..position], isNumber: false);
                    }

                    return error;
                case 12: // escape
                    if (position >= code.Length)
                    {
                        return CharstringError.Truncated;
                    }

                    int b1 = code[position++];
                    if (_cff2 && b1 is < 34 or > 37)
                    {
                        // CFF2 keeps only the flex operators of the escape set.
                        return CharstringError.ReservedOperator;
                    }

                    error = Escape(b1);
                    if (error != CharstringError.None)
                    {
                        return error;
                    }

                    break;
                default:
                    return CharstringError.ReservedOperator;
            }

            _tracer?.Token(code[tokenStart..position], isNumber: false);
        }
    }

    private static bool TryReadNumber(ReadOnlySpan<byte> code, int b0, ref int position, out int value)
    {
        if (b0 <= 246 && b0 >= 32)
        {
            value = (b0 - 139) << 16;
            return true;
        }

        if (b0 <= 254 && b0 >= 247)
        {
            if (position >= code.Length)
            {
                value = 0;
                return false;
            }

            int b1 = code[position++];
            value = (b0 <= 250 ? ((b0 - 247) * 256) + b1 + 108 : -((b0 - 251) * 256) - b1 - 108) << 16;
            return true;
        }

        if (b0 == 28)
        {
            if (code.Length - position < 2)
            {
                value = 0;
                return false;
            }

            value = unchecked((short)((code[position] << 8) | code[position + 1])) << 16;
            position += 2;
            return true;
        }

        // 255: a 16.16 fixed-point number.
        if (code.Length - position < 4)
        {
            value = 0;
            return false;
        }

        value = unchecked((code[position] << 24) | (code[position + 1] << 16) | (code[position + 2] << 8) | code[position + 3]);
        position += 4;
        return true;
    }

    private static int Saturate(long value)
    {
        return value > int.MaxValue ? int.MaxValue : value < int.MinValue ? int.MinValue : (int)value;
    }

    private static int IntegerSqrt(long value)
    {
        // The square root of a 16.16 value v is sqrt(v * 65536) in 16.16; v * 65536 fits in 48 bits.
        ulong n = (ulong)value << 16;
        ulong root = 0;
        ulong bit = 1UL << 62;
        while (bit > n)
        {
            bit >>= 2;
        }

        while (bit != 0)
        {
            if (n >= root + bit)
            {
                n -= root + bit;
                root = (root >> 1) + bit;
            }
            else
            {
                root >>= 1;
            }

            bit >>= 2;
        }

        return (int)root;
    }

    /// <summary>Takes the width operand of the first stack-clearing operator, when there is one.</summary>
    /// <param name="hasExtra">Whether the operand count shows an extra first operand.</param>
    /// <returns>The index of the first operand of the operator.</returns>
    private int TakeWidth(bool hasExtra)
    {
        if (_widthParsed)
        {
            return 0;
        }

        _widthParsed = true;
        if (hasExtra && _count > 0)
        {
            _hasWidth = true;
            _width = Saturate((long)_context.NominalWidth + _stack[0]);
            return 1;
        }

        return 0;
    }

    private void AddStems()
    {
        int first = TakeWidth((_count & 1) != 0);
        _stems += (_count - first) / 2;
        _count = 0;
    }

    private CharstringError MoveTo(int arguments, bool horizontal, bool vertical)
    {
        int first = TakeWidth(_count > arguments);
        if (_count - first < arguments)
        {
            return CharstringError.StackUnderflow;
        }

        ClosePath();
        int dx = horizontal ? _stack[first] : 0;
        int dy = vertical ? _stack[first + (horizontal ? 1 : 0)] : 0;
        _x = Saturate((long)_x + dx);
        _y = Saturate((long)_y + dy);
        _count = 0;
        return CharstringError.None;
    }

    private CharstringError RLineTo()
    {
        _widthParsed = true;
        if (_count < 2)
        {
            return CharstringError.StackUnderflow;
        }

        for (int i = 0; i + 1 < _count; i += 2)
        {
            if (!LineTo(_stack[i], _stack[i + 1]))
            {
                return CharstringError.OperationLimit;
            }
        }

        _count = 0;
        return CharstringError.None;
    }

    private CharstringError AlternatingLineTo(bool horizontalFirst)
    {
        _widthParsed = true;
        if (_count < 1)
        {
            return CharstringError.StackUnderflow;
        }

        bool horizontal = horizontalFirst;
        for (int i = 0; i < _count; i++)
        {
            if (!(horizontal ? LineTo(_stack[i], 0) : LineTo(0, _stack[i])))
            {
                return CharstringError.OperationLimit;
            }

            horizontal = !horizontal;
        }

        _count = 0;
        return CharstringError.None;
    }

    private CharstringError RRCurveTo()
    {
        _widthParsed = true;
        if (_count < 6)
        {
            return CharstringError.StackUnderflow;
        }

        for (int i = 0; i + 5 < _count; i += 6)
        {
            if (!CurveTo(_stack[i], _stack[i + 1], _stack[i + 2], _stack[i + 3], _stack[i + 4], _stack[i + 5]))
            {
                return CharstringError.OperationLimit;
            }
        }

        _count = 0;
        return CharstringError.None;
    }

    private CharstringError RCurveLine()
    {
        _widthParsed = true;
        if (_count < 8)
        {
            return CharstringError.StackUnderflow;
        }

        int curves = (_count - 2) / 6;
        int i = 0;
        for (int c = 0; c < curves; c++, i += 6)
        {
            if (!CurveTo(_stack[i], _stack[i + 1], _stack[i + 2], _stack[i + 3], _stack[i + 4], _stack[i + 5]))
            {
                return CharstringError.OperationLimit;
            }
        }

        if (!LineTo(_stack[i], _stack[i + 1]))
        {
            return CharstringError.OperationLimit;
        }

        _count = 0;
        return CharstringError.None;
    }

    private CharstringError RLineCurve()
    {
        _widthParsed = true;
        if (_count < 8)
        {
            return CharstringError.StackUnderflow;
        }

        int lines = (_count - 6) / 2;
        int i = 0;
        for (int l = 0; l < lines; l++, i += 2)
        {
            if (!LineTo(_stack[i], _stack[i + 1]))
            {
                return CharstringError.OperationLimit;
            }
        }

        if (!CurveTo(_stack[i], _stack[i + 1], _stack[i + 2], _stack[i + 3], _stack[i + 4], _stack[i + 5]))
        {
            return CharstringError.OperationLimit;
        }

        _count = 0;
        return CharstringError.None;
    }

    private CharstringError VVCurveTo()
    {
        _widthParsed = true;
        int i = _count & 1;
        if (_count - i < 4)
        {
            return CharstringError.StackUnderflow;
        }

        int dx1 = i == 1 ? _stack[0] : 0;
        for (; i + 3 < _count; i += 4)
        {
            if (!CurveTo(dx1, _stack[i], _stack[i + 1], _stack[i + 2], 0, _stack[i + 3]))
            {
                return CharstringError.OperationLimit;
            }

            dx1 = 0;
        }

        _count = 0;
        return CharstringError.None;
    }

    private CharstringError HHCurveTo()
    {
        _widthParsed = true;
        int i = _count & 1;
        if (_count - i < 4)
        {
            return CharstringError.StackUnderflow;
        }

        int dy1 = i == 1 ? _stack[0] : 0;
        for (; i + 3 < _count; i += 4)
        {
            if (!CurveTo(_stack[i], dy1, _stack[i + 1], _stack[i + 2], _stack[i + 3], 0))
            {
                return CharstringError.OperationLimit;
            }

            dy1 = 0;
        }

        _count = 0;
        return CharstringError.None;
    }

    private CharstringError AlternatingCurveTo(bool horizontalFirst)
    {
        _widthParsed = true;
        if (_count < 4)
        {
            return CharstringError.StackUnderflow;
        }

        bool horizontal = horizontalFirst;
        for (int i = 0; i + 3 < _count; i += 4)
        {
            // The fifth operand of the last curve, when present, is the end point's coordinate across the curve's last tangent.
            int last = _count - i == 5 ? _stack[i + 4] : 0;
            bool ok = horizontal
                ? CurveTo(_stack[i], 0, _stack[i + 1], _stack[i + 2], last, _stack[i + 3])
                : CurveTo(0, _stack[i], _stack[i + 1], _stack[i + 2], _stack[i + 3], last);
            if (!ok)
            {
                return CharstringError.OperationLimit;
            }

            horizontal = !horizontal;
        }

        _count = 0;
        return CharstringError.None;
    }

    private CharstringError EndChar(bool allowSeac, out SeacComponents? seac)
    {
        seac = null;
        int first = TakeWidth(_count is 1 or 5);
        if (_count - first >= 4)
        {
            if (!allowSeac)
            {
                return CharstringError.InvalidSeac;
            }

            int baseCode = _stack[first + 2] >> 16;
            int accentCode = _stack[first + 3] >> 16;
            if (baseCode is < 0 or > 255 || accentCode is < 0 or > 255)
            {
                return CharstringError.InvalidSeac;
            }

            seac = new SeacComponents(_stack[first], _stack[first + 1], baseCode, accentCode);
        }

        ClosePath();
        _count = 0;
        return CharstringError.None;
    }

    private CharstringError Escape(int b1)
    {
        switch (b1)
        {
            case 0: // dotsection, deprecated: ignored
                _count = 0;
                return CharstringError.None;
            case 3: // and
                return Binary(static (a, b) => a != 0 && b != 0 ? One : 0);
            case 4: // or
                return Binary(static (a, b) => a != 0 || b != 0 ? One : 0);
            case 5: // not
                if (_count < 1)
                {
                    return CharstringError.StackUnderflow;
                }

                _stack[_count - 1] = _stack[_count - 1] == 0 ? One : 0;
                return CharstringError.None;
            case 9: // abs
                if (_count < 1)
                {
                    return CharstringError.StackUnderflow;
                }

                _stack[_count - 1] = Saturate(Math.Abs((long)_stack[_count - 1]));
                return CharstringError.None;
            case 10: // add
                return Binary(static (a, b) => Saturate((long)a + b));
            case 11: // sub
                return Binary(static (a, b) => Saturate((long)a - b));
            case 12: // div
                if (_count < 2)
                {
                    return CharstringError.StackUnderflow;
                }

                if (_stack[_count - 1] == 0)
                {
                    return CharstringError.InvalidOperand;
                }

                _stack[_count - 2] = Saturate(((long)_stack[_count - 2] << 16) / _stack[_count - 1]);
                _count--;
                return CharstringError.None;
            case 14: // neg
                if (_count < 1)
                {
                    return CharstringError.StackUnderflow;
                }

                _stack[_count - 1] = Saturate(-(long)_stack[_count - 1]);
                return CharstringError.None;
            case 15: // eq
                return Binary(static (a, b) => a == b ? One : 0);
            case 18: // drop
                if (_count < 1)
                {
                    return CharstringError.StackUnderflow;
                }

                _count--;
                return CharstringError.None;
            case 20: // put
                {
                    if (_count < 2)
                    {
                        return CharstringError.StackUnderflow;
                    }

                    int index = _stack[_count - 1] >> 16;
                    if ((uint)index >= TransientArraySize)
                    {
                        return CharstringError.InvalidOperand;
                    }

                    _transient[index] = _stack[_count - 2];
                    _count -= 2;
                    return CharstringError.None;
                }

            case 21: // get
                {
                    if (_count < 1)
                    {
                        return CharstringError.StackUnderflow;
                    }

                    int index = _stack[_count - 1] >> 16;
                    if ((uint)index >= TransientArraySize)
                    {
                        return CharstringError.InvalidOperand;
                    }

                    _stack[_count - 1] = _transient[index];
                    return CharstringError.None;
                }

            case 22: // ifelse
                if (_count < 4)
                {
                    return CharstringError.StackUnderflow;
                }

                _stack[_count - 4] = _stack[_count - 2] <= _stack[_count - 1] ? _stack[_count - 4] : _stack[_count - 3];
                _count -= 3;
                return CharstringError.None;
            case 23: // random
                if (_count == MaxStack)
                {
                    return CharstringError.StackOverflow;
                }

                _random = unchecked((_random * 1_103_515_245u) + 12_345u);
                _stack[_count++] = (int)((_random >> 16) & 0xFFFF) + 1;
                return CharstringError.None;
            case 24: // mul
                return Binary(static (a, b) => Saturate(((long)a * b) >> 16));
            case 26: // sqrt
                if (_count < 1)
                {
                    return CharstringError.StackUnderflow;
                }

                if (_stack[_count - 1] < 0)
                {
                    return CharstringError.InvalidOperand;
                }

                _stack[_count - 1] = IntegerSqrt(_stack[_count - 1]);
                return CharstringError.None;
            case 27: // dup
                if (_count < 1)
                {
                    return CharstringError.StackUnderflow;
                }

                if (_count == MaxStack)
                {
                    return CharstringError.StackOverflow;
                }

                _stack[_count] = _stack[_count - 1];
                _count++;
                return CharstringError.None;
            case 28: // exch
                if (_count < 2)
                {
                    return CharstringError.StackUnderflow;
                }

                (_stack[_count - 2], _stack[_count - 1]) = (_stack[_count - 1], _stack[_count - 2]);
                return CharstringError.None;
            case 29: // index
                {
                    if (_count < 2)
                    {
                        return CharstringError.StackUnderflow;
                    }

                    int i = _stack[_count - 1] >> 16;
                    int remaining = _count - 1;
                    if (i < 0)
                    {
                        i = 0;
                    }

                    if (i >= remaining)
                    {
                        return CharstringError.InvalidOperand;
                    }

                    _stack[_count - 1] = _stack[remaining - 1 - i];
                    return CharstringError.None;
                }

            case 30: // roll
                {
                    if (_count < 2)
                    {
                        return CharstringError.StackUnderflow;
                    }

                    int shift = _stack[_count - 1] >> 16;
                    int n = _stack[_count - 2] >> 16;
                    _count -= 2;
                    if (n < 0 || n > _count)
                    {
                        return CharstringError.InvalidOperand;
                    }

                    if (n > 1)
                    {
                        int j = ((shift % n) + n) % n;
                        Span<int> segment = _stack.Slice(_count - n, n);
                        segment.Reverse();
                        segment[..j].Reverse();
                        segment[j..].Reverse();
                    }

                    return CharstringError.None;
                }

            case 34: // hflex
                return HFlex();
            case 35: // flex
                return Flex();
            case 36: // hflex1
                return HFlex1();
            case 37: // flex1
                return Flex1();
            default:
                return CharstringError.ReservedOperator;
        }
    }

    private CharstringError Binary(Func<int, int, int> operation)
    {
        if (_count < 2)
        {
            return CharstringError.StackUnderflow;
        }

        _stack[_count - 2] = operation(_stack[_count - 2], _stack[_count - 1]);
        _count--;
        return CharstringError.None;
    }

    private CharstringError HFlex()
    {
        _widthParsed = true;
        if (_count < 7)
        {
            return CharstringError.StackUnderflow;
        }

        Span<int> s = _stack;
        bool ok = CurveTo(s[0], 0, s[1], s[2], s[3], 0)
            && CurveTo(s[4], 0, s[5], -s[2], s[6], 0);
        _count = 0;
        return ok ? CharstringError.None : CharstringError.OperationLimit;
    }

    private CharstringError Flex()
    {
        _widthParsed = true;
        if (_count < 13)
        {
            return CharstringError.StackUnderflow;
        }

        // The flex depth (the 13th operand) only matters to hinting; the curves are always drawn.
        Span<int> s = _stack;
        bool ok = CurveTo(s[0], s[1], s[2], s[3], s[4], s[5])
            && CurveTo(s[6], s[7], s[8], s[9], s[10], s[11]);
        _count = 0;
        return ok ? CharstringError.None : CharstringError.OperationLimit;
    }

    private CharstringError HFlex1()
    {
        _widthParsed = true;
        if (_count < 9)
        {
            return CharstringError.StackUnderflow;
        }

        Span<int> s = _stack;
        int dy6 = Saturate(-((long)s[1] + s[3] + s[7]));
        bool ok = CurveTo(s[0], s[1], s[2], s[3], s[4], 0)
            && CurveTo(s[5], 0, s[6], s[7], s[8], dy6);
        _count = 0;
        return ok ? CharstringError.None : CharstringError.OperationLimit;
    }

    private CharstringError Flex1()
    {
        _widthParsed = true;
        if (_count < 11)
        {
            return CharstringError.StackUnderflow;
        }

        Span<int> s = _stack;
        long dx = (long)s[0] + s[2] + s[4] + s[6] + s[8];
        long dy = (long)s[1] + s[3] + s[5] + s[7] + s[9];
        int dx6;
        int dy6;
        if (Math.Abs(dx) > Math.Abs(dy))
        {
            dx6 = s[10];
            dy6 = Saturate(-dy);
        }
        else
        {
            dx6 = Saturate(-dx);
            dy6 = s[10];
        }

        bool ok = CurveTo(s[0], s[1], s[2], s[3], s[4], s[5])
            && CurveTo(s[6], s[7], s[8], s[9], dx6, dy6);
        _count = 0;
        return ok ? CharstringError.None : CharstringError.OperationLimit;
    }

    private bool StartContour()
    {
        if (_contourOpen)
        {
            return true;
        }

        if (++_operations > MaxOperations)
        {
            return false;
        }

        _path.MoveTo(Saturate((long)_x + _originX), Saturate((long)_y + _originY));
        _contourOpen = true;
        return true;
    }

    private bool LineTo(int dx, int dy)
    {
        if (!StartContour() || ++_operations > MaxOperations)
        {
            return false;
        }

        _x = Saturate((long)_x + dx);
        _y = Saturate((long)_y + dy);
        _path.LineTo(Saturate((long)_x + _originX), Saturate((long)_y + _originY));
        return true;
    }

    private bool CurveTo(int dx1, int dy1, int dx2, int dy2, int dx3, int dy3)
    {
        if (!StartContour() || ++_operations > MaxOperations)
        {
            return false;
        }

        int x1 = Saturate((long)_x + dx1);
        int y1 = Saturate((long)_y + dy1);
        int x2 = Saturate((long)x1 + dx2);
        int y2 = Saturate((long)y1 + dy2);
        _x = Saturate((long)x2 + dx3);
        _y = Saturate((long)y2 + dy3);
        _path.CubicTo(
            Saturate((long)x1 + _originX),
            Saturate((long)y1 + _originY),
            Saturate((long)x2 + _originX),
            Saturate((long)y2 + _originY),
            Saturate((long)_x + _originX),
            Saturate((long)_y + _originY));
        return true;
    }

    private void ClosePath()
    {
        if (_contourOpen)
        {
            _path.ClosePath();
            _contourOpen = false;
        }
    }

    private readonly record struct Frame(ReadOnlyMemory<byte> Code, int Position);

    [InlineArray(MaxSubroutineDepth)]
    private struct FrameBuffer
    {
        private Frame _element;
    }
}

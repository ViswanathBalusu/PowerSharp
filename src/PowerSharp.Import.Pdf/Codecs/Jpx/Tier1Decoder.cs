// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;

namespace PowerSharp.Import.Pdf.Codecs.Jpx;

/// <summary>
/// Decodes code-blocks (ITU-T T.800 annex D): the coefficients of a sub-band bit-plane by bit-plane, each in up to three coding passes. One decoder can be
/// used for block after block.
/// </summary>
internal sealed class Tier1Decoder
{
    /// <summary>The first pass, counted from the first cleanup pass, that is raw with selective arithmetic coding bypass.</summary>
    public const int FirstRawPass = 10;

    // The labels of the contexts (tables D.1, D.3 and D.4) and those of the run-length and the uniform context.
    private const int FirstSignContext = 9;
    private const int FirstRefinementContext = 14;
    private const int RunLengthContext = 17;
    private const int UniformContext = 18;
    private const int ContextCount = 19;

    // The state of a coefficient: which neighbours are significant, which of the four at the sides are negative, and its own state.
    private const int West = 1 << 0;
    private const int East = 1 << 1;
    private const int North = 1 << 2;
    private const int South = 1 << 3;
    private const int NorthWest = 1 << 4;
    private const int NorthEast = 1 << 5;
    private const int SouthWest = 1 << 6;
    private const int SouthEast = 1 << 7;
    private const int Neighbours = 0xFF;
    private const int NegativeShift = 8;
    private const int Significant = 1 << 12;
    private const int Visited = 1 << 13;
    private const int Refined = 1 << 14;
    private const int Negative = 1 << 15;

    private const int StripeHeight = 4;

    private static readonly byte[][] s_significance = [.. Enumerable.Range(0, 4).Select(static kind => Significance((JpxBandKind)kind))];
    private static readonly (byte Context, byte Flip)[] s_signs = Signs();

    private readonly byte[] _contexts = new byte[ContextCount];
    private ushort[] _flags = [];
    private long[] _magnitudes = [];
    private byte[] _table = s_significance[0];
    private MqDecoder? _coder;
    private RawReader? _raw;
    private int _width;
    private int _height;
    private bool _causal;

    // The lowest bit-plane that was decoded, and whether only the significance propagation pass of it was.
    private int _plane;
    private bool _isPartial;

    /// <summary>Decodes a code-block.</summary>
    /// <param name="block">The block with its codeword segments.</param>
    /// <param name="kind">The kind of the sub-band.</param>
    /// <param name="bitPlanes">The number of bit-planes, with the shift of a region of interest.</param>
    /// <param name="style">The style of the passes.</param>
    /// <returns><see langword="false"/> when the data is invalid; what was decoded before stays.</returns>
    public bool Decode(JpxCodeBlock block, JpxBandKind kind, int bitPlanes, JpxBlockStyle style)
    {
        _width = (int)block.Area.Width;
        _height = (int)block.Area.Height;
        int cells = (_width + 2) * (_height + 2);
        if (_flags.Length < cells)
        {
            _flags = new ushort[cells];
            _magnitudes = new long[cells];
        }

        _flags.AsSpan(0, cells).Clear();
        _magnitudes.AsSpan(0, _width * _height).Clear();
        _table = s_significance[(int)kind];
        _causal = (style & JpxBlockStyle.VerticallyCausal) != 0;
        _plane = Math.Max(0, bitPlanes - block.ZeroPlanes);
        _isPartial = false;
        ResetContexts();

        int pass = 0;
        foreach (JpxCodewordSegment segment in block.Segments)
        {
            ReadOnlyMemory<byte> data = segment.Chunks.Count switch
            {
                0 => default,
                1 => segment.Chunks[0],
                _ => (byte[])[.. segment.Chunks.SelectMany(static chunk => chunk.ToArray())],
            };

            // The raw passes are the significance propagation and refinement passes, which are 1 and 2 of three.
            bool raw = (style & JpxBlockStyle.Bypass) != 0 && pass >= FirstRawPass && pass % 3 != 0;
            _coder = raw ? null : new MqDecoder(data);
            _raw = raw ? new RawReader(data) : null;
            for (int i = 0; i < segment.Passes; i++, pass++)
            {
                if (pass == 0 || pass % 3 == 1)
                {
                    if (_plane <= 0)
                    {
                        // More passes than bit-planes.
                        return false;
                    }

                    _plane--;
                }

                switch (pass % 3)
                {
                    case 0:
                        Cleanup();
                        _isPartial = false;
                        if ((style & JpxBlockStyle.SegmentationSymbols) != 0 && !IsSegmentationSymbol())
                        {
                            return false;
                        }

                        break;

                    case 1:
                        Propagate();
                        _isPartial = true;
                        break;

                    default:
                        Refine();
                        _isPartial = false;
                        break;
                }

                if ((style & JpxBlockStyle.Reset) != 0)
                {
                    ResetContexts();
                }

                if (segment.IsTruncated && _coder is not { IsPastEnd: false })
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Gets a coefficient of the last block that was decoded.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="missing">The lowest bit-plane of the coefficient that was decoded; 0 when it is complete.</param>
    /// <returns>The value; the bits below <paramref name="missing"/> are zero.</returns>
    public long Coefficient(int x, int y, out int missing)
    {
        int flags = _flags[Cell(x, y)];
        long magnitude = _magnitudes[(y * _width) + x];
        missing = _plane + (_isPartial && (flags & Visited) == 0 ? 1 : 0);
        return (flags & Negative) != 0 ? -magnitude : magnitude;
    }

    private static byte[] Significance(JpxBandKind kind)
    {
        // Table D.1.
        byte[] table = new byte[256];
        for (int i = 0; i < table.Length; i++)
        {
            int horizontal = Count(i, West) + Count(i, East);
            int vertical = Count(i, North) + Count(i, South);
            int diagonal = Count(i, NorthWest) + Count(i, NorthEast) + Count(i, SouthWest) + Count(i, SouthEast);
            if (kind == JpxBandKind.HighHigh)
            {
                int sides = Math.Min(2, horizontal + vertical);
                table[i] = (byte)(diagonal switch
                {
                    >= 3 => 8,
                    2 => 6 + Math.Min(1, sides),
                    1 => 3 + sides,
                    _ => sides,
                });
                continue;
            }

            if (kind == JpxBandKind.HighLow)
            {
                (horizontal, vertical) = (vertical, horizontal);
            }

            table[i] = (byte)(horizontal switch
            {
                2 => 8,
                1 => vertical > 0 ? 7 : diagonal > 0 ? 6 : 5,
                _ => vertical > 0 ? 2 + vertical : Math.Min(2, diagonal),
            });
        }

        return table;
    }

    private static (byte Context, byte Flip)[] Signs()
    {
        // Tables D.2 and D.3; the index has the four neighbours at the sides, and above them their signs.
        var table = new (byte, byte)[256];
        for (int i = 0; i < table.Length; i++)
        {
            int horizontal = Contribution(i, West) + Contribution(i, East);
            int vertical = Contribution(i, North) + Contribution(i, South);
            horizontal = Math.Clamp(horizontal, -1, 1);
            vertical = Math.Clamp(vertical, -1, 1);
            bool flips = horizontal < 0 || (horizontal == 0 && vertical < 0);
            int label = horizontal == 0 ? Math.Abs(vertical) : 3 + (horizontal * vertical);
            table[i] = ((byte)(FirstSignContext + label), flips ? (byte)1 : (byte)0);
        }

        return table;

        static int Contribution(int index, int neighbour)
        {
            return (index & neighbour) == 0 ? 0 : (index & (neighbour << 4)) == 0 ? 1 : -1;
        }
    }

    private static int Count(int flags, int flag)
    {
        return (flags & flag) != 0 ? 1 : 0;
    }

    private int Cell(int x, int y)
    {
        return ((y + 1) * (_width + 2)) + x + 1;
    }

    // Table D.7.
    private void ResetContexts()
    {
        _contexts.AsSpan().Clear();
        _contexts[0] = MqDecoder.Context(4);
        _contexts[RunLengthContext] = MqDecoder.Context(3);
        _contexts[UniformContext] = MqDecoder.Context(46);
    }

    private int Bit(int context)
    {
        return _coder is null ? _raw!.Bit() : _coder.Decode(ref _contexts[context]);
    }

    // Section D.3.1.
    private void Propagate()
    {
        for (int top = 0; top < _height; top += StripeHeight)
        {
            int bottom = Math.Min(top + StripeHeight, _height);
            for (int x = 0; x < _width; x++)
            {
                int cell = Cell(x, top);
                for (int y = top; y < bottom; y++, cell += _width + 2)
                {
                    int flags = _flags[cell];
                    if ((flags & Neighbours) == 0 || (flags & Significant) != 0)
                    {
                        continue;
                    }

                    _flags[cell] |= Visited;
                    if (Bit(_table[flags & Neighbours]) != 0)
                    {
                        BecomeSignificant(x, y, cell);
                    }
                }
            }
        }
    }

    // Section D.3.3.
    private void Refine()
    {
        for (int top = 0; top < _height; top += StripeHeight)
        {
            int bottom = Math.Min(top + StripeHeight, _height);
            for (int x = 0; x < _width; x++)
            {
                int cell = Cell(x, top);
                for (int y = top; y < bottom; y++, cell += _width + 2)
                {
                    int flags = _flags[cell];
                    if ((flags & (Significant | Visited)) != Significant)
                    {
                        continue;
                    }

                    int context = FirstRefinementContext + ((flags & Refined) != 0 ? 2 : (flags & Neighbours) != 0 ? 1 : 0);
                    _magnitudes[(y * _width) + x] |= (long)Bit(context) << _plane;
                    _flags[cell] |= Refined;
                }
            }
        }
    }

    // Section D.3.4.
    private void Cleanup()
    {
        const int Untouched = Neighbours | Significant | Visited;
        int stride = _width + 2;
        for (int top = 0; top < _height; top += StripeHeight)
        {
            int bottom = Math.Min(top + StripeHeight, _height);
            for (int x = 0; x < _width; x++)
            {
                int y = top;
                int cell = Cell(x, top);
                bool isSignificant = false;
                if (bottom - top == StripeHeight
                    && ((_flags[cell] | _flags[cell + stride] | _flags[cell + (2 * stride)] | _flags[cell + (3 * stride)]) & Untouched) == 0)
                {
                    if (Bit(RunLengthContext) == 0)
                    {
                        continue;
                    }

                    int skipped = Bit(UniformContext) << 1;
                    skipped |= Bit(UniformContext);
                    y += skipped;
                    cell += skipped * stride;
                    isSignificant = true;
                }

                for (; y < bottom; y++, cell += stride)
                {
                    int flags = _flags[cell];
                    if (!isSignificant && ((flags & (Significant | Visited)) != 0 || Bit(_table[flags & Neighbours]) == 0))
                    {
                        continue;
                    }

                    isSignificant = false;
                    BecomeSignificant(x, y, cell);
                }
            }
        }

        foreach (ref ushort flags in _flags.AsSpan(0, stride * (_height + 2)))
        {
            flags &= unchecked((ushort)~Visited);
        }
    }

    // Section D.3.2; the neighbours learn that the coefficient is significant.
    private void BecomeSignificant(int x, int y, int cell)
    {
        int flags = _flags[cell];
        int sign;
        if (_coder is null)
        {
            sign = _raw!.Bit();
        }
        else
        {
            (byte context, byte flip) = s_signs[(flags & 0xF) | ((flags >> (NegativeShift - 4)) & 0xF0)];
            sign = Bit(context) ^ flip;
        }

        int negative = sign << NegativeShift;
        int stride = _width + 2;
        _magnitudes[(y * _width) + x] = 1L << _plane;
        _flags[cell] |= (ushort)(Significant | (sign != 0 ? Negative : 0));
        _flags[cell - 1] |= (ushort)(East | (negative * East));
        _flags[cell + 1] |= (ushort)(West | (negative * West));
        _flags[cell + stride] |= (ushort)(North | (negative * North));
        _flags[cell + stride - 1] |= NorthEast;
        _flags[cell + stride + 1] |= NorthWest;
        if (_causal && y % StripeHeight == 0)
        {
            // Section D.7: the stripe above does not know the one below it.
            return;
        }

        _flags[cell - stride] |= (ushort)(South | (negative * South));
        _flags[cell - stride - 1] |= SouthEast;
        _flags[cell - stride + 1] |= SouthWest;
    }

    // Section D.5.
    private bool IsSegmentationSymbol()
    {
        int symbol = 0;
        for (int i = 0; i < 4; i++)
        {
            symbol = (symbol << 1) | Bit(UniformContext);
        }

        return symbol == 0b1010;
    }

    /// <summary>Reads the bits of raw passes, with the bit that is stuffed after 0xFF (section D.6).</summary>
    private sealed class RawReader(ReadOnlyMemory<byte> data)
    {
        private int _position;
        private int _bits;
        private int _count;

        public int Bit()
        {
            if (_count == 0)
            {
                ReadOnlySpan<byte> bytes = data.Span;
                _count = _bits == 0xFF ? 7 : 8;
                _bits = _position < bytes.Length ? bytes[_position++] : 0;
            }

            _count--;
            return (_bits >> _count) & 1;
        }
    }
}

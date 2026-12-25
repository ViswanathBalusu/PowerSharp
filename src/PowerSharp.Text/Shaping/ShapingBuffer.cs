// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Layout;

namespace PowerSharp.Text.Shaping;

/// <summary>What the shaping stages know about a glyph of the buffer besides its ID and cluster.</summary>
[Flags]
internal enum GlyphProperties : ushort
{
    /// <summary>No property.</summary>
    None = 0,

    /// <summary>A mark: <c>GDEF</c> glyph class 3, or, when the face has no glyph classes, a character of General_Category Mn or Me that is not default-ignorable.</summary>
    Mark = 1 << 0,

    /// <summary>A glyph that replaced several glyphs: a GSUB ligature substitution formed it (set by the substitution stage).</summary>
    Ligature = 1 << 1,

    /// <summary>The character is Default_Ignorable_Code_Point: the finishing stage hides it (chapter 12 section 6.10.1, step 7).</summary>
    DefaultIgnorable = 1 << 2,

    /// <summary>The character is a variation selector (Variation_Selector: U+180B to U+180D, U+180F, U+FE00 to U+FE0F, U+E0100 to U+E01EF).</summary>
    VariationSelector = 1 << 3,

    /// <summary>The glyph is the glyph of a variation sequence of the <c>cmap</c> format 14 subtable.</summary>
    VariationSequence = 1 << 4,

    /// <summary>The face maps no glyph to the character: the glyph is 0 (<c>.notdef</c>).</summary>
    Unmapped = 1 << 5,

    /// <summary>The character was replaced by its Bidi_Mirroring_Glyph (chapter 12 section 6.8).</summary>
    Mirrored = 1 << 6,

    /// <summary>A GSUB lookup substituted the glyph.</summary>
    Substituted = 1 << 7,

    /// <summary>
    /// The glyph is one of several that a GSUB multiple substitution put in place of one glyph; <see cref="GlyphInfo.LigatureComponent"/>
    /// holds its index in that sequence, so that mark positioning can attach to the first of them only.
    /// </summary>
    Multiplied = 1 << 8,

    /// <summary>
    /// A lookup that applied looked at glyphs on both sides of the start of this glyph's cluster: shaping the text before and after it
    /// separately could give other glyphs or positions (<see cref="SafeToBreak"/>, FR-LYT-150). Implies <see cref="UnsafeToConcat"/>.
    /// </summary>
    UnsafeToBreak = 1 << 9,

    /// <summary>A lookup looked at glyphs on both sides of the start of this glyph's cluster, whether or not it applied (<see cref="SafeToBreak"/>).</summary>
    UnsafeToConcat = 1 << 10,

    /// <summary>
    /// A GSUB lookup substituted the glyph since a script shaper last cleared the flag, also by the same glyph: fonts mark a pre-base form with
    /// such a substitution (<see cref="UseShaper"/>).
    /// </summary>
    SubstitutedLately = 1 << 11,
}

/// <summary>One glyph of a <see cref="ShapingBuffer"/>.</summary>
internal struct GlyphInfo
{
    /// <summary>The character the glyph stands for, after normalization and mirroring; for a ligature, the character of its first component.</summary>
    public int CodePoint;

    /// <summary>The UTF-16 index, in the context text, of the start of the cluster.</summary>
    public int Cluster;

    /// <summary>The glyph ID; 0 until the mapping stage runs.</summary>
    public ushort GlyphId;

    /// <summary>The properties.</summary>
    public GlyphProperties Properties;

    /// <summary>The Canonical_Combining_Class of <see cref="CodePoint"/>.</summary>
    public byte CombiningClass;

    /// <summary>The feature mask (<see cref="FeaturePlan"/>): a lookup applies to the glyph when its mask shares a bit with this one.</summary>
    public uint Mask;

    /// <summary>
    /// The glyph class that lookup flags test (<see cref="LookupFlagFilter"/>): the <c>GDEF</c> class of the glyph when the face has glyph
    /// classes; otherwise mark for a mark (<see cref="GlyphProperties.Mark"/>), ligature for a glyph a ligature substitution formed and
    /// base for any other glyph. Set when substitution starts (<see cref="GsubApplier.SetGlyphClasses"/>) and on every substitution.
    /// </summary>
    public GlyphClass Class;

    /// <summary>
    /// The ligature the glyph belongs to, 0 for none: a ligature glyph has the ID it was given when it was formed, and a mark that lay
    /// between its components, or followed them, has the same ID with <see cref="LigatureComponent"/> telling which component it follows.
    /// </summary>
    public int LigatureId;

    /// <summary>
    /// For a mark with a <see cref="LigatureId"/>, the component of the ligature it attaches to, from 1; for a glyph of a multiple
    /// substitution (<see cref="GlyphProperties.Multiplied"/>), its index in the sequence, from 0; otherwise 0 (a ligature glyph itself).
    /// </summary>
    public int LigatureComponent;

    /// <summary>For a ligature glyph, the number of components it was formed from (counting the components of ligatures it absorbed); 0 otherwise.</summary>
    public int ComponentCount;

    /// <summary>The Indic shaper's data (chapter 12 FR-LYT-173): character class, reordering position and syllable; default for other scripts.</summary>
    public IndicGlyphData Indic;

    /// <summary>Gets the number of components the glyph stands for: <see cref="ComponentCount"/> for a ligature glyph, 1 for any other glyph.</summary>
    public readonly int Components => Class == GlyphClass.Ligature && ComponentCount > 0 ? ComponentCount : 1;

    /// <summary>Sets the glyph class and keeps <see cref="GlyphProperties.Mark"/> in step with it.</summary>
    /// <param name="value">The class.</param>
    public void SetClass(GlyphClass value)
    {
        Class = value;
        Properties = value == GlyphClass.Mark ? Properties | GlyphProperties.Mark : Properties & ~GlyphProperties.Mark;
    }
}

/// <summary>
/// The working buffer of <see cref="TextShaper"/> (chapter 12 section 6.10, FR-LYT-140, FR-LYT-149): the glyph infos and positions of
/// one item in logical order, each glyph with the UTF-16 index of its cluster in the context text.
/// </summary>
/// <remarks>
/// <para>
/// The stages of chapter 12 section 6.10.1 run on the buffer in order. The normalization stage fills it with one entry per character,
/// all characters of a grapheme cluster sharing the cluster of its first code unit; the mapping stage gives every entry a glyph; later
/// stages substitute, reorder and position glyphs. Whatever they do, a stage that joins glyphs of several clusters merges those
/// clusters (<see cref="MergeClusters"/>), and the finishing stage makes the clusters monotonic (<see cref="MakeClustersMonotonic"/>),
/// so every glyph of the result maps to one UTF-16 range made of whole grapheme clusters.
/// </para>
/// <para>
/// A substitution pass reads the glyphs from a cursor (<see cref="Index"/>) and writes its result to an output sequence
/// (<see cref="ClearOutput"/>, <see cref="NextGlyph"/>, <see cref="ReplaceGlyph"/>, <see cref="SwapBuffers"/>): the glyphs before the
/// cursor are the output written so far, which backtrack sequences match (<see cref="GetBacktrack"/>), the glyphs from the cursor on are
/// the input not yet read, which input and lookahead sequences match. Every pass is linear in the number of glyphs; only a nested
/// lookup that rewinds before the cursor (<see cref="MoveTo"/>) moves glyphs back.
/// </para>
/// <para>
/// The buffer may hold at most <see cref="MaxLength"/> glyphs, <c>Shaping.MaxBufferFactor</c> (32) per UTF-16 code unit of the item, and
/// shaping may run at most <see cref="MaxOperations"/> operations, <c>Shaping.MaxOperationsFactor</c> (1,024) per code unit and at least
/// 16,384 (chapter 12 section 8.2). A stage that would exceed either limit leaves the glyphs as they are, sets
/// <see cref="BufferLimitExceeded"/> or <see cref="OperationLimitExceeded"/> and stops; <see cref="TextShaper"/> then reports PS1220 and
/// shapes the item again without layout features (<see cref="ShapingLimits"/>).
/// </para>
/// </remarks>
internal sealed class ShapingBuffer
{
    /// <summary>The most glyphs per UTF-16 code unit of the item: <c>Shaping.MaxBufferFactor</c> (chapter 12 section 8.2).</summary>
    public const int MaxBufferFactor = TextLimits.ShapingMaxBufferFactor;

    private const int MinimumCapacity = 8;

    private GlyphInfo[] _info;
    private GlyphPosition[] _positions;
    private int _count;
    private GlyphInfo[] _output = [];
    private int _outputLength;
    private int _index;
    private bool _haveOutput;
    private long _operations;
    private int _lastLigatureId;

    /// <summary>Initializes an empty buffer for an item.</summary>
    /// <param name="textStart">The UTF-16 index of the item in the context text.</param>
    /// <param name="textLength">The number of UTF-16 code units of the item.</param>
    /// <param name="direction">The direction of the item.</param>
    /// <param name="vertical"><see langword="true"/> for vertical text.</param>
    public ShapingBuffer(int textStart, int textLength, TextDirection direction, bool vertical)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(textStart);
        ArgumentOutOfRangeException.ThrowIfNegative(textLength);
        TextStart = textStart;
        TextLength = textLength;
        Direction = direction;
        IsVertical = vertical;
        MaxLength = (int)Math.Min(Array.MaxLength, Math.Max((long)textLength * MaxBufferFactor, MinimumCapacity));
        MaxOperations = TextLimits.MaxShapingOperations(textLength);
        int capacity = Math.Max(textLength, MinimumCapacity);
        _info = new GlyphInfo[capacity];
        _positions = new GlyphPosition[capacity];
    }

    /// <summary>Gets the UTF-16 index of the item in the context text.</summary>
    public int TextStart { get; }

    /// <summary>Gets the number of UTF-16 code units of the item.</summary>
    public int TextLength { get; }

    /// <summary>Gets the direction of the item.</summary>
    public TextDirection Direction { get; }

    /// <summary>Gets a value indicating whether the item is vertical text.</summary>
    public bool IsVertical { get; }

    /// <summary>Gets the variation instance that the text is shaped for; the default instance unless set.</summary>
    public VariationCoordinates Coordinates { get; init; }

    /// <summary>Gets the most glyphs the buffer may hold: <see cref="MaxBufferFactor"/> per UTF-16 code unit of the item.</summary>
    public int MaxLength { get; }

    /// <summary>Gets the number of glyphs.</summary>
    public int Count => _count;

    /// <summary>Gets the glyph infos, in logical order.</summary>
    public Span<GlyphInfo> Info => _info.AsSpan(0, _count);

    /// <summary>Gets the glyph positions, parallel to <see cref="Info"/>.</summary>
    public Span<GlyphPosition> Positions => _positions.AsSpan(0, _count);

    /// <summary>Gets the most operations shaping may run for the item: <c>Shaping.MaxOperationsFactor</c> per UTF-16 code unit, at least 16,384.</summary>
    public long MaxOperations { get; }

    /// <summary>Gets the operations counted so far (<see cref="TryCountOperation"/>).</summary>
    public long Operations => _operations;

    /// <summary>Gets a value indicating whether a stage needed more glyphs than <see cref="MaxLength"/> and stopped.</summary>
    public bool BufferLimitExceeded { get; private set; }

    /// <summary>Gets a value indicating whether a stage needed more operations than <see cref="MaxOperations"/> and stopped.</summary>
    public bool OperationLimitExceeded { get; private set; }

    /// <summary>Gets a value indicating whether either limit was exceeded: no stage changes the glyphs any more.</summary>
    public bool LimitExceeded => BufferLimitExceeded || OperationLimitExceeded;

    /// <summary>Gets a value indicating whether a substitution pass is writing an output sequence (<see cref="ClearOutput"/>).</summary>
    public bool HasOutput => _haveOutput;

    /// <summary>Gets or sets the cursor: the index in <see cref="Info"/> of the next glyph a pass reads, from 0 to <see cref="Count"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative or above <see cref="Count"/>.</exception>
    public int Index
    {
        get => _index;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, _count);
            _index = value;
        }
    }

    /// <summary>Gets the glyph at the cursor; <see cref="Index"/> must be less than <see cref="Count"/>.</summary>
    public ref GlyphInfo Current => ref _info[_index];

    /// <summary>
    /// Gets the number of glyphs before the cursor that a backtrack sequence may match: the output written so far during a substitution
    /// pass, the glyphs before <see cref="Index"/> otherwise.
    /// </summary>
    public int BacktrackLength => _haveOutput ? _outputLength : _index;

    /// <summary>Gets the number of glyphs from the cursor on: the input a pass has not read yet.</summary>
    public int LookaheadLength => _count - _index;

    /// <summary>Gets the output written so far by a substitution pass, or the glyphs before the cursor when there is no pass.</summary>
    public Span<GlyphInfo> Output => _haveOutput ? _output.AsSpan(0, _outputLength) : _info.AsSpan(0, _index);

    /// <summary>Gets a glyph before the cursor (see <see cref="BacktrackLength"/>).</summary>
    /// <param name="position">The position, less than <see cref="BacktrackLength"/>.</param>
    /// <returns>The glyph.</returns>
    public ref GlyphInfo GetBacktrack(int position)
    {
        return ref (_haveOutput ? _output : _info)[position];
    }

    /// <summary>Counts one shaping operation (FR-LYT-153).</summary>
    /// <returns><see langword="false"/>, with <see cref="OperationLimitExceeded"/> set, when the count passes <see cref="MaxOperations"/>.</returns>
    public bool TryCountOperation()
    {
        if (OperationLimitExceeded)
        {
            return false;
        }

        if (++_operations <= MaxOperations)
        {
            return true;
        }

        OperationLimitExceeded = true;
        return false;
    }

    /// <summary>Gives a new ligature its ID (<see cref="GlyphInfo.LigatureId"/>), unique in the buffer.</summary>
    /// <returns>The ID, from 1.</returns>
    public int AllocateLigatureId()
    {
        _lastLigatureId = _lastLigatureId == int.MaxValue ? 1 : _lastLigatureId + 1;
        return _lastLigatureId;
    }

    /// <summary>Starts a substitution pass: the cursor goes to the first glyph and the output is empty.</summary>
    public void ClearOutput()
    {
        _haveOutput = true;
        _outputLength = 0;
        _index = 0;
        if (_output.Length < _info.Length)
        {
            _output = new GlyphInfo[_info.Length];
        }
    }

    /// <summary>
    /// Ends a substitution pass: the glyphs not read yet follow the output, and the output becomes the glyphs of the buffer. The positions
    /// are reset to zero; positioning follows substitution.
    /// </summary>
    public void SwapBuffers()
    {
        if (!_haveOutput)
        {
            return;
        }

        int rest = _count - _index;
        EnsureOutputCapacity(_outputLength + rest);
        Array.Copy(_info, _index, _output, _outputLength, rest);
        _outputLength += rest;
        (_info, _output) = (_output, _info);
        _count = _outputLength;
        _haveOutput = false;
        _outputLength = 0;
        _index = 0;
        if (_positions.Length != _info.Length)
        {
            _positions = new GlyphPosition[_info.Length];
        }
        else
        {
            Array.Clear(_positions, 0, _count);
        }
    }

    /// <summary>Copies the glyph at the cursor to the output unchanged and moves the cursor on.</summary>
    public void NextGlyph()
    {
        EnsureOutputCapacity(_outputLength + 1);
        _output[_outputLength++] = _info[_index++];
    }

    /// <summary>Writes the glyph at the cursor to the output with another glyph ID and moves the cursor on.</summary>
    /// <param name="glyph">The new glyph ID.</param>
    /// <returns>The glyph written, for its class and properties to be set.</returns>
    public ref GlyphInfo ReplaceGlyph(ushort glyph)
    {
        ref GlyphInfo written = ref OutputGlyph(glyph);
        _index++;
        return ref written;
    }

    /// <summary>
    /// Writes a copy of the glyph at the cursor to the output with another glyph ID, without moving the cursor (a multiple substitution
    /// writes several, then <see cref="SkipGlyph"/>). The caller checks the growth first (<see cref="CanGrow"/>).
    /// </summary>
    /// <param name="glyph">The new glyph ID.</param>
    /// <returns>The glyph written.</returns>
    public ref GlyphInfo OutputGlyph(ushort glyph)
    {
        EnsureOutputCapacity(_outputLength + 1);
        ref GlyphInfo written = ref _output[_outputLength++];
        written = _info[_index];
        written.GlyphId = glyph;
        return ref written;
    }

    /// <summary>Moves the cursor past the glyph at it without writing it (it was consumed by a substitution).</summary>
    public void SkipGlyph()
    {
        _index++;
    }

    /// <summary>
    /// Drops the glyph at the cursor (a multiple substitution with an empty sequence) and moves the cursor on. When no neighbour shares
    /// its cluster, the cluster joins the previous glyph of the output, or else the next glyph, so the characters keep a glyph.
    /// </summary>
    public void DeleteGlyph()
    {
        int cluster = _info[_index].Cluster;
        bool shared = (_index + 1 < _count && _info[_index + 1].Cluster == cluster) || (_outputLength > 0 && _output[_outputLength - 1].Cluster == cluster);
        if (!shared && _haveOutput && _outputLength > 0)
        {
            int previous = _output[_outputLength - 1].Cluster;
            for (int i = _outputLength; cluster < previous && i > 0 && _output[i - 1].Cluster == previous; i--)
            {
                _output[i - 1].Cluster = cluster;
            }
        }
        else if (!shared && _index + 1 < _count)
        {
            MergeClusters(_index, _index + 2);
        }

        _index++;
    }

    /// <summary>
    /// Tells whether the buffer may grow by a number of glyphs: the glyphs written, those not read yet and the new ones must not pass
    /// <see cref="MaxLength"/>. Sets <see cref="BufferLimitExceeded"/> when they would.
    /// </summary>
    /// <param name="glyphs">The number of glyphs to add.</param>
    /// <returns><see langword="true"/> when the buffer may grow.</returns>
    public bool CanGrow(int glyphs)
    {
        long length = (_haveOutput ? _outputLength + (long)(_count - _index) : _count) + glyphs;
        if (length <= MaxLength)
        {
            return true;
        }

        BufferLimitExceeded = true;
        return false;
    }

    /// <summary>
    /// Moves the cursor so that <paramref name="position"/> glyphs precede it, counting the output written so far: forward by copying
    /// glyphs to the output, backward by moving output glyphs back to the input (a nested lookup applies at an earlier position of a
    /// matched context). Without an output sequence, sets <see cref="Index"/>.
    /// </summary>
    /// <param name="position">The new number of glyphs before the cursor, at most <see cref="BacktrackLength"/> plus <see cref="LookaheadLength"/>.</param>
    /// <returns><see langword="false"/> when the position is out of range; nothing moves.</returns>
    public bool MoveTo(int position)
    {
        if (position < 0 || position > BacktrackLength + LookaheadLength)
        {
            return false;
        }

        if (!_haveOutput)
        {
            _index = position;
            return true;
        }

        if (position > _outputLength)
        {
            int count = position - _outputLength;
            EnsureOutputCapacity(position);
            Array.Copy(_info, _index, _output, _outputLength, count);
            _index += count;
            _outputLength += count;
        }
        else if (position < _outputLength)
        {
            int count = _outputLength - position;
            if (_index < count)
            {
                ShiftInputForward(count - _index);
            }

            _index -= count;
            _outputLength -= count;
            Array.Copy(_output, _outputLength, _info, _index, count);
        }

        return true;
    }

    /// <summary>Appends a character, with glyph 0 and a zero position.</summary>
    /// <param name="codePoint">The character.</param>
    /// <param name="cluster">The UTF-16 index of its cluster in the context text.</param>
    /// <returns><see langword="false"/>, and nothing appended, when the buffer holds <see cref="MaxLength"/> glyphs already.</returns>
    public bool TryAdd(int codePoint, int cluster)
    {
        if (_count >= MaxLength)
        {
            return false;
        }

        if (_count == _info.Length)
        {
            int capacity = (int)Math.Min(MaxLength, (long)_info.Length * 2);
            Array.Resize(ref _info, capacity);
            Array.Resize(ref _positions, capacity);
        }

        _info[_count] = new GlyphInfo { CodePoint = codePoint, Cluster = cluster };
        _positions[_count] = default;
        _count++;
        return true;
    }

    /// <summary>
    /// Removes glyphs and their positions, keeping the order of the others; only outside a substitution pass. The caller gives the
    /// characters of a removed glyph to a glyph that stays (by its cluster) first.
    /// </summary>
    /// <param name="removed">One entry per glyph: <see langword="true"/> to remove it.</param>
    /// <exception cref="InvalidOperationException">A substitution pass is writing its output.</exception>
    /// <exception cref="ArgumentException"><paramref name="removed"/> does not have one entry per glyph.</exception>
    public void RemoveGlyphs(ReadOnlySpan<bool> removed)
    {
        if (_haveOutput)
        {
            throw new InvalidOperationException("Glyphs cannot be removed during a substitution pass.");
        }

        if (removed.Length != _count)
        {
            throw new ArgumentException("There must be one entry per glyph.", nameof(removed));
        }

        int written = 0;
        for (int read = 0; read < _count; read++)
        {
            if (removed[read])
            {
                continue;
            }

            _info[written] = _info[read];
            _positions[written] = _positions[read];
            written++;
        }

        _count = written;
        _index = 0;
    }

    /// <summary>
    /// Gives the glyphs <paramref name="start"/> to <paramref name="end"/> (exclusive) one cluster, the smallest of their clusters, and
    /// extends the merge to the neighbouring glyphs that shared a cluster with the first or the last of them, so that no cluster is split.
    /// A stage calls this when it joins or reorders glyphs of several clusters (a ligature, a reordered syllable). During a substitution
    /// pass the indexes are those of the input from the cursor on, and the merge extends into the output written before the cursor.
    /// </summary>
    /// <param name="start">The first glyph.</param>
    /// <param name="end">The glyph after the last.</param>
    public void MergeClusters(int start, int end)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(end, _count);
        if (end - start < 2)
        {
            return;
        }

        Span<GlyphInfo> info = Info;
        int smallest = int.MaxValue;
        for (int i = start; i < end; i++)
        {
            smallest = Math.Min(smallest, info[i].Cluster);
        }

        int lowest = _haveOutput ? Math.Min(_index, start) : 0;
        while (start > lowest && info[start - 1].Cluster == info[start].Cluster)
        {
            start--;
        }

        while (end < info.Length && info[end].Cluster == info[end - 1].Cluster)
        {
            end++;
        }

        if (_haveOutput && start == _index && info[start].Cluster != smallest)
        {
            int joined = info[start].Cluster;
            for (int i = _outputLength; i > 0 && _output[i - 1].Cluster == joined; i--)
            {
                _output[i - 1].Cluster = smallest;
            }
        }

        for (int i = start; i < end; i++)
        {
            info[i].Cluster = smallest;
        }
    }

    /// <summary>
    /// Makes the clusters non-decreasing in logical order (FR-LYT-149): every run of glyphs whose clusters cross, so that a glyph comes
    /// before a glyph of an earlier cluster, becomes one cluster with the smallest value of the run. The work is linear in the number
    /// of glyphs.
    /// </summary>
    /// <remarks>
    /// A boundary between glyphs <c>i - 1</c> and <c>i</c> survives when every glyph before it has a smaller cluster than every glyph
    /// after it; the glyphs between two surviving boundaries are merged. Clusters that already grow are left unchanged.
    /// </remarks>
    public void MakeClustersMonotonic()
    {
        Span<GlyphInfo> info = Info;
        if (info.Length < 2)
        {
            return;
        }

        int[] rented = ArrayPool<int>.Shared.Rent(info.Length);
        try
        {
            Span<int> suffixMinimum = rented.AsSpan(0, info.Length);
            int minimum = int.MaxValue;
            for (int i = info.Length - 1; i >= 0; i--)
            {
                minimum = Math.Min(minimum, info[i].Cluster);
                suffixMinimum[i] = minimum;
            }

            int segmentStart = 0;
            int prefixMaximum = info[0].Cluster;
            for (int i = 1; i <= info.Length; i++)
            {
                if (i < info.Length && prefixMaximum >= suffixMinimum[i])
                {
                    prefixMaximum = Math.Max(prefixMaximum, info[i].Cluster);
                    continue;
                }

                // The glyphs segmentStart to i - 1 form one segment; its smallest cluster is the suffix minimum at its start.
                int value = suffixMinimum[segmentStart];
                for (int k = segmentStart; k < i; k++)
                {
                    info[k].Cluster = value;
                }

                if (i < info.Length)
                {
                    segmentStart = i;
                    prefixMaximum = Math.Max(prefixMaximum, info[i].Cluster);
                }
            }
        }
        finally
        {
            ArrayPool<int>.Shared.Return(rented);
        }
    }

    /// <summary>Makes the result: the glyphs in visual order (reversed for a right-to-left item), with their clusters, positions and flags.</summary>
    /// <param name="face">The face the glyph IDs belong to.</param>
    /// <returns>The shaped text.</returns>
    public ShapedText ToShapedText(FontFace face)
    {
        int count = _count;
        ushort[] glyphIds = new ushort[count];
        int[] clusters = new int[count];
        var positions = new GlyphPosition[count];
        var flags = new GlyphFlags[count];
        bool reverse = Direction == TextDirection.RightToLeft;
        for (int i = 0; i < count; i++)
        {
            int target = reverse ? count - 1 - i : i;
            ref readonly GlyphInfo info = ref _info[i];
            glyphIds[target] = info.GlyphId;
            clusters[target] = info.Cluster;
            positions[target] = _positions[i];
            flags[target] = ToFlags(info.Properties);
        }

        return new ShapedText(face, TextStart, TextLength, Direction, IsVertical, glyphIds, clusters, positions, flags);
    }

    private static GlyphFlags ToFlags(GlyphProperties properties)
    {
        GlyphFlags flags = GlyphFlags.None;
        if ((properties & GlyphProperties.Mark) != 0)
        {
            flags |= GlyphFlags.Mark;
        }

        if ((properties & GlyphProperties.Ligature) != 0)
        {
            flags |= GlyphFlags.Ligature;
        }

        if ((properties & GlyphProperties.UnsafeToBreak) != 0)
        {
            flags |= GlyphFlags.UnsafeToBreak;
        }

        if ((properties & GlyphProperties.UnsafeToConcat) != 0)
        {
            flags |= GlyphFlags.UnsafeToConcat;
        }

        return flags;
    }

    private void EnsureOutputCapacity(int length)
    {
        if (_output.Length < length)
        {
            Array.Resize(ref _output, (int)Math.Min(Array.MaxLength, Math.Max(length, _output.Length * 2L)));
        }
    }

    /// <summary>Moves the input from the cursor on forward by <paramref name="count"/> glyphs, making room before the cursor.</summary>
    private void ShiftInputForward(int count)
    {
        if (_info.Length < _count + count)
        {
            Array.Resize(ref _info, (int)Math.Min(Array.MaxLength, Math.Max(_count + (long)count, _info.Length * 2L)));
        }

        Array.Copy(_info, _index, _info, _index + count, _count - _index);
        _count += count;
        _index += count;
    }
}

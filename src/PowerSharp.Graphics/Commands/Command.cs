// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Runtime.InteropServices;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Graphics.Commands;

/// <summary>
/// One display-list command: an <see cref="Commands.Opcode"/> and up to three operands that are resource IDs, small
/// enumerations or indices into the payload side tables of <see cref="CommandPayloads{TLayer}"/> (IR-DLS-004).
/// </summary>
/// <remarks>
/// <para>
/// The struct is unmanaged and 16 bytes: the opcode byte, a flags byte, two bytes of padding and three 32-bit operands.
/// It holds no object references, so a command array is a single block of memory that the garbage collector never scans,
/// four commands share a 64-byte cache line, and enumerating a <see cref="ReadOnlySpan{T}"/> of commands allocates nothing.
/// Fields that fit (path, paint, stroke, glyph-run, tag, link and sub-list IDs, fill rule, antialiasing, artifact kind) are
/// stored in the command itself; fields that do not (matrices, layer parameters, image and glyph-run draw parameters,
/// element refs) live in the side tables and the command stores their index.
/// </para>
/// <para>
/// The fields are read through the typed views (<see cref="AsFillPath"/>, <see cref="AsDrawImage{TLayer}"/>, ...); each
/// throws <see cref="InvalidOperationException"/> when the command has another opcode. Commands are created by the display
/// list builder. Equality compares the opcode and all operands, so two commands are equal exactly when they draw the same
/// thing from the same tables.
/// </para>
/// <para>Operand layout per opcode (flags, operand 0, operand 1, operand 2):</para>
/// <list type="table">
/// <listheader><term>Opcode</term><description>Operands</description></listheader>
/// <item><term><see cref="Opcode.PushTransform"/></term><description>—, matrix index, —, —</description></item>
/// <item><term><see cref="Opcode.PushClip"/></term><description>fill rule and antialias bit, path ID, —, —</description></item>
/// <item><term><see cref="Opcode.PushClipGlyphs"/></term><description>—, glyph-run ID, —, —</description></item>
/// <item><term><see cref="Opcode.PushLayer"/></term><description>—, layer index, —, —</description></item>
/// <item><term><see cref="Opcode.FillPath"/></term><description>fill rule, path ID, paint ID, —</description></item>
/// <item><term><see cref="Opcode.StrokePath"/></term><description>—, path ID, stroke ID, paint ID</description></item>
/// <item><term><see cref="Opcode.DrawImage"/></term><description>—, image ID, image-draw index, —</description></item>
/// <item><term><see cref="Opcode.DrawGlyphRun"/></term><description>—, glyph-run ID, glyph-run-draw index, —</description></item>
/// <item><term><see cref="Opcode.DrawList"/></term><description>—, sub-list ID, matrix index, —</description></item>
/// <item><term><see cref="Opcode.BeginTag"/></term><description>—, tag ID, —, —</description></item>
/// <item><term><see cref="Opcode.BeginArtifact"/></term><description>artifact kind, —, —, —</description></item>
/// <item><term><see cref="Opcode.Link"/></term><description>—, region path ID, link ID, —</description></item>
/// <item><term><see cref="Opcode.BeginElement"/></term><description>—, element-ref index, —, —</description></item>
/// </list>
/// <para>Pop and end opcodes have no operands; unused operands are zero.</para>
/// </remarks>
[StructLayout(LayoutKind.Sequential)]
public readonly struct Command : IEquatable<Command>
{
    /// <summary>The flag bits of <see cref="Opcode.FillPath"/> and <see cref="Opcode.PushClip"/> that hold the fill rule.</summary>
    internal const byte FillRuleMask = 0x0F;

    /// <summary>The flag bit of <see cref="Opcode.PushClip"/> that is set when the clip is antialiased.</summary>
    internal const byte AntialiasFlag = 0x10;

    /// <summary>The highest defined opcode; readers reject larger values.</summary>
    internal const Opcode MaxOpcode = Opcode.EndElement;

    private readonly Opcode _opcode;
    private readonly byte _flags;
    private readonly int _operand0;
    private readonly int _operand1;
    private readonly int _operand2;

    private Command(Opcode opcode, byte flags, int operand0, int operand1, int operand2)
    {
        _opcode = opcode;
        _flags = flags;
        _operand0 = operand0;
        _operand1 = operand1;
        _operand2 = operand2;
    }

    /// <summary>Gets the kind of the command; <see cref="Opcode.None"/> for <c>default(Command)</c>.</summary>
    public Opcode Opcode => _opcode;

    /// <summary>Gets the opcode-specific flag bits (fill rule, antialiasing, artifact kind).</summary>
    internal byte Flags => _flags;

    /// <summary>Gets the first operand.</summary>
    internal int Operand0 => _operand0;

    /// <summary>Gets the second operand.</summary>
    internal int Operand1 => _operand1;

    /// <summary>Gets the third operand.</summary>
    internal int Operand2 => _operand2;

    /// <summary>Tells whether two commands have the same opcode and operands.</summary>
    /// <param name="left">The first command.</param>
    /// <param name="right">The second command.</param>
    /// <returns><see langword="true"/> when the commands are equal.</returns>
    public static bool operator ==(Command left, Command right)
    {
        return left.Equals(right);
    }

    /// <summary>Tells whether two commands differ in their opcode or an operand.</summary>
    /// <param name="left">The first command.</param>
    /// <param name="right">The second command.</param>
    /// <returns><see langword="true"/> when the commands are not equal.</returns>
    public static bool operator !=(Command left, Command right)
    {
        return !left.Equals(right);
    }

    /// <summary>Tells whether the command has the same opcode and operands as another.</summary>
    /// <param name="other">The command to compare with.</param>
    /// <returns><see langword="true"/> when the commands are equal.</returns>
    public bool Equals(Command other)
    {
        return _opcode == other._opcode
            && _flags == other._flags
            && _operand0 == other._operand0
            && _operand1 == other._operand1
            && _operand2 == other._operand2;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is Command other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(_opcode, _flags, _operand0, _operand1, _operand2);
    }

    /// <summary>Formats the opcode and the raw operands with the invariant culture, for debugging.</summary>
    /// <returns>For example <c>FillPath(flags 0, 3, 1, 0)</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{_opcode}(flags {_flags}, {_operand0}, {_operand1}, {_operand2})");
    }

    /// <summary>Reads the fields of a <see cref="Opcode.PushClip"/> command.</summary>
    /// <returns>The clip path, its fill rule and whether the clip edge is antialiased.</returns>
    /// <exception cref="InvalidOperationException">The command is not <see cref="Opcode.PushClip"/>.</exception>
    public PushClipView AsPushClip()
    {
        Expect(Opcode.PushClip);
        return new PushClipView(new PathId(_operand0), (FillRule)(_flags & FillRuleMask), (_flags & AntialiasFlag) != 0);
    }

    /// <summary>Reads the fields of a <see cref="Opcode.PushClipGlyphs"/> command.</summary>
    /// <returns>The glyph run whose outlines clip.</returns>
    /// <exception cref="InvalidOperationException">The command is not <see cref="Opcode.PushClipGlyphs"/>.</exception>
    public PushClipGlyphsView AsPushClipGlyphs()
    {
        Expect(Opcode.PushClipGlyphs);
        return new PushClipGlyphsView(new GlyphRunId(_operand0));
    }

    /// <summary>Reads the fields of a <see cref="Opcode.FillPath"/> command.</summary>
    /// <returns>The path, the paint and the fill rule.</returns>
    /// <exception cref="InvalidOperationException">The command is not <see cref="Opcode.FillPath"/>.</exception>
    public FillPathView AsFillPath()
    {
        Expect(Opcode.FillPath);
        return new FillPathView(new PathId(_operand0), new PaintId(_operand1), (FillRule)(_flags & FillRuleMask));
    }

    /// <summary>Reads the fields of a <see cref="Opcode.StrokePath"/> command.</summary>
    /// <returns>The path, the stroke style and the paint.</returns>
    /// <exception cref="InvalidOperationException">The command is not <see cref="Opcode.StrokePath"/>.</exception>
    public StrokePathView AsStrokePath()
    {
        Expect(Opcode.StrokePath);
        return new StrokePathView(new PathId(_operand0), new StrokeId(_operand1), new PaintId(_operand2));
    }

    /// <summary>Reads the fields of a <see cref="Opcode.BeginTag"/> command.</summary>
    /// <returns>The structure tag that opens.</returns>
    /// <exception cref="InvalidOperationException">The command is not <see cref="Opcode.BeginTag"/>.</exception>
    public BeginTagView AsBeginTag()
    {
        Expect(Opcode.BeginTag);
        return new BeginTagView(new TagId(_operand0));
    }

    /// <summary>Reads the fields of a <see cref="Opcode.BeginArtifact"/> command.</summary>
    /// <returns>The kind of the artifact that opens.</returns>
    /// <exception cref="InvalidOperationException">The command is not <see cref="Opcode.BeginArtifact"/>.</exception>
    public BeginArtifactView AsBeginArtifact()
    {
        Expect(Opcode.BeginArtifact);
        return new BeginArtifactView((ArtifactKind)_flags);
    }

    /// <summary>Reads the fields of a <see cref="Opcode.Link"/> command.</summary>
    /// <returns>The clickable region and the link target.</returns>
    /// <exception cref="InvalidOperationException">The command is not <see cref="Opcode.Link"/>.</exception>
    public LinkView AsLink()
    {
        Expect(Opcode.Link);
        return new LinkView(new PathId(_operand0), new LinkId(_operand1));
    }

    /// <summary>Reads the fields of a <see cref="Opcode.PushTransform"/> command from the side tables of its display list.</summary>
    /// <typeparam name="TLayer">The layer parameter type of the side tables.</typeparam>
    /// <param name="payloads">The side tables of the display list that holds the command.</param>
    /// <returns>The matrix that pre-multiplies the current transform.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="payloads"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The command's matrix index is outside <paramref name="payloads"/>, so it belongs to another display list.</exception>
    /// <exception cref="InvalidOperationException">The command is not <see cref="Opcode.PushTransform"/>.</exception>
    public PushTransformView AsPushTransform<TLayer>(CommandPayloads<TLayer> payloads)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        Expect(Opcode.PushTransform);
        return new PushTransformView(payloads.GetMatrix(_operand0));
    }

    /// <summary>Reads the fields of a <see cref="Opcode.PushLayer"/> command from the side tables of its display list.</summary>
    /// <typeparam name="TLayer">The layer parameter type of the side tables.</typeparam>
    /// <param name="payloads">The side tables of the display list that holds the command.</param>
    /// <returns>The parameters of the layer that opens.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="payloads"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The command's layer index is outside <paramref name="payloads"/>, so it belongs to another display list.</exception>
    /// <exception cref="InvalidOperationException">The command is not <see cref="Opcode.PushLayer"/>.</exception>
    public PushLayerView<TLayer> AsPushLayer<TLayer>(CommandPayloads<TLayer> payloads)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        Expect(Opcode.PushLayer);
        return new PushLayerView<TLayer>(payloads.GetLayer(_operand0));
    }

    /// <summary>Reads the fields of a <see cref="Opcode.DrawImage"/> command from the side tables of its display list.</summary>
    /// <typeparam name="TLayer">The layer parameter type of the side tables.</typeparam>
    /// <param name="payloads">The side tables of the display list that holds the command.</param>
    /// <returns>The image, the unit-square-to-destination matrix, the source rectangle, the interpolation and the opacity.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="payloads"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The command's image-draw index is outside <paramref name="payloads"/>, so it belongs to another display list.</exception>
    /// <exception cref="InvalidOperationException">The command is not <see cref="Opcode.DrawImage"/>.</exception>
    public DrawImageView AsDrawImage<TLayer>(CommandPayloads<TLayer> payloads)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        Expect(Opcode.DrawImage);
        ref readonly ImageDrawPayload draw = ref payloads.GetImageDraw(_operand1);
        return new DrawImageView(new ImageId(_operand0), draw.Transform, draw.SourceRect, draw.Interpolation, draw.Opacity);
    }

    /// <summary>Reads the fields of a <see cref="Opcode.DrawGlyphRun"/> command from the side tables of its display list.</summary>
    /// <typeparam name="TLayer">The layer parameter type of the side tables.</typeparam>
    /// <param name="payloads">The side tables of the display list that holds the command.</param>
    /// <returns>The glyph run, its fill paint if any, and its stroke style and stroke paint if any.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="payloads"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The command's glyph-run-draw index is outside <paramref name="payloads"/>, so it belongs to another display list.</exception>
    /// <exception cref="InvalidOperationException">The command is not <see cref="Opcode.DrawGlyphRun"/>.</exception>
    public DrawGlyphRunView AsDrawGlyphRun<TLayer>(CommandPayloads<TLayer> payloads)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        Expect(Opcode.DrawGlyphRun);
        ref readonly GlyphRunDrawPayload draw = ref payloads.GetGlyphRunDraw(_operand1);
        return new DrawGlyphRunView(
            new GlyphRunId(_operand0),
            draw.FillPaint < 0 ? null : new PaintId(draw.FillPaint),
            draw.Stroke < 0 ? null : new StrokeId(draw.Stroke),
            draw.Stroke < 0 ? null : new PaintId(draw.StrokePaint));
    }

    /// <summary>Reads the fields of a <see cref="Opcode.DrawList"/> command from the side tables of its display list.</summary>
    /// <typeparam name="TLayer">The layer parameter type of the side tables.</typeparam>
    /// <param name="payloads">The side tables of the display list that holds the command.</param>
    /// <returns>The sub-list and the matrix it is drawn under.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="payloads"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The command's matrix index is outside <paramref name="payloads"/>, so it belongs to another display list.</exception>
    /// <exception cref="InvalidOperationException">The command is not <see cref="Opcode.DrawList"/>.</exception>
    public DrawListView AsDrawList<TLayer>(CommandPayloads<TLayer> payloads)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        Expect(Opcode.DrawList);
        return new DrawListView(new SubListId(_operand0), payloads.GetMatrix(_operand1));
    }

    /// <summary>Reads the fields of a <see cref="Opcode.BeginElement"/> command from the side tables of its display list.</summary>
    /// <typeparam name="TLayer">The layer parameter type of the side tables.</typeparam>
    /// <param name="payloads">The side tables of the display list that holds the command.</param>
    /// <returns>The canonical element ref of the annotation that opens.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="payloads"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The command's element-ref index is outside <paramref name="payloads"/>, so it belongs to another display list.</exception>
    /// <exception cref="InvalidOperationException">The command is not <see cref="Opcode.BeginElement"/>.</exception>
    public BeginElementView AsBeginElement<TLayer>(CommandPayloads<TLayer> payloads)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        Expect(Opcode.BeginElement);
        return new BeginElementView(payloads.GetElementRef(_operand0));
    }

    // Factories for commands whose fields fit in the command. Commands with side-table fields are created by
    // CommandPayloadWriter, which appends the payload and passes its index.

    /// <summary>Creates a <see cref="Opcode.PopTransform"/> command.</summary>
    internal static Command PopTransform()
    {
        return new Command(Opcode.PopTransform, 0, 0, 0, 0);
    }

    /// <summary>Creates a <see cref="Opcode.PushClip"/> command.</summary>
    internal static Command PushClip(PathId path, FillRule fillRule, bool antialias)
    {
        int index = CheckIndex(path.Index, nameof(path));
        byte flags = (byte)(CheckFillRule(fillRule) | (antialias ? AntialiasFlag : 0));
        return new Command(Opcode.PushClip, flags, index, 0, 0);
    }

    /// <summary>Creates a <see cref="Opcode.PushClipGlyphs"/> command.</summary>
    internal static Command PushClipGlyphs(GlyphRunId glyphRun)
    {
        return new Command(Opcode.PushClipGlyphs, 0, CheckIndex(glyphRun.Index, nameof(glyphRun)), 0, 0);
    }

    /// <summary>Creates a <see cref="Opcode.PopClip"/> command.</summary>
    internal static Command PopClip()
    {
        return new Command(Opcode.PopClip, 0, 0, 0, 0);
    }

    /// <summary>Creates a <see cref="Opcode.PopLayer"/> command.</summary>
    internal static Command PopLayer()
    {
        return new Command(Opcode.PopLayer, 0, 0, 0, 0);
    }

    /// <summary>Creates a <see cref="Opcode.FillPath"/> command.</summary>
    internal static Command FillPath(PathId path, PaintId paint, FillRule fillRule)
    {
        return new Command(
            Opcode.FillPath,
            CheckFillRule(fillRule),
            CheckIndex(path.Index, nameof(path)),
            CheckIndex(paint.Index, nameof(paint)),
            0);
    }

    /// <summary>Creates a <see cref="Opcode.StrokePath"/> command.</summary>
    internal static Command StrokePath(PathId path, StrokeId stroke, PaintId paint)
    {
        return new Command(
            Opcode.StrokePath,
            0,
            CheckIndex(path.Index, nameof(path)),
            CheckIndex(stroke.Index, nameof(stroke)),
            CheckIndex(paint.Index, nameof(paint)));
    }

    /// <summary>Creates a <see cref="Opcode.BeginTag"/> command.</summary>
    internal static Command BeginTag(TagId tag)
    {
        return new Command(Opcode.BeginTag, 0, CheckIndex(tag.Index, nameof(tag)), 0, 0);
    }

    /// <summary>Creates an <see cref="Opcode.EndTag"/> command.</summary>
    internal static Command EndTag()
    {
        return new Command(Opcode.EndTag, 0, 0, 0, 0);
    }

    /// <summary>Creates a <see cref="Opcode.BeginArtifact"/> command.</summary>
    internal static Command BeginArtifact(ArtifactKind kind)
    {
        if (kind is not (ArtifactKind.Background or ArtifactKind.Pagination or ArtifactKind.Layout))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The artifact kind is not defined.");
        }

        return new Command(Opcode.BeginArtifact, (byte)kind, 0, 0, 0);
    }

    /// <summary>Creates an <see cref="Opcode.EndArtifact"/> command.</summary>
    internal static Command EndArtifact()
    {
        return new Command(Opcode.EndArtifact, 0, 0, 0, 0);
    }

    /// <summary>Creates a <see cref="Opcode.Link"/> command.</summary>
    internal static Command Link(PathId region, LinkId target)
    {
        return new Command(Opcode.Link, 0, CheckIndex(region.Index, nameof(region)), CheckIndex(target.Index, nameof(target)), 0);
    }

    /// <summary>Creates an <see cref="Opcode.EndElement"/> command.</summary>
    internal static Command EndElement()
    {
        return new Command(Opcode.EndElement, 0, 0, 0, 0);
    }

    // Factories used by CommandPayloadWriter once the payload has been appended to its side table.

    /// <summary>Creates a <see cref="Opcode.PushTransform"/> command referring to matrix <paramref name="matrixIndex"/>.</summary>
    internal static Command PushTransform(int matrixIndex)
    {
        return new Command(Opcode.PushTransform, 0, CheckIndex(matrixIndex, nameof(matrixIndex)), 0, 0);
    }

    /// <summary>Creates a <see cref="Opcode.PushLayer"/> command referring to layer <paramref name="layerIndex"/>.</summary>
    internal static Command PushLayer(int layerIndex)
    {
        return new Command(Opcode.PushLayer, 0, CheckIndex(layerIndex, nameof(layerIndex)), 0, 0);
    }

    /// <summary>Creates a <see cref="Opcode.DrawImage"/> command referring to image draw <paramref name="imageDrawIndex"/>.</summary>
    internal static Command DrawImage(ImageId image, int imageDrawIndex)
    {
        return new Command(Opcode.DrawImage, 0, CheckIndex(image.Index, nameof(image)), CheckIndex(imageDrawIndex, nameof(imageDrawIndex)), 0);
    }

    /// <summary>Creates a <see cref="Opcode.DrawGlyphRun"/> command referring to glyph-run draw <paramref name="glyphRunDrawIndex"/>.</summary>
    internal static Command DrawGlyphRun(GlyphRunId glyphRun, int glyphRunDrawIndex)
    {
        return new Command(
            Opcode.DrawGlyphRun,
            0,
            CheckIndex(glyphRun.Index, nameof(glyphRun)),
            CheckIndex(glyphRunDrawIndex, nameof(glyphRunDrawIndex)),
            0);
    }

    /// <summary>Creates a <see cref="Opcode.DrawList"/> command referring to matrix <paramref name="matrixIndex"/>.</summary>
    internal static Command DrawList(SubListId subList, int matrixIndex)
    {
        return new Command(Opcode.DrawList, 0, CheckIndex(subList.Index, nameof(subList)), CheckIndex(matrixIndex, nameof(matrixIndex)), 0);
    }

    /// <summary>Creates a <see cref="Opcode.BeginElement"/> command referring to element ref <paramref name="elementRefIndex"/>.</summary>
    internal static Command BeginElement(int elementRefIndex)
    {
        return new Command(Opcode.BeginElement, 0, CheckIndex(elementRefIndex, nameof(elementRefIndex)), 0, 0);
    }

    private static int CheckIndex(int index, string paramName)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index, paramName);
        return index;
    }

    private static byte CheckFillRule(FillRule fillRule)
    {
        if (fillRule is not (FillRule.NonZero or FillRule.EvenOdd))
        {
            throw new ArgumentOutOfRangeException(nameof(fillRule), fillRule, "The fill rule is not defined.");
        }

        return (byte)fillRule;
    }

    private void Expect(Opcode expected)
    {
        if (_opcode != expected)
        {
            throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"The command is {_opcode}, not {expected}; read it with the view of its own opcode."));
        }
    }
}

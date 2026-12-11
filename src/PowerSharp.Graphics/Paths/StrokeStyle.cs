// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// How a path is stroked: width, caps, joins, miter limit and dashes (spec 03 section 4.4, FR-DLS-026, FR-DLS-027).
/// Immutable; every value is validated when the style is created (FR-DLS-013).
/// </summary>
/// <remarks>
/// <para>
/// Lengths are in the user space of the <c>StrokePath</c> command that uses the style (page points under the identity
/// transform). A width of 0 is a hairline, drawn one device pixel wide by every backend and never turned into an outline
/// (FR-DLS-028). The dash array holds absolute lengths that alternate between dash and gap, starting with a dash; scene
/// construction resolves DrawingML dashes relative to the line width before it creates a style (spec 03 section 4.4).
/// </para>
/// <para>
/// Equality is structural and exact: lengths are compared by their bit patterns, as resource interning does (FR-DLS-011).
/// </para>
/// </remarks>
[SuppressMessage(
    "PowerSharp.Api",
    "PSR003",
    Justification = "Display-list lengths are float points in the user space of the drawing command (spec 03 section 3, IR-DLS-008); Length is the model unit type, not the drawing contract's.")]
public sealed class StrokeStyle : IEquatable<StrokeStyle>
{
    /// <summary>The default miter limit, 10, as in spec 03 section 4.4.</summary>
    public const float DefaultMiterLimit = 10f;

    private readonly float[] _dashArray;

    /// <summary>Creates a stroke style and validates every value (FR-DLS-013).</summary>
    /// <param name="width">The stroke width in user-space points; 0 means a hairline.</param>
    /// <param name="cap">The cap at open subpath ends (and at dash ends when <paramref name="capsOnDashes"/> is true).</param>
    /// <param name="join">The join between segments.</param>
    /// <param name="miterLimit">The largest ratio of miter length to stroke width drawn as a miter; at least 1.</param>
    /// <param name="dashArray">Alternating dash and gap lengths in user-space points: an even number of positive entries, or empty for a solid stroke. The style keeps a copy.</param>
    /// <param name="dashOffset">The distance into the dash pattern at which each subpath starts; may be negative.</param>
    /// <param name="capsOnDashes"><see langword="true"/> to cap both ends of every dash (PowerPoint, SVG and PDF behaviour); <see langword="false"/> to cap only the ends of each subpath.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cap"/> or <paramref name="join"/> is not a defined value.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="width"/> is negative or not finite, <paramref name="miterLimit"/> is less than 1 or not finite,
    /// <paramref name="dashOffset"/> is not finite, or <paramref name="dashArray"/> has an odd number of entries, an entry
    /// that is not positive and finite, or a total length that is not finite. The message names the field, for example
    /// <c>DashArray[3]</c>.
    /// </exception>
    public StrokeStyle(
        float width,
        StrokeCap cap = StrokeCap.Flat,
        StrokeJoin join = StrokeJoin.Miter,
        float miterLimit = DefaultMiterLimit,
        ReadOnlySpan<float> dashArray = default,
        float dashOffset = 0f,
        bool capsOnDashes = true)
    {
        if (!float.IsFinite(width) || width < 0f)
        {
            throw new ArgumentException(Invalid("Width", width, "a finite value of at least 0"), nameof(width));
        }

        if ((uint)cap > (uint)StrokeCap.Round)
        {
            throw new ArgumentOutOfRangeException(nameof(cap), cap, "Cap is not a defined StrokeCap value (FR-DLS-013).");
        }

        if ((uint)join > (uint)StrokeJoin.Bevel)
        {
            throw new ArgumentOutOfRangeException(nameof(join), join, "Join is not a defined StrokeJoin value (FR-DLS-013).");
        }

        if (!float.IsFinite(miterLimit) || miterLimit < 1f)
        {
            throw new ArgumentException(Invalid("MiterLimit", miterLimit, "a finite value of at least 1"), nameof(miterLimit));
        }

        if (!float.IsFinite(dashOffset))
        {
            throw new ArgumentException(Invalid("DashOffset", dashOffset, "a finite value"), nameof(dashOffset));
        }

        if (dashArray.Length % 2 != 0)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"DashArray has {dashArray.Length} entries; a dash array must have an even number of entries (FR-DLS-013)."),
                nameof(dashArray));
        }

        float patternLength = 0f;
        for (int i = 0; i < dashArray.Length; i++)
        {
            float entry = dashArray[i];
            if (!float.IsFinite(entry) || entry <= 0f)
            {
                throw new ArgumentException(Invalid($"DashArray[{i.ToString(CultureInfo.InvariantCulture)}]", entry, "a finite value greater than 0"), nameof(dashArray));
            }

            patternLength += entry;
        }

        if (!float.IsFinite(patternLength))
        {
            throw new ArgumentException("The sum of DashArray is not finite; the dash pattern length must be finite (FR-DLS-013).", nameof(dashArray));
        }

        Width = width;
        Cap = cap;
        Join = join;
        MiterLimit = miterLimit;
        _dashArray = dashArray.ToArray();
        DashOffset = dashOffset;
        CapsOnDashes = capsOnDashes;
        DashPatternLength = patternLength;
    }

    /// <summary>Gets the solid hairline style: width 0, flat caps, miter joins, the default miter limit and no dashes.</summary>
    public static StrokeStyle Hairline { get; } = new StrokeStyle(0f);

    /// <summary>Gets the stroke width in user-space points; 0 means a hairline (<see cref="IsHairline"/>).</summary>
    public float Width { get; }

    /// <summary>Gets the cap at open subpath ends, and at dash ends when <see cref="CapsOnDashes"/> is true.</summary>
    public StrokeCap Cap { get; }

    /// <summary>Gets the join between segments.</summary>
    public StrokeJoin Join { get; }

    /// <summary>Gets the miter limit, a ratio of at least 1; a miter join whose 1 / sin(θ / 2) exceeds it is drawn as a bevel.</summary>
    public float MiterLimit { get; }

    /// <summary>Gets the alternating dash and gap lengths in user-space points, starting with a dash; empty for a solid stroke.</summary>
    public ReadOnlySpan<float> DashArray => _dashArray;

    /// <summary>Gets the distance into the dash pattern at which each subpath starts; negative values are allowed and are taken modulo <see cref="DashPatternLength"/> by the dasher.</summary>
    public float DashOffset { get; }

    /// <summary>Gets a value that tells whether every dash gets caps at both ends (<see langword="true"/>) or only the ends of each subpath.</summary>
    public bool CapsOnDashes { get; }

    /// <summary>Gets the sum of <see cref="DashArray"/>, added in order in single precision; 0 for a solid stroke.</summary>
    public float DashPatternLength { get; }

    /// <summary>Gets a value that tells whether the style is a hairline (<see cref="Width"/> is 0).</summary>
    public bool IsHairline => Width == 0f;

    /// <summary>Gets a value that tells whether the style has a dash pattern.</summary>
    public bool IsDashed => _dashArray.Length != 0;

    /// <summary>Tells whether two StrokeStyle instances are structurally equal; see <see cref="Equals(StrokeStyle)"/>.</summary>
    /// <param name="left">The first strokestyle, or <see langword="null"/>.</param>
    /// <param name="right">The second strokestyle, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both are <see langword="null"/> or both are structurally equal.</returns>
    public static bool operator ==(StrokeStyle? left, StrokeStyle? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Tells whether two StrokeStyle instances differ structurally; see <see cref="Equals(StrokeStyle)"/>.</summary>
    /// <param name="left">The first strokestyle, or <see langword="null"/>.</param>
    /// <param name="right">The second strokestyle, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when exactly one is <see langword="null"/> or they are not structurally equal.</returns>
    public static bool operator !=(StrokeStyle? left, StrokeStyle? right)
    {
        return !(left == right);
    }

    /// <summary>Tells whether another style has the same values, comparing lengths by their bit patterns.</summary>
    /// <param name="other">The style to compare with.</param>
    /// <returns><see langword="true"/> when the styles are structurally equal.</returns>
    public bool Equals(StrokeStyle? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return other is not null
            && SameBits(Width, other.Width)
            && Cap == other.Cap
            && Join == other.Join
            && SameBits(MiterLimit, other.MiterLimit)
            && SameBits(DashOffset, other.DashOffset)
            && CapsOnDashes == other.CapsOnDashes
            && MemoryMarshal.AsBytes(_dashArray.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(other._dashArray.AsSpan()));
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return Equals(obj as StrokeStyle);
    }

    /// <summary>Returns a hash code consistent with <see cref="Equals(StrokeStyle)"/>.</summary>
    /// <returns>The hash code; like every <see cref="HashCode"/> value it differs between processes.</returns>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(BitConverter.SingleToInt32Bits(Width));
        hash.Add(Cap);
        hash.Add(Join);
        hash.Add(BitConverter.SingleToInt32Bits(MiterLimit));
        hash.Add(BitConverter.SingleToInt32Bits(DashOffset));
        hash.Add(CapsOnDashes);
        hash.AddBytes(MemoryMarshal.AsBytes(_dashArray.AsSpan()));
        return hash.ToHashCode();
    }

    /// <summary>Formats the style with the invariant culture, for diagnostics.</summary>
    /// <returns>Text such as <c>StrokeStyle { Width = 2, Cap = Round, Join = Miter, MiterLimit = 10, DashArray = [6, 2], DashOffset = 0, CapsOnDashes = True }</c>.</returns>
    public override string ToString()
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"StrokeStyle {{ Width = {Width}, Cap = {Cap}, Join = {Join}, MiterLimit = {MiterLimit}, DashArray = [");
        for (int i = 0; i < _dashArray.Length; i++)
        {
            if (i != 0)
            {
                text.Append(", ");
            }

            text.Append(_dashArray[i].ToString(CultureInfo.InvariantCulture));
        }

        text.Append(CultureInfo.InvariantCulture, $"], DashOffset = {DashOffset}, CapsOnDashes = {CapsOnDashes} }}");
        return text.ToString();
    }

    private static bool SameBits(float a, float b)
    {
        return BitConverter.SingleToInt32Bits(a) == BitConverter.SingleToInt32Bits(b);
    }

    private static string Invalid(string field, float value, string expected)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{field} is {value}; it must be {expected} (FR-DLS-013).");
    }
}

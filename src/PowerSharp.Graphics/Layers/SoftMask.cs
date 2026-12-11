// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Graphics.Layers;

/// <summary>
/// A soft mask of a layer (spec 03 section 4.5, FR-DLS-042): an alpha or luminosity mask rendered from a sub-list that
/// multiplies the layer's coverage, with a backdrop color (luminosity masks) and an optional transfer table.
/// </summary>
/// <remarks>
/// <para>
/// The mask is drawn from the sub-list <see cref="SubList"/> in the coordinate system of the layer. An alpha mask takes the
/// alpha of the result; a luminosity mask takes the luminance of the result composited on <see cref="BackdropColor"/>
/// (opaque black when none was given), times its alpha. The optional <see cref="TransferTable"/> maps each 8-bit mask value to
/// the 8-bit value that multiplies the layer, before the multiplication.
/// </para>
/// <para>
/// A mask is immutable: it keeps a private copy of the table it was created with. Two masks are equal when they have the same
/// kind, sub-list, backdrop color and table contents; a mask without a table is not equal to one with an identity table.
/// </para>
/// </remarks>
public sealed class SoftMask : IEquatable<SoftMask>
{
    /// <summary>The number of entries of a transfer table: one per 8-bit mask value.</summary>
    public const int TransferTableLength = 256;

    private readonly byte[]? _transferTable;

    private SoftMask(SoftMaskKind kind, SubListId subList, ColorF? backdropColor, byte[]? transferTable)
    {
        Kind = kind;
        SubList = subList;
        BackdropColor = backdropColor;
        _transferTable = transferTable;
    }

    /// <summary>Gets the channel of the rendered sub-list that the mask values come from.</summary>
    public SoftMaskKind Kind { get; }

    /// <summary>Gets the sub-list that is rendered to produce the mask.</summary>
    public SubListId SubList { get; }

    /// <summary>
    /// Gets the color the sub-list is composited on before its luminance is taken, or <see langword="null"/> for an alpha mask.
    /// A luminosity mask always has one; it is opaque black when the creator gave none.
    /// </summary>
    public ColorF? BackdropColor { get; }

    /// <summary>Gets a value that tells whether the mask has a transfer table.</summary>
    public bool HasTransferTable => _transferTable is not null;

    /// <summary>
    /// Gets the transfer table: entry <c>i</c> is the 8-bit mask value that replaces the value <c>i</c>. The span is empty
    /// when <see cref="HasTransferTable"/> is <see langword="false"/>, and has <see cref="TransferTableLength"/> entries otherwise.
    /// </summary>
    public ReadOnlySpan<byte> TransferTable => _transferTable;

    /// <summary>Creates a mask that takes the alpha of the sub-list.</summary>
    /// <param name="subList">The sub-list that is rendered to produce the mask.</param>
    /// <param name="transferTable">The 256 entries of the transfer table, or an empty span for none; the table is copied.</param>
    /// <returns>The mask.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="subList"/> has a negative index.</exception>
    /// <exception cref="ArgumentException"><paramref name="transferTable"/> is neither empty nor 256 entries long.</exception>
    public static SoftMask CreateAlpha(SubListId subList, ReadOnlySpan<byte> transferTable = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(subList.Index, nameof(subList));
        return new SoftMask(SoftMaskKind.Alpha, subList, null, CopyTable(transferTable));
    }

    /// <summary>Creates a mask that takes the luminance of the sub-list composited on an opaque black backdrop, without a transfer table.</summary>
    /// <param name="subList">The sub-list that is rendered to produce the mask.</param>
    /// <returns>The mask.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="subList"/> has a negative index.</exception>
    public static SoftMask CreateLuminosity(SubListId subList)
    {
        return CreateLuminosity(subList, new ColorF(0f, 0f, 0f, 1f));
    }

    /// <summary>Creates a mask that takes the luminance of the sub-list composited on a backdrop color.</summary>
    /// <param name="subList">The sub-list that is rendered to produce the mask.</param>
    /// <param name="backdropColor">The straight sRGB color the sub-list is composited on; every component is in [0, 1].</param>
    /// <param name="transferTable">The 256 entries of the transfer table, or an empty span for none; the table is copied.</param>
    /// <returns>The mask.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="subList"/> has a negative index, or a component of <paramref name="backdropColor"/> is NaN, infinite or outside [0, 1].</exception>
    /// <exception cref="ArgumentException"><paramref name="transferTable"/> is neither empty nor 256 entries long.</exception>
    public static SoftMask CreateLuminosity(SubListId subList, ColorF backdropColor, ReadOnlySpan<byte> transferTable = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(subList.Index, nameof(subList));
        if (!IsUnit(backdropColor.R) || !IsUnit(backdropColor.G) || !IsUnit(backdropColor.B) || !IsUnit(backdropColor.A))
        {
            throw new ArgumentOutOfRangeException(nameof(backdropColor), backdropColor, "Every component of the backdrop color must be a number in [0, 1].");
        }

        return new SoftMask(SoftMaskKind.Luminosity, subList, backdropColor, CopyTable(transferTable));
    }

    /// <summary>Tells whether two masks are equal.</summary>
    /// <param name="left">The first mask, or <see langword="null"/>.</param>
    /// <param name="right">The second mask, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both are <see langword="null"/> or both are equal.</returns>
    public static bool operator ==(SoftMask? left, SoftMask? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Tells whether two masks differ.</summary>
    /// <param name="left">The first mask, or <see langword="null"/>.</param>
    /// <param name="right">The second mask, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the masks are not equal.</returns>
    public static bool operator !=(SoftMask? left, SoftMask? right)
    {
        return !(left == right);
    }

    /// <inheritdoc />
    public bool Equals(SoftMask? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return Kind == other.Kind
            && SubList == other.SubList
            && BackdropColor == other.BackdropColor
            && TransferTable.SequenceEqual(other.TransferTable);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is SoftMask other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Kind);
        hash.Add(SubList);
        hash.Add(BackdropColor);
        hash.AddBytes(TransferTable);
        return hash.ToHashCode();
    }

    /// <summary>Formats the mask with the invariant culture.</summary>
    /// <returns>For example <c>SoftMask Luminosity sub 3 backdrop (0 0 0 1) table</c>.</returns>
    public override string ToString()
    {
        string backdrop = BackdropColor is { } c
            ? string.Create(CultureInfo.InvariantCulture, $" backdrop ({c.R:R} {c.G:R} {c.B:R} {c.A:R})")
            : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"SoftMask {Kind} sub {SubList.Index}{backdrop}{(HasTransferTable ? " table" : string.Empty)}");
    }

    private static bool IsUnit(float value)
    {
        return value >= 0f && value <= 1f;
    }

    private static byte[]? CopyTable(ReadOnlySpan<byte> transferTable)
    {
        if (transferTable.IsEmpty)
        {
            return null;
        }

        if (transferTable.Length != TransferTableLength)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"A transfer table has {TransferTableLength} entries, not {transferTable.Length}."),
                nameof(transferTable));
        }

        return transferTable.ToArray();
    }
}

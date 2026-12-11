// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;

namespace PowerSharp.Equations;

/// <summary>
/// Equations stacked in rows, aligned at their alignment points, as in a system of equations (<c>m:eqArr</c>, <c>CT_EqArr</c> of
/// ECMA-376-1 section 22.1.2; spec 19 section 3.3, FR-MTH-025, SR-MTH-025).
/// </summary>
/// <remarks>
/// <para>
/// The structure always has at least one row (FR-MTH-073): a new array has one, <see cref="InsertRow(int)"/> adds more and
/// <see cref="RemoveRowAt(int)"/> refuses to remove the last. A row is an argument (<c>m:e</c>).
/// </para>
/// <para>
/// Every property is declared or <see langword="null"/>; the <c>Effective</c> properties report the defaults: centered base
/// justification, no distribution, single row spacing and a row spacing value of 0. <see cref="RowSpacing"/> is in twips (1/20 pt) for
/// <see cref="MathSpacingRule.Exactly"/> and in half lines for <see cref="MathSpacingRule.Multiple"/> (spec 19 section 6.6.5).
/// </para>
/// </remarks>
public sealed class MathEquationArray : MathNode
{
    /// <summary>The base justification of an <c>m:eqArr</c> without <c>m:baseJc</c> (SR-MTH-025).</summary>
    internal const MathVerticalAlignment DefaultBaseJustification = MathVerticalAlignment.Center;

    /// <summary>The row spacing rule of an <c>m:eqArr</c> without <c>m:rSpRule</c>: single spacing (SR-MTH-025).</summary>
    internal const MathSpacingRule DefaultRowSpacingRule = MathSpacingRule.Single;

    private readonly RowList _rows;
    private MathEnumSlot<MathVerticalAlignment>? _baseJustification;
    private bool? _maximumDistribution;
    private bool? _objectDistribution;
    private MathEnumSlot<MathSpacingRule>? _rowSpacingRule;
    private int? _rowSpacing;

    /// <summary>Initializes a detached equation array with one empty row that declares no property.</summary>
    public MathEquationArray()
    {
        _rows = new RowList(this);
        _rows.AttachLast(new MathArgument());
    }

    /// <summary>
    /// Gets or sets the declared vertical alignment of the array against its surroundings (<c>m:eqArrPr/m:baseJc</c>), or
    /// <see langword="null"/>. A value that a file holds and the schema does not define reads as
    /// <see cref="MathVerticalAlignment.Unknown"/> and is written back as it was read.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="MathVerticalAlignment"/>; nothing changes.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="MathVerticalAlignment.Unknown"/> and the property holds no unknown token; nothing changes.</exception>
    public MathVerticalAlignment? BaseJustification
    {
        get => _baseJustification?.Value;
        set => MathProperties.SetEnum(this, MathTokens.VerticalAlignments, ref _baseJustification, value, nameof(value));
    }

    /// <summary>Gets or sets the declared flag that spreads the array over the maximum available width (<c>m:maxDist</c>).</summary>
    public bool? MaximumDistribution
    {
        get => _maximumDistribution;
        set => ModelProperty.Set(this, ref _maximumDistribution, value);
    }

    /// <summary>Gets or sets the declared flag that spreads the objects of a row over the width of the array (<c>m:objDist</c>).</summary>
    public bool? ObjectDistribution
    {
        get => _objectDistribution;
        set => ModelProperty.Set(this, ref _objectDistribution, value);
    }

    /// <summary>
    /// Gets or sets the declared rule of the spacing between rows (<c>m:rSpRule</c>), or <see langword="null"/>. A value that a
    /// file holds and the schema does not define reads as <see cref="MathSpacingRule.Unknown"/> and is written back as it was read.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="MathSpacingRule"/>; nothing changes.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="MathSpacingRule.Unknown"/> and the property holds no unknown token; nothing changes.</exception>
    public MathSpacingRule? RowSpacingRule
    {
        get => _rowSpacingRule?.Value;
        set => MathProperties.SetEnum(this, MathTokens.SpacingRules, ref _rowSpacingRule, value, nameof(value));
    }

    /// <summary>
    /// Gets or sets the declared value that goes with <see cref="RowSpacingRule"/> (<c>m:rSp</c>), not negative: twips for
    /// <see cref="MathSpacingRule.Exactly"/>, half lines for <see cref="MathSpacingRule.Multiple"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative; nothing changes.</exception>
    public int? RowSpacing
    {
        get => _rowSpacing;
        set
        {
            MathProperties.ThrowIfNegative(value, nameof(value));
            _ = ModelProperty.Set(this, ref _rowSpacing, value);
        }
    }

    /// <summary>Gets <see cref="BaseJustification"/> when declared with a schema member, otherwise the default <see cref="MathVerticalAlignment.Center"/>.</summary>
    public MathVerticalAlignment EffectiveBaseJustification => MathProperties.Resolve(MathTokens.VerticalAlignments, _baseJustification, DefaultBaseJustification);

    /// <summary>Gets <see cref="MaximumDistribution"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveMaximumDistribution => _maximumDistribution ?? false;

    /// <summary>Gets <see cref="ObjectDistribution"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveObjectDistribution => _objectDistribution ?? false;

    /// <summary>Gets <see cref="RowSpacingRule"/> when declared with a schema member, otherwise the default <see cref="MathSpacingRule.Single"/>.</summary>
    public MathSpacingRule EffectiveRowSpacingRule => MathProperties.Resolve(MathTokens.SpacingRules, _rowSpacingRule, DefaultRowSpacingRule);

    /// <summary>Gets <see cref="RowSpacing"/> when declared, otherwise the default 0.</summary>
    public int EffectiveRowSpacing => _rowSpacing ?? 0;

    /// <summary>Gets the rows in document order (<c>m:e</c>). There is always at least one.</summary>
    public IReadOnlyList<MathArgument> Rows => _rows;

    /// <summary>Gets the attribute value of <see cref="BaseJustification"/> for writers: the raw token of an unknown value, or <see langword="null"/> when none is declared.</summary>
    internal string? BaseJustificationToken => MathProperties.ToToken(MathTokens.VerticalAlignments, _baseJustification);

    /// <summary>Gets the attribute value of <see cref="RowSpacingRule"/> for writers: the raw token of an unknown value, or <see langword="null"/> when none is declared.</summary>
    internal string? RowSpacingRuleToken => MathProperties.ToToken(MathTokens.SpacingRules, _rowSpacingRule);

    /// <summary>Inserts a new empty row at <paramref name="index"/>; the rows from that position on move one step back.</summary>
    /// <param name="index">The position, from 0 to the number of rows inclusive.</param>
    /// <returns>The new row, which the structure owns.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or greater than the number of rows.</exception>
    public MathArgument InsertRow(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, _rows.Count);
        var row = new MathArgument();
        TextBody.MarkLayoutDirty(this);
        _rows.AttachAt(index, row);
        return row;
    }

    /// <summary>Removes the row at <paramref name="index"/> with its nodes; the row is detached and keeps its content.</summary>
    /// <param name="index">The position of the row.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than the number of rows.</exception>
    /// <exception cref="InvalidOperationException">The array has only one row, which it keeps (FR-MTH-073). Nothing changes.</exception>
    public void RemoveRowAt(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _rows.Count);
        if (_rows.Count == 1)
        {
            throw new InvalidOperationException("An equation array keeps at least one row; the last cannot be removed.");
        }

        TextBody.MarkLayoutDirty(this);
        _ = _rows.DetachAt(index);
    }

    /// <inheritdoc/>
    internal override void CollectArguments(List<MathArgument> arguments)
    {
        arguments.AddRange(_rows);
    }

    /// <summary>Creates a detached deep copy: the declared values, every row, the control properties and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathEquationArray Clone()
    {
        var copy = new MathEquationArray
        {
            _baseJustification = _baseJustification,
            _maximumDistribution = _maximumDistribution,
            _objectDistribution = _objectDistribution,
            _rowSpacingRule = _rowSpacingRule,
            _rowSpacing = _rowSpacing,
        };
        copy._rows[0].CopyFrom(_rows[0]);
        for (int i = 1; i < _rows.Count; i++)
        {
            var row = new MathArgument();
            row.CopyFrom(_rows[i]);
            copy._rows.AttachLast(row);
        }

        CopyCommonTo(copy);
        return copy;
    }

    /// <summary>Sets <see cref="BaseJustification"/> from the <c>m:val</c> attribute of a file; a token that the schema does not define is kept as <c>Unknown</c>. For readers.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetBaseJustificationFromToken(string token)
    {
        MathProperties.SetEnumFromToken(this, MathTokens.VerticalAlignments, ref _baseJustification, token, nameof(token));
    }

    /// <summary>Sets <see cref="RowSpacingRule"/> from the <c>m:val</c> attribute of a file; a token that the schema does not define is kept as <c>Unknown</c>. For readers.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetRowSpacingRuleFromToken(string token)
    {
        MathProperties.SetEnumFromToken(this, MathTokens.SpacingRules, ref _rowSpacingRule, token, nameof(token));
    }

    // The rows are the only collection of the array, so the anchors of its preserved content count them from position 0.
    private sealed class RowList : ModelCollection<MathArgument>
    {
        internal RowList(MathEquationArray owner)
            : base(owner)
        {
        }
    }
}

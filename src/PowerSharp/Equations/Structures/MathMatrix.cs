// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Equations;

/// <summary>
/// A matrix: a rectangular grid of arguments with properties for its rows, its columns and the alignment of each column
/// (<c>m:m</c>, <c>CT_M</c> of ECMA-376-1 section 22.1.2; spec 19 section 3.3, FR-MTH-007, FR-MTH-030, SR-MTH-030).
/// </summary>
/// <remarks>
/// <para>
/// A matrix has at least one row and one column and is always rectangular: <see cref="RowCount"/> times <see cref="ColumnCount"/>
/// cells exist from its creation, each an argument that the matrix owns, and the column properties (<c>m:mcs</c>) cover exactly
/// <see cref="ColumnCount"/> columns (spec 19 section 3.2 invariant 2). The grid is created with its size and cells are changed
/// through <see cref="this[int, int]"/>; the number of rows and columns is edited by the operations of FR-MTH-070, which keep
/// the invariants.
/// </para>
/// <para>
/// Every property is declared or <see langword="null"/>; the <c>Effective</c> properties report the defaults: centered base
/// justification, placeholders shown, single spacing and the values 0. <see cref="RowSpacing"/>, <see cref="ColumnGap"/> and
/// <see cref="MinColumnWidth"/> are in twips (1/20 pt), and half lines or half ems for the rule <see cref="MathSpacingRule.Multiple"/>
/// (spec 19 section 6.6.5). The alignment of each column is declared per column; a column that declares none is centered.
/// </para>
/// </remarks>
public sealed class MathMatrix : MathNode
{
    /// <summary>The most cells a matrix has, the default of <c>Math.MaxMatrixCells</c> (spec 19 section 8.2).</summary>
    internal const int MaximumCells = MathLimits.MaxMatrixCells;

    /// <summary>The base justification of an <c>m:m</c> without <c>m:baseJc</c> (SR-MTH-030).</summary>
    internal const MathVerticalAlignment DefaultBaseJustification = MathVerticalAlignment.Center;

    /// <summary>The row and column spacing rule of an <c>m:m</c> without <c>m:rSpRule</c> or <c>m:cGpRule</c>: single spacing (SR-MTH-030).</summary>
    internal const MathSpacingRule DefaultSpacingRule = MathSpacingRule.Single;

    /// <summary>The alignment of a column without <c>m:mcJc</c>: centered (SR-MTH-030).</summary>
    internal const MathHorizontalAlignment DefaultColumnAlignment = MathHorizontalAlignment.Center;

    private readonly CellList _cells;
    private readonly List<MathEnumSlot<MathHorizontalAlignment>?> _columnAlignments;
    private readonly int _rowCount;
    private readonly int _columnCount;
    private MathEnumSlot<MathVerticalAlignment>? _baseJustification;
    private bool? _hidePlaceholders;
    private MathEnumSlot<MathSpacingRule>? _rowSpacingRule;
    private int? _rowSpacing;
    private MathEnumSlot<MathSpacingRule>? _columnGapRule;
    private int? _columnGap;
    private int? _minColumnWidth;

    /// <summary>Initializes a detached matrix whose cells are empty arguments. No property is declared and no column declares an alignment.</summary>
    /// <param name="rows">The number of rows, at least 1.</param>
    /// <param name="columns">The number of columns, at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="rows"/> or <paramref name="columns"/> is less than 1, or the matrix would have more than 10,000 cells.
    /// </exception>
    public MathMatrix(int rows, int columns)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rows, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(columns, 1);
        if ((long)rows * columns > MaximumCells)
        {
            throw new ArgumentOutOfRangeException(
                nameof(rows),
                rows,
                "A matrix has at most " + MaximumCells + " cells (Math.MaxMatrixCells); " + rows + " rows of " + columns + " columns is more.");
        }

        _rowCount = rows;
        _columnCount = columns;
        _cells = new CellList(this);
        for (int i = 0; i < rows * columns; i++)
        {
            _cells.AttachLast(new MathArgument());
        }

        _columnAlignments = new List<MathEnumSlot<MathHorizontalAlignment>?>(columns);
        for (int i = 0; i < columns; i++)
        {
            _columnAlignments.Add(null);
        }
    }

    /// <summary>Gets the number of rows (<c>m:mr</c>), at least 1.</summary>
    public int RowCount => _rowCount;

    /// <summary>Gets the number of columns, at least 1; every row has this many cells.</summary>
    public int ColumnCount => _columnCount;

    /// <summary>Gets the cell (<c>m:e</c>) at <paramref name="row"/> and <paramref name="column"/>.</summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="row"/> or <paramref name="column"/> is outside the grid.</exception>
    public MathArgument this[int row, int column]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(row);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, _rowCount);
            ArgumentOutOfRangeException.ThrowIfNegative(column);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, _columnCount);
            return _cells[(row * _columnCount) + column];
        }
    }

    /// <summary>
    /// Gets or sets the declared vertical alignment of the matrix against its surroundings (<c>m:mPr/m:baseJc</c>), or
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

    /// <summary>Gets or sets the declared flag that hides the placeholders of empty cells (<c>m:plcHide</c>).</summary>
    public bool? HidePlaceholders
    {
        get => _hidePlaceholders;
        set => ModelProperty.Set(this, ref _hidePlaceholders, value);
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

    /// <summary>
    /// Gets or sets the declared rule of the gap between columns (<c>m:cGpRule</c>), or <see langword="null"/>. A value that a file
    /// holds and the schema does not define reads as <see cref="MathSpacingRule.Unknown"/> and is written back as it was read.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="MathSpacingRule"/>; nothing changes.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="MathSpacingRule.Unknown"/> and the property holds no unknown token; nothing changes.</exception>
    public MathSpacingRule? ColumnGapRule
    {
        get => _columnGapRule?.Value;
        set => MathProperties.SetEnum(this, MathTokens.SpacingRules, ref _columnGapRule, value, nameof(value));
    }

    /// <summary>
    /// Gets or sets the declared value that goes with <see cref="ColumnGapRule"/> (<c>m:cGp</c>), not negative: twips for
    /// <see cref="MathSpacingRule.Exactly"/>, half ems for <see cref="MathSpacingRule.Multiple"/>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative; nothing changes.</exception>
    public int? ColumnGap
    {
        get => _columnGap;
        set
        {
            MathProperties.ThrowIfNegative(value, nameof(value));
            _ = ModelProperty.Set(this, ref _columnGap, value);
        }
    }

    /// <summary>Gets or sets the declared minimum width of a column in twips (<c>m:cSp</c>), not negative.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative; nothing changes.</exception>
    public int? MinColumnWidth
    {
        get => _minColumnWidth;
        set
        {
            MathProperties.ThrowIfNegative(value, nameof(value));
            _ = ModelProperty.Set(this, ref _minColumnWidth, value);
        }
    }

    /// <summary>Gets <see cref="BaseJustification"/> when declared with a schema member, otherwise the default <see cref="MathVerticalAlignment.Center"/>.</summary>
    public MathVerticalAlignment EffectiveBaseJustification => MathProperties.Resolve(MathTokens.VerticalAlignments, _baseJustification, DefaultBaseJustification);

    /// <summary>Gets <see cref="HidePlaceholders"/> when declared, otherwise the default <see langword="false"/>.</summary>
    public bool EffectiveHidePlaceholders => _hidePlaceholders ?? false;

    /// <summary>Gets <see cref="RowSpacingRule"/> when declared with a schema member, otherwise the default <see cref="MathSpacingRule.Single"/>.</summary>
    public MathSpacingRule EffectiveRowSpacingRule => MathProperties.Resolve(MathTokens.SpacingRules, _rowSpacingRule, DefaultSpacingRule);

    /// <summary>Gets <see cref="RowSpacing"/> when declared, otherwise the default 0.</summary>
    public int EffectiveRowSpacing => _rowSpacing ?? 0;

    /// <summary>Gets <see cref="ColumnGapRule"/> when declared with a schema member, otherwise the default <see cref="MathSpacingRule.Single"/>.</summary>
    public MathSpacingRule EffectiveColumnGapRule => MathProperties.Resolve(MathTokens.SpacingRules, _columnGapRule, DefaultSpacingRule);

    /// <summary>Gets <see cref="ColumnGap"/> when declared, otherwise the default 0.</summary>
    public int EffectiveColumnGap => _columnGap ?? 0;

    /// <summary>Gets <see cref="MinColumnWidth"/> when declared, otherwise the default 0.</summary>
    public int EffectiveMinColumnWidth => _minColumnWidth ?? 0;

    /// <summary>Gets the attribute value of <see cref="BaseJustification"/> for writers: the raw token of an unknown value, or <see langword="null"/> when none is declared.</summary>
    internal string? BaseJustificationToken => MathProperties.ToToken(MathTokens.VerticalAlignments, _baseJustification);

    /// <summary>Gets the attribute value of <see cref="RowSpacingRule"/> for writers: the raw token of an unknown value, or <see langword="null"/> when none is declared.</summary>
    internal string? RowSpacingRuleToken => MathProperties.ToToken(MathTokens.SpacingRules, _rowSpacingRule);

    /// <summary>Gets the attribute value of <see cref="ColumnGapRule"/> for writers: the raw token of an unknown value, or <see langword="null"/> when none is declared.</summary>
    internal string? ColumnGapRuleToken => MathProperties.ToToken(MathTokens.SpacingRules, _columnGapRule);

    /// <summary>
    /// Gets the alignment of the cells of a column: the declared alignment, otherwise the default
    /// <see cref="MathHorizontalAlignment.Center"/> (FR-MTH-071). A column whose declared token the schema does not define is
    /// centered too; <see cref="GetDeclaredColumnAlignment(int)"/> tells it apart.
    /// </summary>
    /// <param name="column">The zero-based column.</param>
    /// <returns>A schema member.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="column"/> is outside the grid.</exception>
    public MathHorizontalAlignment GetColumnAlignment(int column)
    {
        CheckColumn(column);
        return MathProperties.Resolve(MathTokens.HorizontalAlignments, _columnAlignments[column], DefaultColumnAlignment);
    }

    /// <summary>
    /// Gets the alignment that a column declares (<c>m:mc/m:mcPr/m:mcJc</c>), or <see langword="null"/> when it declares none. A
    /// token that the schema does not define reads as <see cref="MathHorizontalAlignment.Unknown"/>.
    /// </summary>
    /// <param name="column">The zero-based column.</param>
    /// <returns>The declared alignment, or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="column"/> is outside the grid.</exception>
    public MathHorizontalAlignment? GetDeclaredColumnAlignment(int column)
    {
        CheckColumn(column);
        return _columnAlignments[column]?.Value;
    }

    /// <summary>
    /// Declares the alignment of <paramref name="count"/> consecutive columns, or declares none for them when
    /// <paramref name="value"/> is <see langword="null"/> (FR-MTH-071). The call records one change when a column's declaration
    /// differs.
    /// </summary>
    /// <param name="column">The zero-based first column.</param>
    /// <param name="value">The alignment, or <see langword="null"/> to declare none.</param>
    /// <param name="count">The number of columns, at least 1; the range must lie inside the grid.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="column"/> is outside the grid, <paramref name="count"/> is less than 1, the range ends beyond the last
    /// column, or <paramref name="value"/> is not a member of <see cref="MathHorizontalAlignment"/>. Nothing changes.
    /// </exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="value"/> is <see cref="MathHorizontalAlignment.Unknown"/> and a column of the range holds no unknown token.
    /// Nothing changes.
    /// </exception>
    public void SetColumnAlignment(int column, MathHorizontalAlignment? value, int count = 1)
    {
        CheckColumn(column);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        if (count > _columnCount - column)
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, "The range of columns ends beyond the last column (" + _columnCount + " columns, starting at " + column + ").");
        }

        // Every column is checked before one is assigned, so that a refused value changes nothing.
        var slots = new MathEnumSlot<MathHorizontalAlignment>?[count];
        bool changed = false;
        for (int i = 0; i < count; i++)
        {
            MathEnumSlot<MathHorizontalAlignment>? current = _columnAlignments[column + i];
            slots[i] = MathEnumSlot<MathHorizontalAlignment>.FromValue(MathTokens.HorizontalAlignments, value, current, nameof(value));
            changed |= !Nullable.Equals(slots[i], current);
        }

        if (!changed)
        {
            return;
        }

        for (int i = 0; i < count; i++)
        {
            _columnAlignments[column + i] = slots[i];
        }

        OnChanged(ChangeKind.Property);
    }

    /// <summary>Gets the attribute value of the alignment a column declares for writers: the raw token of an unknown value, or <see langword="null"/> when it declares none.</summary>
    /// <param name="column">The zero-based column.</param>
    /// <returns>The token, or <see langword="null"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="column"/> is outside the grid.</exception>
    internal string? GetColumnAlignmentToken(int column)
    {
        CheckColumn(column);
        return MathProperties.ToToken(MathTokens.HorizontalAlignments, _columnAlignments[column]);
    }

    /// <summary>Declares the alignment of a column from the <c>m:val</c> attribute of a file; a token that the schema does not define is kept as <c>Unknown</c>. For readers.</summary>
    /// <param name="column">The zero-based column.</param>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="column"/> is outside the grid.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetColumnAlignmentFromToken(int column, string token)
    {
        CheckColumn(column);
        MathEnumSlot<MathHorizontalAlignment>? slot = MathEnumSlot<MathHorizontalAlignment>.FromToken(MathTokens.HorizontalAlignments, token, nameof(token));
        if (!Nullable.Equals(slot, _columnAlignments[column]))
        {
            _columnAlignments[column] = slot;
            OnChanged(ChangeKind.Property);
        }
    }

    /// <inheritdoc/>
    internal override void CollectArguments(List<MathArgument> arguments)
    {
        arguments.AddRange(_cells);
    }

    /// <summary>Creates a detached deep copy: the declared values, every cell, the column alignments, the control properties and the preserved content (FR-MTH-009).</summary>
    /// <returns>The copy, which has no owner.</returns>
    public override MathMatrix Clone()
    {
        var copy = new MathMatrix(_rowCount, _columnCount)
        {
            _baseJustification = _baseJustification,
            _hidePlaceholders = _hidePlaceholders,
            _rowSpacingRule = _rowSpacingRule,
            _rowSpacing = _rowSpacing,
            _columnGapRule = _columnGapRule,
            _columnGap = _columnGap,
            _minColumnWidth = _minColumnWidth,
        };
        for (int i = 0; i < _cells.Count; i++)
        {
            copy._cells[i].CopyFrom(_cells[i]);
        }

        for (int i = 0; i < _columnCount; i++)
        {
            copy._columnAlignments[i] = _columnAlignments[i];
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

    /// <summary>Sets <see cref="ColumnGapRule"/> from the <c>m:val</c> attribute of a file; a token that the schema does not define is kept as <c>Unknown</c>. For readers.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or not valid XML text.</exception>
    internal void SetColumnGapRuleFromToken(string token)
    {
        MathProperties.SetEnumFromToken(this, MathTokens.SpacingRules, ref _columnGapRule, token, nameof(token));
    }

    private void CheckColumn(int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, _columnCount);
    }

    // The cells are the only collection of the matrix, so the anchors of its preserved content count them from position 0.
    private sealed class CellList : ModelCollection<MathArgument>
    {
        internal CellList(MathMatrix owner)
            : base(owner)
        {
        }
    }
}

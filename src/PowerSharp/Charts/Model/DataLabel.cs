// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.RichText;

namespace PowerSharp.Charts;

/// <summary>The data label of one point (<c>c:dLbl</c>, spec 16 section 3.10). It exists as long as the point declares it, also when it declares nothing else: that is how a point of a series without labels gets one.</summary>
public sealed class DataLabel : DataLabelProperties, ISparseChartElement
{
    private ManualLayout? _layout;
    private ChartText? _text;

    internal DataLabel(int index)
    {
        Index = index;
        CellFieldList = new ChartElementList<DataLabelCellField>(this);
    }

    /// <summary>Gets the index of the point.</summary>
    public int Index { get; private set; }

    /// <summary>Gets or sets the distance from the automatic position, or <see langword="null"/>.</summary>
    /// <exception cref="ArgumentException">The layout has the target <see cref="LayoutTarget.Inner"/>, or is not valid.</exception>
    public ManualLayout? Layout
    {
        get => _layout;
        set
        {
            ManualLayout.Validate(value);
            _ = ModelProperty.Set(this, ref _layout, value);
        }
    }

    /// <summary>Gets the text that replaces the automatic one, with fields for its parts, or <see langword="null"/>.</summary>
    public ChartText? Text => _text;

    /// <summary>Gets the layout in the label's extension, which has the size (spec 16 table 5.9), as it was read.</summary>
    internal ManualLayout? ReadSizeLayout { get; set; }

    /// <summary>Gets the cells that the fields of the type <c>CELLREF</c> in the text show.</summary>
    internal ChartElementList<DataLabelCellField> CellFieldList { get; }

    long ISparseChartElement.Key => Index;

    bool ISparseChartElement.IsDeclared => true;

    /// <summary>Sets the text.</summary>
    /// <param name="rich">A body that has no owner, such as <see cref="TextBody.Clone()"/> of another one. The label owns it afterwards.</param>
    /// <exception cref="ArgumentNullException"><paramref name="rich"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="rich"/> has an owner.</exception>
    public void SetText(TextBody rich)
    {
        ArgumentNullException.ThrowIfNull(rich);
        rich.ThrowIfCannotAttachTo(this);
        using var batch = ChangeBatch.Begin(this);
        EnsureText().SetRich(rich);
    }

    /// <summary>Gets the text that the label shows, without drawing it: its own text with the values of its fields, or its parts with the separator between them (FR-CHM-148).</summary>
    /// <returns>The text; empty when the label is not on the chart.</returns>
    public string GetText()
    {
        if (Parent is HierarchyLevelFormat { Parent: ChartSeries owner } level)
        {
            return !IsDeleted && owner.Categories.Content.Nodes.GetStart(level.PointIndex, level.Level) is { } start ? owner.Categories.Content.GetText(start, level.Level) ?? string.Empty : string.Empty;
        }

        return Parent?.Parent is ChartSeries series ? DataLabelResolver.Of(series, Index).GetText() : string.Empty;
    }

    /// <summary>Removes the text, so that the label shows its parts.</summary>
    public void ClearText()
    {
        SetPart(ref _text, null);
    }

    /// <summary>Gets the type of a field that shows a part of the label in <see cref="Text"/>.</summary>
    /// <param name="field">The part.</param>
    /// <returns>The type, for a new <see cref="TextField"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="field"/> is no defined value.</exception>
    public static FieldType GetFieldType(DataLabelField field)
    {
        ModelProperty.ThrowIfUndefined(field, nameof(field));
        return DataLabelFieldMapper.GetFieldType(field);
    }

    /// <summary>Gets the part of the label that a field in <see cref="Text"/> shows.</summary>
    /// <param name="type">The type of the field.</param>
    /// <returns>The part, or <see langword="null"/> for a field of another type.</returns>
    public static DataLabelField? GetField(FieldType type)
    {
        return DataLabelFieldMapper.GetField(type);
    }

    /// <summary>Takes the index of the file.</summary>
    /// <param name="index">The index.</param>
    internal void LoadIndex(int index)
    {
        Index = index;
    }

    internal ChartText EnsureText()
    {
        if (_text is null)
        {
            SetPart(ref _text, new ChartText());
        }

        return _text!;
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new DataLabel(Index) { _layout = _layout, ReadSizeLayout = ReadSizeLayout };
        CopyProperties(copy, cloner);
        copy._text = cloner.Child(copy, _text);
        cloner.Copy(CellFieldList, copy.CellFieldList);
        return copy;
    }
}

/// <summary>The cell that a field in the text of a data label shows.</summary>
internal sealed class DataLabelCellField : ChartElement
{
    /// <summary>Gets or sets the identifier of the field, a GUID.</summary>
    public string FieldId { get; set; } = string.Empty;

    /// <summary>Gets or sets the reference to the cell.</summary>
    public string Formula { get; set; } = string.Empty;

    /// <summary>Gets or sets the text that the file has for the cell, or <see langword="null"/>.</summary>
    public Formats.Pptx.Charts.StringCache? Cache { get; set; }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        return new DataLabelCellField { FieldId = FieldId, Formula = Formula, Cache = Cache };
    }
}

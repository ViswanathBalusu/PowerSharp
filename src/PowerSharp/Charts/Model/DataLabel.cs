// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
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
    }

    /// <summary>Gets the index of the point.</summary>
    public int Index { get; }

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

    /// <summary>Removes the text, so that the label shows its parts.</summary>
    public void ClearText()
    {
        SetPart(ref _text, null);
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
        var copy = new DataLabel(Index) { _layout = _layout };
        CopyProperties(copy, cloner);
        copy._text = cloner.Child(copy, _text);
        return copy;
    }
}

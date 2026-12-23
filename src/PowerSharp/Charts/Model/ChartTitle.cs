// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;

namespace PowerSharp.Charts;

/// <summary>The side of an extended chart that its title or legend is on (<c>cx:title@pos</c>).</summary>
public enum ChartSidePosition
{
    /// <summary>The left.</summary>
    Left = 0,

    /// <summary>The top.</summary>
    Top = 1,

    /// <summary>The right.</summary>
    Right = 2,

    /// <summary>The bottom.</summary>
    Bottom = 3,
}

/// <summary>Where the title or legend of an extended chart is along its side (<c>cx:title@align</c>).</summary>
public enum ChartSideAlignment
{
    /// <summary>At the start.</summary>
    Minimum = 0,

    /// <summary>In the middle.</summary>
    Center = 1,

    /// <summary>At the end.</summary>
    Maximum = 2,
}

/// <summary>The title of a chart or an axis, or the label of a display unit (<c>c:title</c>, spec 16 section 3.9).</summary>
public sealed class ChartTitle : ChartElement
{
    private ChartText? _text;
    private bool _overlay;
    private ManualLayout? _layout;
    private ChartElementFormat? _format;
    private ChartTextFormat? _textFormat;
    private ChartSidePosition? _sidePosition;
    private ChartSideAlignment? _sideAlignment;

    internal ChartTitle()
    {
    }

    /// <summary>Gets the text that the title declares, or <see langword="null"/> when its text is automatic (spec 16 section 6.7).</summary>
    public ChartText? Text => _text;

    /// <summary>Gets or sets a value indicating whether the title lies over the plot area, which then does not make room for it.</summary>
    public bool Overlay
    {
        get => _overlay;
        set => ModelProperty.Set(this, ref _overlay, value);
    }

    /// <summary>Gets or sets the position, or <see langword="null"/> for an automatic layout.</summary>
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

    /// <summary>Gets the format of the box.</summary>
    public ChartElementFormat Format => Part(ref _format, static () => new ChartElementFormat());

    /// <summary>Gets the text format, which applies to an automatic text and to a reference. Rich text has its own.</summary>
    public ChartTextFormat TextFormat => Part(ref _textFormat, static () => new ChartTextFormat());

    /// <summary>Gets or sets the side of an extended chart, or <see langword="null"/>.</summary>
    public ChartSidePosition? SidePosition
    {
        get => _sidePosition;
        set => SetEnum(ref _sidePosition, value);
    }

    /// <summary>Gets or sets the place along the side of an extended chart, or <see langword="null"/>.</summary>
    public ChartSideAlignment? SideAlignment
    {
        get => _sideAlignment;
        set => SetEnum(ref _sideAlignment, value);
    }

    /// <summary>Sets the text. Rich text that is there keeps the formatting of its first run.</summary>
    /// <param name="text">The text; a line break starts a new paragraph.</param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    public void SetText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        using var batch = ChangeBatch.Begin(this);
        bool isNew = _text is not { Kind: ChartTextKind.Rich };
        EnsureText().SetRichText(text);
        if (isNew && (Parent as Chart ?? Parent?.Parent?.Parent as Chart) is { Kind: ChartKind.Extended })
        {
            // PowerPoint centers the lines of a title in an extended chart only when the text says so.
            foreach (Paragraph paragraph in _text!.Rich!.Paragraphs)
            {
                paragraph.Properties.Alignment = TextAlignment.Center;
            }
        }
    }

    /// <summary>Sets rich text.</summary>
    /// <param name="rich">A body that has no owner, such as <see cref="TextBody.Clone()"/> of another one. The title owns it afterwards.</param>
    /// <exception cref="ArgumentNullException"><paramref name="rich"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="rich"/> has an owner.</exception>
    public void SetText(TextBody rich)
    {
        ArgumentNullException.ThrowIfNull(rich);
        rich.ThrowIfCannotAttachTo(this);
        using var batch = ChangeBatch.Begin(this);
        EnsureText().SetRich(rich);
    }

    /// <summary>Removes the text, so that it is automatic. Position and formats stay.</summary>
    public void SetAutomatic()
    {
        SetPart(ref _text, null);
    }

    /// <summary>Gets the text that shows (spec 16 section 6.7).</summary>
    /// <returns>The declared text. Without one, the title of a chart gives the name of the only series or "Chart Title", that of an extended chart always "Chart Title", and another title gives an empty string.</returns>
    public string GetEffectiveText()
    {
        if (_text is { Kind: not ChartTextKind.None })
        {
            return _text.PlainText;
        }

        if (Parent is not Chart chart)
        {
            return string.Empty;
        }

        IReadOnlyList<ChartSeries> series = chart.Series;
        return series.Count == 1 && chart.Kind != ChartKind.Extended ? series[0].GetEffectiveName() : "Chart Title";
    }

    /// <summary>Gets the text, adding one without content when it is automatic.</summary>
    /// <returns>The text.</returns>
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
        var copy = new ChartTitle { _overlay = _overlay, _layout = _layout, _sidePosition = _sidePosition, _sideAlignment = _sideAlignment };
        copy._text = cloner.Child(copy, _text);
        copy._format = cloner.Child(copy, _format);
        copy._textFormat = cloner.Child(copy, _textFormat);
        return copy;
    }
}

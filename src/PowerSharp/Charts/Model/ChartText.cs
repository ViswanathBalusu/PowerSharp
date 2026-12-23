// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.RichText;

namespace PowerSharp.Charts;

/// <summary>Where a text of a chart comes from.</summary>
public enum ChartTextKind
{
    /// <summary>There is no text.</summary>
    None = 0,

    /// <summary>A text in the chart part (<c>c:v</c>).</summary>
    Literal = 1,

    /// <summary>A cell of the workbook, whose text the chart part caches (<c>c:strRef</c>).</summary>
    Reference = 2,

    /// <summary>Rich text (<c>c:rich</c>).</summary>
    Rich = 3,
}

/// <summary>A text of a chart: the name of a series, or the text of a title or label (spec 16 section 3.5).</summary>
public sealed class ChartText : ChartElement
{
    private Plain _plain;
    private TextBody? _rich;

    internal ChartText()
    {
    }

    /// <summary>Gets where the text comes from.</summary>
    public ChartTextKind Kind => _rich is not null ? ChartTextKind.Rich : _plain.Kind;

    /// <summary>Gets the reference as the file has it, or <see langword="null"/>.</summary>
    public string? Formula => _rich is null ? _plain.Formula : null;

    /// <summary>Gets the text without formatting: the literal, the cached text of the reference, or the rich text. It is empty when there is none.</summary>
    public string PlainText => _rich is not null ? _rich.GetPlainText() : _plain.Text ?? string.Empty;

    /// <summary>Gets the rich text, or <see langword="null"/> for another kind. Edit it as the text of a shape.</summary>
    public TextBody? Rich => _rich;

    /// <summary>Gets a value indicating whether the reference has a cached text.</summary>
    internal bool HasCache => _plain.Text is not null;

    /// <summary>Gets the reference with its cache as the file has them, or <see langword="null"/> for a text that was not read or was replaced since.</summary>
    internal ChartValueContent? ReadContent => _plain.Content;

    /// <summary>Puts a literal in the place of the text.</summary>
    /// <param name="text">The text.</param>
    internal void SetLiteral(string text)
    {
        Set(new Plain(ChartTextKind.Literal, null, text));
    }

    /// <summary>Puts a reference in the place of the text.</summary>
    /// <param name="formula">The reference.</param>
    /// <param name="cachedText">The text of the cell, or <see langword="null"/> when it is not known.</param>
    internal void SetReference(string formula, string? cachedText)
    {
        ArgumentNullException.ThrowIfNull(formula);
        Set(new Plain(ChartTextKind.Reference, formula, cachedText));
    }

    /// <summary>Takes the reference of the file.</summary>
    /// <param name="content">The reference. The texts of several cells are joined with a space.</param>
    internal void LoadReference(ChartValueContent content)
    {
        string? text = null;
        for (int index = 0; content.LevelCount > 0 && index < content.Levels[0].Length; index++)
        {
            if (content.Levels[0][index] is { } part)
            {
                text = text is null ? part : text + " " + part;
            }
        }

        Set(new Plain(ChartTextKind.Reference, content.Formula, text, content));
    }

    /// <summary>Puts rich text in the place of the text.</summary>
    /// <param name="rich">A detached body.</param>
    internal void SetRich(TextBody rich)
    {
        ArgumentNullException.ThrowIfNull(rich);
        using var batch = ChangeBatch.Begin(this);
        SetPart(ref _rich, rich);
        _ = ModelProperty.Set(this, ref _plain, default);
    }

    /// <summary>Puts a plain text in the place of the text, as rich text. A rich text that is there keeps its formatting.</summary>
    /// <param name="text">The text.</param>
    internal void SetRichText(string text)
    {
        if (_rich is not null)
        {
            _rich.SetText(text);
            return;
        }

        var body = new TextBody();
        body.SetText(text);
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            // A paragraph that has default properties, even empty ones, takes the format of the chart.
            _ = paragraph.Properties.DefaultRunProperties;
        }

        SetRich(body);
    }

    /// <summary>Removes the text.</summary>
    internal void Clear()
    {
        Set(default);
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new ChartText { _plain = _plain };
        if (_rich is not null)
        {
            copy._rich = copy.Adopt(cloner.Clone(_rich));
        }

        return copy;
    }

    private void Set(Plain plain)
    {
        using var batch = ChangeBatch.Begin(this);
        SetPart(ref _rich, null);
        _ = ModelProperty.Set(this, ref _plain, plain);
    }

    private readonly record struct Plain(ChartTextKind Kind, string? Formula, string? Text, ChartValueContent? Content = null);
}

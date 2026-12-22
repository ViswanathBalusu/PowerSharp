// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.RichText;

namespace PowerSharp.Charts;

/// <summary>
/// The text format of a chart element (<c>c:txPr</c>, spec 16 section 3.12), with the types of chapter 11: the body properties, the properties of the paragraph and the default run properties. What it declares applies to text
/// that has no formatting of its own; what it does not declare is inherited (spec 16 section 6.1).
/// </summary>
public sealed class ChartTextFormat : ChartElement
{
    private ParagraphProperties? _paragraph;

    internal ChartTextFormat()
    {
        Body = Adopt(new TextBodyProperties());
        _paragraph = Adopt(new ParagraphProperties());
    }

    /// <summary>Gets the body properties (<c>a:bodyPr</c>): rotation, vertical text, anchor, wrapping, insets and autofit.</summary>
    public TextBodyProperties Body { get; }

    /// <summary>Gets the paragraph properties (<c>a:pPr</c> of the first paragraph).</summary>
    public ParagraphProperties Paragraph => _paragraph!;

    /// <summary>Gets the run properties (<c>a:defRPr</c>): font, size, color, bold, italic, underline and language.</summary>
    public RunProperties DefaultRun => Paragraph.DefaultRunProperties;

    /// <summary>Gets or sets a value indicating whether the file has the element, for the writer.</summary>
    internal bool IsPresent { get; set; }

    /// <summary>Takes the paragraph properties of the first paragraph of a text body, with its default run properties (FR-CHM-193). The body properties stay.</summary>
    /// <param name="source">The text body.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    public void CopyFrom(TextBody source)
    {
        ArgumentNullException.ThrowIfNull(source);
        SetPart(ref _paragraph, source.Paragraphs[0].Properties.Clone());
    }

    /// <summary>Gives the paragraph properties, with the default run properties, to the first paragraph of a text body (FR-CHM-193). Its body properties, its text and its other paragraphs stay.</summary>
    /// <param name="target">The text body.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    public void CopyTo(TextBody target)
    {
        ArgumentNullException.ThrowIfNull(target);
        ParagraphProperties properties = target.Paragraphs[0].Properties;
        using var batch = ChangeBatch.Begin(target);
        TextRange.CopyParagraphFormat(Paragraph, properties, image: null);
        TextRange.CopyRunFormat(DefaultRun, properties.DefaultRunProperties, samePart: false, image: null);
    }

    /// <summary>Takes the paragraph properties of the file.</summary>
    /// <param name="paragraph">The detached properties.</param>
    internal void LoadParagraph(ParagraphProperties paragraph)
    {
        SetPart(ref _paragraph, paragraph);
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new ChartTextFormat { IsPresent = IsPresent };
        TextBodyPropertiesCloning.Copy(Body, copy.Body, cloner.Text);
        copy._paragraph!.Detach();
        copy._paragraph = copy.Adopt(TextCloning.CloneParagraphProperties(Paragraph, cloner.Text));
        return copy;
    }
}

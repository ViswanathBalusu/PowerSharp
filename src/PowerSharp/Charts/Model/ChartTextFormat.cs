// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.Charts;

/// <summary>
/// The text format of a chart element (<c>c:txPr</c>, spec 16 section 3.12), with the types of chapter 11: the body properties, the properties of the paragraph and the default run properties. What it declares applies to text
/// that has no formatting of its own; what it does not declare is inherited (spec 16 section 6.1).
/// </summary>
public sealed class ChartTextFormat : ChartElement
{
    private static readonly EffectiveGroup<ChartTextFormat, EffectiveRunProperties> s_effective = new("EffectiveRunProperties", ChartTextResolver.Resolve);

    /// <summary>The rotation -60000000 that Office writes for an automatic one (SR-CHM-063).</summary>
    internal static readonly Angle AutomaticRotation = new(-60_000_000);

    // The element is a text body of which only the properties are used. The body keeps the rest of it: the list style, the end of the paragraph, runs and more paragraphs.
    private TextBody? _text;

    // What an extended chart writes, until the next change.
    private TextBody? _extended;

    internal ChartTextFormat()
    {
        _text = Adopt(new TextBody());
    }

    /// <summary>Gets the body properties (<c>a:bodyPr</c>): rotation, vertical text, anchor, wrapping, insets and autofit.</summary>
    /// <remarks>A <see cref="TextBodyProperties.Rotation"/> of -1000 degrees (<c>rot="-60000000"</c>) stands for an automatic rotation; <see cref="ChartAxis.TickLabelRotation"/> gives <see langword="null"/> for it.</remarks>
    public TextBodyProperties Body => _text!.Properties;

    /// <summary>Gets the paragraph properties (<c>a:pPr</c> of the first paragraph).</summary>
    public ParagraphProperties Paragraph => _text!.Paragraphs[0].Properties;

    /// <summary>Gets the run properties (<c>a:defRPr</c>): font, size, color, bold, italic, underline and language.</summary>
    public RunProperties DefaultRun => Paragraph.DefaultRunProperties;

    /// <summary>Gets a value indicating whether the writer writes the element: the file has it, or a member was set.</summary>
    internal bool IsPresent { get; private set; }

    /// <summary>Gets a value indicating whether a member was set after the file was read.</summary>
    internal bool IsEdited { get; private set; }

    /// <summary>Gets the element as a text body, for the writer.</summary>
    internal TextBody Text => _text!;

    /// <summary>Creates the format of the labels of an axis, whose rotation is automatic unless the file says something else (SR-CHM-063).</summary>
    /// <returns>The format.</returns>
    internal static ChartTextFormat ForAxis()
    {
        var format = new ChartTextFormat();
        format.Body.Rotation = AutomaticRotation;
        format.IsPresent = false;
        format.IsEdited = false;
        return format;
    }

    /// <summary>Takes the paragraph properties of the first paragraph of a text body, with its default run properties (FR-CHM-193). The body properties stay.</summary>
    /// <param name="source">The text body.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    public void CopyFrom(TextBody source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var paragraph = new Paragraph();
        RichText.Paragraph.CopyFormatting(source.Paragraphs[0], paragraph);
        using var batch = ChangeBatch.Begin(this);
        _ = _text!.InsertParagraph(0, paragraph);
        _text.RemoveParagraphAt(1);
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

    /// <summary>Gets the run properties that text with this format shows, after inheritance and the defaults of the chart (spec 16 section 6.3, FR-CHM-196).</summary>
    /// <returns>An immutable snapshot, cached until the presentation changes. It explains each property.</returns>
    public EffectiveRunProperties GetEffective()
    {
        return s_effective.Get(this);
    }

    /// <summary>Gets the element as an extended chart needs it, with the default run properties also at the end of the paragraph and on the text. It is the same object until the next change.</summary>
    /// <param name="shown">The text of a title, or <see langword="null"/>.</param>
    internal TextBody GetExtendedText(string? shown)
    {
        if (_extended is null)
        {
            TextBody body = _text!.Clone();
            Paragraph paragraph = body.Paragraphs[0];
            RunProperties defaults = paragraph.Properties.DefaultRunProperties;
            if (shown is { Length: > 0 } && paragraph.Items.Count == 0)
            {
                TextRange.CopyRunFormat(defaults, paragraph.AppendRun(shown).Properties, samePart: true);
            }

            TextRange.CopyRunFormat(defaults, paragraph.EndProperties, samePart: true);
            _extended = body;
        }

        return _extended;
    }

    /// <summary>Takes the element of the file.</summary>
    /// <param name="text">The detached text body.</param>
    internal void Load(TextBody text)
    {
        SetPart(ref _text, text);
        IsPresent = true;
        IsEdited = false;
    }

    internal override void MarkChanged()
    {
        IsPresent = true;
        IsEdited = true;
        _extended = null;
        base.MarkChanged();
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        var copy = new ChartTextFormat();
        copy._text!.Detach();
        copy._text = copy.Adopt(cloner.Clone(_text!));
        copy.IsPresent = IsPresent;
        copy.IsEdited = IsEdited;
        return copy;
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// The cached text that a save writes for the fields of its pages (<c>a:fld/a:t</c>, FR-TXT-168, spec 11 section 6.4), as <see cref="TextOptions.FieldCache"/> selects it.
/// </summary>
/// <remarks>
/// The model keeps <see cref="TextField.CachedText"/> as it is: a save changes no text. Slide numbers count the slides that are saved. On a page without a number (a master or a layout) a slide-number
/// field keeps a cached text, because applications write its placeholder in their own language (<c>‹Nr.›</c>).
/// </remarks>
internal sealed class FieldCacheUpdater
{
    private readonly FieldCacheUpdate _mode;
    private readonly TimeProvider _clock;
    private readonly bool _isWholeDeckChecked;
    private readonly Dictionary<Slide, int> _numbers = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<SlideBase, FieldContext> _contexts = new(ReferenceEqualityComparer.Instance);

    /// <summary>Creates the updater of one save.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="slides">The slides that are saved, in their order.</param>
    /// <param name="clock">The clock of the save (<see cref="SaveOptions.TimeProvider"/>).</param>
    /// <param name="hasNewNumbers">Whether the slides or the first number may differ from those of the source, so that an unedited page can have an outdated number.</param>
    public FieldCacheUpdater(Presentation presentation, IEnumerable<Slide> slides, TimeProvider clock, bool hasNewNumbers)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(slides);
        ArgumentNullException.ThrowIfNull(clock);
        _mode = presentation.TextOptions.FieldCache;
        _clock = clock;
        _isWholeDeckChecked = _mode == FieldCacheUpdate.All || (_mode == FieldCacheUpdate.SlideNumbers && hasNewNumbers);
        int number = presentation.FirstSlideNumber;
        foreach (Slide slide in slides)
        {
            _numbers.Add(slide, number++);
        }
    }

    /// <summary>Returns the text to write for a field of <paramref name="page"/>.</summary>
    /// <param name="page">The page.</param>
    /// <param name="field">The field.</param>
    /// <returns>The value of a field that the options select, else the cached text.</returns>
    public string GetText(SlideBase page, TextField field)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(field);
        FieldKind kind = field.Type.Kind;
        if (_mode == FieldCacheUpdate.None || kind == FieldKind.Unknown || (kind != FieldKind.SlideNumber && _mode != FieldCacheUpdate.All))
        {
            return field.CachedText;
        }

        FieldContext context = GetContext(page);
        return kind == FieldKind.SlideNumber && context.SlideNumber is null && field.CachedText.Length > 0 ? field.CachedText : FieldEvaluator.Evaluate(field, context);
    }

    /// <summary>Tells whether an unedited page has to be written because the cached text of one of its fields is out of date.</summary>
    /// <param name="page">The page.</param>
    /// <returns><see langword="true"/> when the save writes another text for a field than the page has.</returns>
    public bool IsOutdated(SlideBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return _isWholeDeckChecked && Fields(page).Any(field => !string.Equals(GetText(page, field), field.CachedText, StringComparison.Ordinal));
    }

    private static IEnumerable<TextField> Fields(SlideBase page)
    {
        foreach (Shape shape in page.Shapes.Descendants())
        {
            IEnumerable<TextBody> bodies = shape switch
            {
                ITextBodyOwner { TextBody: { } body } => [body],
                Table table => TableText.CellsWithText(table, includeContinuations: true).Select(static cell => cell.TextBody!),
                _ => [],
            };
            foreach (TextField field in bodies.SelectMany(static body => body.Paragraphs).SelectMany(static paragraph => paragraph.Items).OfType<TextField>())
            {
                yield return field;
            }
        }
    }

    private FieldContext GetContext(SlideBase page)
    {
        if (!_contexts.TryGetValue(page, out FieldContext? context))
        {
            Slide? slide = page as Slide ?? page.Parent as Slide;
            context = FieldContext.For(page, _clock) with { SlideNumber = slide is not null && _numbers.TryGetValue(slide, out int number) ? number : null, SlideCount = _numbers.Count };
            _contexts.Add(page, context);
        }

        return context;
    }
}

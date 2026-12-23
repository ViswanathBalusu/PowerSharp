// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Equations;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Unicode;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Themes;

namespace PowerSharp;

/// <summary>What <see cref="PresentationFonts.ReplaceFont"/> rewrites (spec 12 FR-LYT-395).</summary>
public sealed record FontReplacementOptions
{
    /// <summary>
    /// Gets the font slots of runs and theme fonts to rewrite, or <see langword="null"/> for all of them. A bullet names one font for all its
    /// characters, so bullet fonts are rewritten whatever the slots are.
    /// </summary>
    public IReadOnlyList<FontSlot>? Slots { get; init; }

    /// <summary>Gets whether the fonts of the themes and theme overrides, with their fonts per script, are rewritten. The default is <see langword="false"/>.</summary>
    public bool IncludeTheme { get; init; }

    /// <summary>Gets whether the runs and structures of equations are rewritten. The default is <see langword="true"/>.</summary>
    public bool IncludeMath { get; init; } = true;
}

/// <content>Replacing typefaces.</content>
public sealed partial class PresentationFonts
{
    /// <summary>
    /// Rewrites every reference to a typeface in runs, fields, line breaks, paragraph ends, bullets, list styles, master text styles, the default
    /// text style and, as the options say, theme fonts and equations, on slides, layouts, masters, notes and handout (FR-LYT-395). The PANOSE of a
    /// rewritten reference is cleared, because it described the old typeface. Embedded fonts stay as they are.
    /// </summary>
    /// <param name="from">The typeface to replace, compared without regard to case. A theme reference such as <c>+mn-lt</c> is matched only when it is named.</param>
    /// <param name="to">The typeface to write.</param>
    /// <param name="options">What to rewrite, or <see langword="null"/> for the defaults.</param>
    /// <returns>The number of references rewritten.</returns>
    /// <exception cref="ArgumentException">A typeface is <see langword="null"/> or empty, or a slot is not a member of its enumeration.</exception>
    public int ReplaceFont(string from, string to, FontReplacementOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(from);
        ArgumentException.ThrowIfNullOrEmpty(to);
        options ??= new FontReplacementOptions();
        foreach (FontSlot slot in options.Slots ?? [])
        {
            ModelProperty.ThrowIfUndefined(slot, nameof(options));
        }

        var replacer = new FontReplacer(from, to, options);
        replacer.Visit(_presentation);
        return replacer.Count;
    }

    /// <summary>
    /// Applies the rules in order, each to every typeface reference, as <see cref="ReplaceFont"/> with the default options does (FR-LYT-396). The
    /// condition of a rule is not read: every rule replaces, as with <see cref="FontSubstitutionCondition.Always"/>.
    /// </summary>
    /// <param name="rules">The rules; a later rule sees what the earlier ones wrote.</param>
    /// <returns>The number of rewrites of all rules.</returns>
    /// <exception cref="ArgumentNullException">The list or a rule is <see langword="null"/>.</exception>
    public int ReplaceFonts(IReadOnlyList<FontSubstitutionRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if (rules.Any(static rule => rule is null))
        {
            throw new ArgumentNullException(nameof(rules), "A rule is null.");
        }

        return rules.Sum(rule => ReplaceFont(rule.SourceFamily, rule.TargetFamily));
    }
}

// Walks of a presentation or parts of it that rewrite, or only count, what UsedFontsCollector lists.
internal sealed class FontReplacer(string from, string to, FontReplacementOptions options, bool countOnly = false)
{
    private readonly List<object> _changed = [];
    private readonly HashSet<object> _seen = new(ReferenceEqualityComparer.Instance);
    private object? _owner;

    /// <summary>Gets the number of references that were rewritten, or would be.</summary>
    public int Count { get; private set; }

    /// <summary>Gets the text bodies that hold these references, the pages for their styles and themes, and the presentation for the default text style, each once.</summary>
    public IReadOnlyList<object> Changed => _changed;

    /// <summary>Gets whether <see cref="Visit"/> takes a node.</summary>
    public static bool CanVisit(object node)
    {
        return node is Presentation or SlideBase or Shape or TableCell { TextBody: not null } or TextBody or Paragraph { Body: not null };
    }

    /// <summary>Visits the references of a node and of what is below it; a slide has its notes.</summary>
    public void Visit(object node)
    {
        switch (node)
        {
            case Presentation presentation:
                VisitPresentation(presentation);
                break;
            case SlideMaster master:
                VisitMaster(master);
                break;
            case SlideBase page:
                VisitPage(page);
                VisitTheme(ThemeOf(page));
                if (page is Slide { Notes: { } notes })
                {
                    Visit(notes);
                }

                break;
            case Shape shape:
                VisitShape(shape);
                foreach (Shape child in shape is GroupShape group ? group.Shapes.AsEnumerable() : [])
                {
                    Visit(child);
                }

                break;
            case TableCell { TextBody: { } cell }:
                VisitBody(cell);
                break;
            case TextBody body:
                VisitBody(body);
                break;
            case Paragraph { Body: { } owner } paragraph:
                _owner = owner;
                VisitParagraph(paragraph);
                break;
        }
    }

    private void VisitPresentation(Presentation presentation)
    {
        _owner = presentation;
        VisitListStyle(presentation.DefaultTextStyle);
        foreach (Slide slide in presentation.Slides)
        {
            Visit(slide);
        }

        foreach (SlideMaster master in presentation.Masters)
        {
            VisitMaster(master);
            foreach (SlideLayout layout in master.Layouts)
            {
                Visit(layout);
            }
        }

        if (presentation.NotesMaster is { } notesMaster)
        {
            Visit(notesMaster);
        }

        if (presentation.HandoutMaster is { } handout)
        {
            Visit(handout);
        }
    }

    private void VisitMaster(SlideMaster master)
    {
        VisitPage(master);
        VisitListStyle(master.TitleStyle);
        VisitListStyle(master.BodyStyle);
        VisitListStyle(master.OtherStyle);
        VisitTheme(countOnly ? master.ThemeForReading.Fonts : master.Theme.Fonts);
    }

    private FontScheme? ThemeOf(SlideBase page)
    {
        return page switch
        {
            Slide slide => slide.ThemeOverride?.Fonts,
            SlideLayout layout => layout.ThemeOverride?.Fonts,
            NotesSlide notes => notes.ThemeOverride?.Fonts,
            NotesMaster notesMaster => countOnly ? notesMaster.ThemeForReading.Fonts : notesMaster.Theme.Fonts,
            HandoutMaster handout => countOnly ? handout.ThemeForReading.Fonts : handout.Theme.Fonts,
            _ => null,
        };
    }

    // The page is the owner of what follows: its styles and its theme.
    private void VisitPage(SlideBase page)
    {
        foreach (Shape shape in page.Shapes.Shapes.Count > 0 ? page.Shapes.Descendants() : [])
        {
            VisitShape(shape);
        }

        _owner = page;
        if (page is NotesMaster notesMaster)
        {
            VisitListStyle(notesMaster.NotesStyle);
        }
    }

    private void VisitShape(Shape shape)
    {
        if (shape is ITextBodyOwner { TextBody: { } body })
        {
            VisitBody(body);
        }
        else if (shape is Table table)
        {
            foreach (TableCell cell in table.Rows.SelectMany(static row => row.Cells))
            {
                if (cell.TextBody is { } cellBody)
                {
                    VisitBody(cellBody);
                }
            }
        }
    }
    private void VisitBody(TextBody body)
    {
        _owner = body;
        VisitListStyle(body.ListStyle);
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            VisitParagraph(paragraph);
        }
    }

    private void VisitParagraph(Paragraph paragraph)
    {
        VisitParagraphProperties(paragraph.Properties);
        VisitRun(paragraph.EndProperties);
        foreach (InlineItem item in paragraph.Items)
        {
            switch (item)
            {
                case Run run:
                    VisitRun(run.Properties);
                    break;
                case TextField field:
                    VisitRun(field.Properties);
                    break;
                case LineBreak lineBreak:
                    VisitRun(lineBreak.Properties);
                    break;
                case MathItem math when options.IncludeMath:
                    VisitMath(math);
                    break;
            }
        }
    }

    private void VisitListStyle(ListStyle style)
    {
        for (int level = -1; level <= 8; level++)
        {
            if ((level < 0 ? style.DefaultLevel : style.GetLevel(level)) is { } properties)
            {
                VisitParagraphProperties(properties);
            }
        }
    }

    private void VisitParagraphProperties(ParagraphProperties properties)
    {
        VisitRun(properties.DefaultRunPropertiesOrNull);
        if (properties.BulletFont is BulletTypeface.Explicit bullet && Found(bullet.Font.Typeface))
        {
            properties.BulletFont = new BulletTypeface.Explicit(Rewrite(bullet.Font));
        }
    }

    private void VisitRun(RunProperties? properties)
    {
        if (properties is null)
        {
            return;
        }

        if (Selects(FontSlot.Latin) && properties.Latin is { } latin && Found(latin.Typeface))
        {
            properties.Latin = Rewrite(latin);
        }

        if (Selects(FontSlot.EastAsian) && properties.EastAsian is { } eastAsian && Found(eastAsian.Typeface))
        {
            properties.EastAsian = Rewrite(eastAsian);
        }

        if (Selects(FontSlot.ComplexScript) && properties.ComplexScript is { } complex && Found(complex.Typeface))
        {
            properties.ComplexScript = Rewrite(complex);
        }

        if (Selects(FontSlot.Symbol) && properties.Symbol is { } symbol && Found(symbol.Typeface))
        {
            properties.Symbol = Rewrite(symbol);
        }
    }

    // Only the properties that exist are read: MathItem.ApplyFormat would add empty ones.
    private void VisitMath(MathItem math)
    {
        var pending = new Stack<MathNode>(math.Content is MathParagraph paragraph ? paragraph.Zones.SelectMany(static zone => zone.Nodes) : ((MathZone)math.Content).Nodes);
        var arguments = new List<MathArgument>();
        while (pending.Count > 0)
        {
            MathNode node = pending.Pop();
            if (node is MathRun run)
            {
                VisitRun(run.DrawingProperties);
                continue;
            }

            VisitRun(node.ControlPropertiesOrNull);
            arguments.Clear();
            node.CollectArguments(arguments);
            foreach (MathArgument argument in arguments)
            {
                VisitRun(argument.ControlPropertiesOrNull);
                foreach (MathNode child in argument.Nodes)
                {
                    pending.Push(child);
                }
            }
        }
    }

    private void VisitTheme(FontScheme? fonts)
    {
        if (!options.IncludeTheme || fonts is null)
        {
            return;
        }

        foreach (ThemeFontCollection collection in (ReadOnlySpan<ThemeFontCollection>)[fonts.Major, fonts.Minor])
        {
            if (Selects(FontSlot.Latin) && Found(collection.Latin.Typeface))
            {
                collection.Latin = Rewrite(collection.Latin);
            }

            if (Selects(FontSlot.EastAsian) && Found(collection.EastAsian.Typeface))
            {
                collection.EastAsian = Rewrite(collection.EastAsian);
            }

            if (Selects(FontSlot.ComplexScript) && Found(collection.ComplexScript.Typeface))
            {
                collection.ComplexScript = Rewrite(collection.ComplexScript);
            }

            // The fonts per script stand in for the East Asian and complex script fonts.
            if (Selects(FontSlot.EastAsian) || Selects(FontSlot.ComplexScript))
            {
                foreach (ScriptFont font in collection.Scripts.Where(font => Found(font.Typeface)).ToArray())
                {
                    collection.SetScriptFont(font.Script, to);
                }
            }
        }
    }

    private bool Selects(FontSlot slot)
    {
        return options.Slots is null || options.Slots.Contains(slot);
    }

    // Counts a reference to the typeface; true when it is to be rewritten.
    private bool Found(string typeface)
    {
        if (!string.Equals(typeface, from, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        Count++;
        if (_owner is not null && _seen.Add(_owner))
        {
            _changed.Add(_owner);
        }

        return !countOnly;
    }

    private TextFont Rewrite(TextFont font)
    {
        return font with { Typeface = to, Panose = null };
    }

    private ThemeFont Rewrite(ThemeFont font)
    {
        return font with { Typeface = to, Panose = null };
    }
}

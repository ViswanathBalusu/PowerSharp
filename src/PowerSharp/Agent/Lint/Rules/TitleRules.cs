// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using PowerSharp.AgentInterface.Lint.Shapes;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// The lint rules about titles and placeholders (spec 38 section 7, T38.04.02): <c>PSL3801</c> slides without a title, <c>PSL3802</c>
/// empty placeholders left on a slide and <c>PSL3803</c> slides that share a title. <see cref="All"/> is what
/// <see cref="CoreLintModule"/> registers.
/// </summary>
/// <remarks>
/// <para>
/// <b>The title of a slide</b> is the first placeholder of type <c>title</c> or <c>ctrTitle</c> in paint order, at any depth, as
/// <c>SlideBase.GetTitle</c> (FR-DOM-007) and the <c>title</c> field of the outline view define it. A later title placeholder does not stand in
/// for an empty first one. A slide is not asked what its layout offers: a slide of a layout without a title is as hard to navigate and to
/// read aloud as any other, so it is reported too. The fix there is another layout, and which one is the author's choice.
/// </para>
/// <para>
/// <b>Text counts</b> when it holds a character that is not white space: a run or the cached text of a field with such a character, or a
/// math or preserved item (which stands for content the model cannot read). White space is <see cref="char.IsWhiteSpace(char)"/> plus the
/// zero-width characters U+200B, U+2060 and U+FEFF. A line break is white space. A field counts through its cached text, so a placeholder that
/// holds only a slide number field with the text <c>7</c> has text, and one whose field has no cached text does not (nothing is stored that
/// a reader could show).
/// </para>
/// <para>
/// <b>Empty placeholders</b> (PSL3802) are the placeholders of auto shapes and text boxes (a <c>p:sp</c>, which is what a placeholder is
/// until it is filled with a picture, table, chart or other graphic) without text. Pictures, tables, charts, SmartArt, media, OLE objects
/// and every other kind in a placeholder are content, and so are date, footer, slide number and header placeholders: they are empty or
/// not as the header and footer settings say, and rendering draws no empty placeholder (FR-SCN-044), so formatting of an empty one does not
/// make it content.
/// </para>
/// <para>
/// <b>Duplicate titles</b> (PSL3803) compare the text of the titles ordinally and ignoring case (<see cref="StringComparison.OrdinalIgnoreCase"/>,
/// independent of the culture of the process), with every run of white space, line and paragraph breaks included, taken as one space and
/// the ends trimmed; Unicode normalization is not applied. Slides without title text, and titles that are only math, are not compared. Hidden
/// slides take part. The first slide in show order that uses a title is the original; each later slide with the same title gets a finding.
/// </para>
/// <para>
/// <b>Suggested operations:</b> an empty placeholder is deleted with <c>deleteElement</c> (FR-AIX-052), which needs no text and changes nothing
/// that a reader sees; the message names filling it as the other fix. Two get no suggestion: a title, because without its placeholder the
/// slide would only be harder to give a title, and a shape whose lock forbids selecting it, because the operation would be refused. PSL3801 and
/// PSL3803 are not mechanical: the text of a title is the author's.
/// </para>
/// </remarks>
internal static class TitleRules
{
    /// <summary>Gets the rules of this file.</summary>
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [new MissingTitleRule(), new EmptyPlaceholderRule(), new DuplicateTitleRule()]);

    /// <summary>Finds the title placeholder of a slide: the first <c>title</c> or <c>ctrTitle</c> in paint order.</summary>
    /// <param name="slide">The slide.</param>
    /// <returns>The shape, or <see langword="null"/> when the slide has none.</returns>
    internal static Shape? FindTitle(Slide slide)
    {
        return slide.FindTitleShape();
    }

    /// <summary>Returns the text body of a shape, or <see langword="null"/> when the shape cannot hold text or has none.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The body.</returns>
    internal static TextBody? BodyOf(Shape shape)
    {
        return (shape as ITextBodyOwner)?.TextBody;
    }

    /// <summary>Tells whether a text body has text in the sense of the remarks of <see cref="TitleRules"/>.</summary>
    /// <param name="body">The body, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    internal static bool HasText(TextBody? body)
    {
        if (body is null)
        {
            return false;
        }

        foreach (Paragraph paragraph in body.Paragraphs)
        {
            foreach (InlineItem item in paragraph.Items)
            {
                switch (item)
                {
                    case Run run when HasVisibleCharacter(run.Text):
                    case TextField field when HasVisibleCharacter(field.CachedText):
                    case MathItem:
                    case PreservedInline:
                        return true;
                    default:
                        break;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Returns the text of a title for comparison: white space of any run, line break or paragraph break taken as one space, trimmed, math
    /// and preserved items as U+FFFC.
    /// </summary>
    /// <param name="body">The body of the title placeholder, or <see langword="null"/>.</param>
    /// <returns>The text, or <see langword="null"/> when there is no body or it holds no character besides white space and U+FFFC.</returns>
    internal static string? ComparableText(TextBody? body)
    {
        if (body is null)
        {
            return null;
        }

        var builder = new StringBuilder();
        bool pendingSpace = false;
        bool hasText = false;
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            pendingSpace = builder.Length > 0;
            foreach (InlineItem item in paragraph.Items)
            {
                switch (item)
                {
                    case Run run:
                        Append(builder, run.Text, ref pendingSpace, ref hasText);
                        break;
                    case TextField field:
                        Append(builder, field.CachedText, ref pendingSpace, ref hasText);
                        break;
                    case LineBreak:
                        pendingSpace = builder.Length > 0;
                        break;
                    default:
                        // Math and preserved content: something is there, but nothing a title can be compared by.
                        Append(builder, "\uFFFC", ref pendingSpace, ref hasText, isText: false);
                        break;
                }
            }
        }

        return hasText ? builder.ToString() : null;
    }

    private static void Append(StringBuilder builder, string text, ref bool pendingSpace, ref bool hasText, bool isText = true)
    {
        foreach (char c in text)
        {
            if (IsBlank(c))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                _ = builder.Append(' ');
                pendingSpace = false;
            }

            _ = builder.Append(c);
            hasText |= isText;
        }
    }

    private static bool HasVisibleCharacter(string text)
    {
        foreach (char c in text)
        {
            if (!IsBlank(c))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsBlank(char c)
    {
        return char.IsWhiteSpace(c) || c is '\u200B' or '\u2060' or '\uFEFF';
    }
}

/// <summary>PSL3801: the slide has no title text, because it has no title placeholder or the first one is empty.</summary>
internal sealed class MissingTitleRule : ILintRule
{
    private static readonly Lazy<LintRuleDescriptor> s_descriptor = new(static () => new LintRuleDescriptor("PSL3801", LintRuleTarget.Slide));

    /// <inheritdoc/>
    public LintRuleDescriptor Descriptor => s_descriptor.Value;

    /// <inheritdoc/>
    public void Check(LintContext context)
    {
        Slide slide = context.Slide;
        var target = ElementRef.Of(slide);
        if (!context.IsInScope(target))
        {
            return;
        }

        Shape? title = TitleRules.FindTitle(slide);
        if (title is null)
        {
            context.Report(target, "The slide has no title placeholder. Use a layout that has a title, and fill it with the slide title.");
        }
        else if (!TitleRules.HasText(TitleRules.BodyOf(title)))
        {
            context.Report(
                target,
                "The title placeholder {titlePlaceholder} has no text. Fill it with the slide title.",
                [new LintValue("titlePlaceholder", ElementRef.Of(title).ToString())]);
        }
    }
}

/// <summary>PSL3802: a placeholder of the slide that holds no content.</summary>
internal sealed class EmptyPlaceholderRule : ILintRule
{
    private static readonly Lazy<LintRuleDescriptor> s_descriptor = new(static () => new LintRuleDescriptor("PSL3802", LintRuleTarget.Slide));

    /// <inheritdoc/>
    public LintRuleDescriptor Descriptor => s_descriptor.Value;

    /// <inheritdoc/>
    public void Check(LintContext context)
    {
        foreach (Shape shape in context.Slide.Shapes.Descendants())
        {
            if (shape.Placeholder is not { } marker || !CanBeLeftEmpty(marker.Type) || shape.Kind is not (ShapeKind.AutoShape or ShapeKind.TextBox))
            {
                continue;
            }

            if (TitleRules.HasText(TitleRules.BodyOf(shape)))
            {
                continue;
            }

            var target = ElementRef.Of(shape);
            if (!context.IsInScope(target))
            {
                continue;
            }

            bool isTitle = marker.Type is PlaceholderType.Title or PlaceholderType.CenteredTitle;
            string detail = isTitle
                ? "The {placeholderType} placeholder (index {index}) has no text. Fill it with the slide title: deleting it would leave the slide without a title."
                : "The {placeholderType} placeholder (index {index}) has no content. Fill it, or delete it if the slide does not need it.";
            context.Report(
                target,
                detail,
                [
                    new LintValue("placeholderType", marker.TypeToken is { Length: > 0 } token ? token : "unknown"),
                    new LintValue("index", marker.EffectiveIndex),
                ],
                isTitle || ShapeRules.IsLocked(shape, ShapeLockFlags.Select) ? null : [new DeleteElementOperation { Targets = [target.ToString()] }]);
        }
    }

    // The singletons that the header and footer settings add and remove are not left behind by the author.
    private static bool CanBeLeftEmpty(PlaceholderType type)
    {
        return type is not (PlaceholderType.DateTime or PlaceholderType.SlideNumber or PlaceholderType.Footer or PlaceholderType.Header or PlaceholderType.SlideImage);
    }
}

/// <summary>PSL3803: a slide whose title an earlier slide of the deck already uses.</summary>
internal sealed class DuplicateTitleRule : ILintRule
{
    private static readonly Lazy<LintRuleDescriptor> s_descriptor = new(static () => new LintRuleDescriptor("PSL3803", LintRuleTarget.Deck));

    /// <inheritdoc/>
    public LintRuleDescriptor Descriptor => s_descriptor.Value;

    /// <inheritdoc/>
    public void Check(LintContext context)
    {
        Slide[] slides = [.. context.Presentation.Slides];
        string?[] titles = new string?[slides.Length];
        var uses = new Dictionary<string, (int First, int Count)>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < slides.Length; i++)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (TitleRules.FindTitle(slides[i]) is not { } placeholder || TitleRules.ComparableText(TitleRules.BodyOf(placeholder)) is not { } text)
            {
                continue;
            }

            titles[i] = text;
            ref (int First, int Count) use = ref CollectionsMarshal.GetValueRefOrAddDefault(uses, text, out bool exists);
            use = exists ? (use.First, use.Count + 1) : (i, 1);
        }

        for (int i = 0; i < slides.Length; i++)
        {
            if (titles[i] is not { } title)
            {
                continue;
            }

            (int first, int count) = uses[title];
            if (first == i)
            {
                continue;
            }

            context.CancellationToken.ThrowIfCancellationRequested();
            var target = ElementRef.Of(slides[i]);
            if (!context.IsInScope(target))
            {
                continue;
            }

            context.Report(
                target,
                "The title '{title}' is also the title of the slide at position {firstPosition}, which comes first; {slidesWithTitle} slides share it. Give the slide a title that tells it apart.",
                [
                    new LintValue("title", title),
                    new LintValue("position", i + 1),
                    new LintValue("firstPosition", first + 1),
                    new LintValue("firstSlide", ElementRef.Of(slides[first]).ToString()),
                    new LintValue("slidesWithTitle", count),
                ]);
        }
    }
}

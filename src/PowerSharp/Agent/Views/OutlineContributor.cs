// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The contributors of the <see cref="DetailLevel.Outline"/> fields of the deck, its sections and its slides (spec 38 section 5.1,
/// FR-AIX-010), with the names and shapes of spec 07 section 12.1. <see cref="DeckViewContributors.Default"/> registers them first.
/// </summary>
/// <remarks>
/// <para>The fields, in the order a node writes them (value fields first, so deck-level data precedes the slides, FR-AIX-112):</para>
/// <list type="bullet">
/// <item><description>
/// Deck: <c>title</c> (the core title, else the title of the first slide that the hidden filter keeps; omitted when both are empty),
/// <c>slideSize</c> {<c>widthEmu</c>, <c>heightEmu</c>, <c>preset</c>, <c>orientation</c>}, <c>slideCount</c> (every slide of the deck,
/// hidden ones included, so that the <c>index</c> of the slides stays meaningful when the view leaves some out), <c>firstSlideNumber</c>,
/// then the child nodes <c>sections</c> (omitted when the deck has none or none is in scope) and <c>slides</c> in show order.
/// </description></item>
/// <item><description>
/// Section (ref <c>section:&lt;RefNumber&gt;</c>): <c>name</c> and <c>slideRefs</c>, the refs of its slides that the hidden filter keeps.
/// </description></item>
/// <item><description>
/// Slide: <c>index</c> (zero-based), <c>number</c>, <c>title</c> (the agent text of the first title or centred-title placeholder in
/// the shape tree; omitted when the slide has none), <c>hidden</c>, <c>section</c> (the ref of its section; omitted when the deck has no
/// sections) and <c>commentCount</c> (top-level comments; replies are not counted).
/// </description></item>
/// </list>
/// <para>
/// The <c>layout</c> {ref, name, type} and <c>hasNotes</c> fields of spec 07 section 12.1 need the slide's layout binding and notes slide,
/// which the document model does not hold yet (T07.09.04, T07.11.01); they are added here when it does.
/// </para>
/// </remarks>
internal static class OutlineContributor
{
    /// <summary>Gets the contributors in registration order: deck, section, slide.</summary>
    internal static IDeckViewContributor[] All { get; } = [new DeckContributor(), new SectionContributor(), new SlideContributor()];

    /// <summary>Returns the title text of a slide: the text of its first title placeholder on one line, at most 200 characters (spec 11 section 12.1).</summary>
    /// <param name="slide">The slide.</param>
    /// <returns>The text, empty for a title placeholder without text, or <see langword="null"/> when the slide has no title placeholder.</returns>
    internal static string? TitleOf(Slide slide)
    {
        return slide.FindTitleShape() switch
        {
            null => null,
            ITextBodyOwner { TextBody: { } body } => TextViewBuilder.TitleOf(body),
            _ => string.Empty,
        };
    }

    /// <summary>Tells whether the hidden filter of the options keeps a slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="options">The options.</param>
    /// <returns><see langword="true"/> when the slide is shown or hidden slides are described.</returns>
    internal static bool Keeps(Slide slide, DescribeOptions options)
    {
        return options.IncludeHidden || !slide.Hidden;
    }

    /// <summary>Returns the canonical ref of a section: <c>section:&lt;RefNumber&gt;</c> (spec 07 section 12.2).</summary>
    /// <param name="section">The section.</param>
    /// <returns>The ref.</returns>
    internal static ElementRef RefOf(Section section)
    {
        return new ElementRef(RefScope.Section((uint)section.RefNumber));
    }

    /// <summary>Returns the token of a slide size preset: its member name in camelCase.</summary>
    /// <param name="preset">The preset.</param>
    /// <returns>The token.</returns>
    internal static string PresetToken(SlideSizePreset preset)
    {
        return preset switch
        {
            SlideSizePreset.Screen4x3 => "screen4x3",
            SlideSizePreset.Letter => "letter",
            SlideSizePreset.A4 => "a4",
            SlideSizePreset.Slide35mm => "slide35mm",
            SlideSizePreset.Overhead => "overhead",
            SlideSizePreset.Banner => "banner",
            SlideSizePreset.Ledger => "ledger",
            SlideSizePreset.A3 => "a3",
            SlideSizePreset.B4Iso => "b4Iso",
            SlideSizePreset.B5Iso => "b5Iso",
            SlideSizePreset.B4Jis => "b4Jis",
            SlideSizePreset.B5Jis => "b5Jis",
            SlideSizePreset.HagakiCard => "hagakiCard",
            SlideSizePreset.Screen16x9 => "screen16x9",
            SlideSizePreset.Screen16x10 => "screen16x10",
            SlideSizePreset.Widescreen => "widescreen",
            _ => "custom",
        };
    }

    /// <summary>The deck fields.</summary>
    private sealed class DeckContributor : DeckViewContributor<Presentation>
    {
        private static readonly DeckViewField s_title = new("title", DetailLevel.Outline, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_slideSize = new("slideSize", DetailLevel.Outline);
        private static readonly DeckViewField s_slideCount = new("slideCount", DetailLevel.Outline);
        private static readonly DeckViewField s_firstSlideNumber = new("firstSlideNumber", DetailLevel.Outline);
        private static readonly DeckViewField s_sections = new("sections", DetailLevel.Outline, DeckViewFieldKind.Nodes);
        private static readonly DeckViewField s_slides = new("slides", DetailLevel.Outline, DeckViewFieldKind.Nodes);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_title, s_slideSize, s_slideCount, s_firstSlideNumber, s_sections, s_slides];

        protected override void ContributeCore(Presentation node, DeckViewNodeBuilder builder)
        {
            if (DeckTitle(node, builder.Options) is { Length: > 0 } title)
            {
                _ = builder.Set(s_title, DeckViewValue.FromText(title));
            }

            SlideSize size = node.SlideSize;
            DeckViewValue width = ValueRendering.LengthOf(size.Width);
            DeckViewValue height = ValueRendering.LengthOf(size.Height);
            string preset = PresetToken(size.Preset);
            string orientation = size.Orientation == SlideOrientation.Portrait ? "portrait" : "landscape";
            _ = builder.Set(
                s_slideSize,
                DeckViewValue.FromObject(new DeckViewObject(
                [
                    new("widthEmu", width),
                    new("heightEmu", height),
                    new("preset", DeckViewValue.FromToken(preset)),
                    new("orientation", DeckViewValue.FromToken(orientation)),
                ])).WithPromptText(width.PromptText + " x " + height.PromptText + " " + preset + " " + orientation));
            _ = builder.Set(s_slideCount, DeckViewValue.FromInteger(node.Slides.Count));
            _ = builder.Set(s_firstSlideNumber, DeckViewValue.FromInteger(node.FirstSlideNumber));

            if (node.SectionsOrNull is { Count: > 0 } sections)
            {
                foreach (Section section in sections)
                {
                    _ = builder.AddChild(s_sections, section, RefOf(section));
                }
            }

            _ = builder.AddChildren(s_slides, node.Slides);
        }

        // The core title, else the title of the first slide that the hidden filter keeps (spec 07 section 12.1).
        private static string? DeckTitle(Presentation presentation, DescribeOptions options)
        {
            if (presentation.ExistingProperties?.Core.Title is { Length: > 0 } core)
            {
                return core;
            }

            foreach (Slide slide in presentation.Slides)
            {
                if (Keeps(slide, options))
                {
                    return TitleOf(slide);
                }
            }

            return null;
        }
    }

    /// <summary>The section fields.</summary>
    private sealed class SectionContributor : DeckViewContributor<Section>
    {
        private static readonly DeckViewField s_name = new("name", DetailLevel.Outline, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_slideRefs = new("slideRefs", DetailLevel.Outline);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_name, s_slideRefs];

        protected override void ContributeCore(Section node, DeckViewNodeBuilder builder)
        {
            _ = builder.Set(s_name, DeckViewValue.FromText(node.Name));
            var refs = new List<DeckViewValue>(node.Slides.Count);
            foreach (Slide slide in node.Slides)
            {
                if (Keeps(slide, builder.Options) && builder.TryGetRef(slide, out ElementRef? reference))
                {
                    refs.Add(DeckViewValue.FromRef(reference));
                }
            }

            _ = builder.Set(s_slideRefs, DeckViewValue.FromArray(refs));
        }
    }

    /// <summary>The slide fields.</summary>
    private sealed class SlideContributor : DeckViewContributor<Slide>
    {
        private static readonly DeckViewField s_index = new("index", DetailLevel.Outline);
        private static readonly DeckViewField s_number = new("number", DetailLevel.Outline);
        private static readonly DeckViewField s_title = new("title", DetailLevel.Outline, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_hidden = new("hidden", DetailLevel.Outline);
        private static readonly DeckViewField s_section = new("section", DetailLevel.Outline);
        private static readonly DeckViewField s_commentCount = new("commentCount", DetailLevel.Outline);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_index, s_number, s_title, s_hidden, s_section, s_commentCount];

        protected override void ContributeCore(Slide node, DeckViewNodeBuilder builder)
        {
            _ = builder.Set(s_index, DeckViewValue.FromInteger(node.Index));
            _ = builder.Set(s_number, DeckViewValue.FromInteger(node.Number));
            if (TitleOf(node) is { } title)
            {
                _ = builder.Set(s_title, DeckViewValue.FromText(title));
            }

            _ = builder.Set(s_hidden, DeckViewValue.FromBoolean(node.Hidden));
            if (node.Section is { } section)
            {
                _ = builder.Set(s_section, DeckViewValue.FromRef(RefOf(section)));
            }

            _ = builder.Set(s_commentCount, DeckViewValue.FromInteger(node.CommentsOrNull?.Count ?? 0));
        }
    }
}

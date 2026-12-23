// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The fields of the document model (spec 07 section 12.1, FR-DOM-400) that no other contributor gives: the layout of a slide and whether it has notes; notes, links and
/// properties; the header and footer state and the tree of masters and layouts; authors, settings and custom shows.
/// </summary>
/// <remarks>
/// What is at its default is left out: a horizontal orientation, the full size of a placeholder, a setting that the file does not state, an empty list. Text of the
/// document goes only into values of kind text, which the writers escape (spec 38 section 5.4).
/// </remarks>
internal static class DocumentModelViewBuilder
{
    /// <summary>Gets the contributors.</summary>
    internal static IDeckViewContributor[] All { get; } =
        [new DeckContributor(), new SlideContributor(), new MasterContributor(), new LayoutTreeContributor(), new CreationIdContributor()];

    /// <summary>Adds the members of <c>placeholder</c> that say how the shape inherits.</summary>
    /// <param name="members">The members.</param>
    /// <param name="shape">The placeholder shape.</param>
    /// <param name="placeholder">Its marker.</param>
    /// <param name="builder">The builder.</param>
    internal static void AddBinding(List<KeyValuePair<string, DeckViewValue>> members, Shape shape, Placeholder placeholder, DeckViewNodeBuilder builder)
    {
        if (placeholder.Orientation == PlaceholderOrientation.Vertical)
        {
            members.Add(new("orientation", DeckViewValue.FromToken("vertical")));
        }

        if (placeholder.Size != PlaceholderSize.Full)
        {
            members.Add(new("size", Token(placeholder.Size)));
        }

        PlaceholderBinding binding = shape.ExplainPlaceholderBinding();
        if (builder.TryGetRef(binding.Parent, out ElementRef? parent))
        {
            members.Add(new("parentRef", DeckViewValue.FromRef(parent)));
        }

        members.Add(new("bindingRule", Token(binding.Rule)));
    }

    private static DeckViewValue Token<TEnum>(TEnum value)
        where TEnum : struct, Enum
    {
        return DeckViewValue.FromToken(JsonNamingPolicy.CamelCase.ConvertName(value.ToString()));
    }

    // A type that is not known keeps the file's own text, which a token must not carry; a TemplateView says unknown too.
    private static DeckViewValue TypeToken(SlideLayout layout)
    {
        return DeckViewValue.FromToken(layout.LayoutType == SlideLayoutType.Unknown ? "unknown" : layout.LayoutTypeToken);
    }

    private static DeckViewValue SlideRefs(IEnumerable<Slide> slides, DeckViewNodeBuilder builder)
    {
        var refs = new List<DeckViewValue>();
        foreach (Slide slide in slides)
        {
            if (OutlineContributor.Keeps(slide, builder.Options) && builder.TryGetRef(slide, out ElementRef? reference))
            {
                refs.Add(DeckViewValue.FromRef(reference));
            }
        }

        return DeckViewValue.FromArray(refs);
    }

    // The members of an object that have a value.
    private sealed class Members
    {
        private readonly List<KeyValuePair<string, DeckViewValue>> _items = [];

        internal Members Text(string name, string? value)
        {
            return string.IsNullOrEmpty(value) ? this : Add(name, DeckViewValue.FromText(value));
        }

        internal Members Flag(string name, bool? value)
        {
            return value is { } given ? Add(name, DeckViewValue.FromBoolean(given)) : this;
        }

        internal Members Number(string name, long? value)
        {
            return value is { } given ? Add(name, DeckViewValue.FromInteger(given)) : this;
        }

        internal Members Token<TEnum>(string name, TEnum? value)
            where TEnum : struct, Enum
        {
            return value is { } given ? Add(name, DocumentModelViewBuilder.Token(given)) : this;
        }

        internal Members Add(string name, DeckViewValue value)
        {
            _items.Add(new(name, value));
            return this;
        }

        internal DeckViewValue ToValue()
        {
            return DeckViewValue.FromObject(new DeckViewObject(_items));
        }

        internal void SetOn(DeckViewNodeBuilder builder, DeckViewField field)
        {
            if (_items.Count > 0)
            {
                _ = builder.Set(field, ToValue());
            }
        }
    }

    private sealed class DeckContributor : DeckViewContributor<Presentation>
    {
        private static readonly DeckViewField s_properties = new("properties", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_customProperties = new("customProperties", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_masters = new("masters", DetailLevel.Layout, DeckViewFieldKind.Nodes);
        private static readonly DeckViewField s_commentAuthors = new("commentAuthors", DetailLevel.Full, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_extendedProperties = new("extendedProperties", DetailLevel.Full, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_viewProperties = new("viewProperties", DetailLevel.Full);
        private static readonly DeckViewField s_slideShow = new("slideShow", DetailLevel.Full);
        private static readonly DeckViewField s_customShows = new("customShows", DetailLevel.Full, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_print = new("print", DetailLevel.Full);
        private static readonly DeckViewField s_photoAlbum = new("photoAlbum", DetailLevel.Full);

        public override IReadOnlyList<DeckViewField> Fields { get; } =
        [
            s_properties, s_customProperties, s_masters, s_commentAuthors, s_extendedProperties, s_viewProperties, s_slideShow, s_customShows, s_print, s_photoAlbum,
        ];

        protected override void ContributeCore(Presentation node, DeckViewNodeBuilder builder)
        {
            if (node.ExistingProperties is { } properties)
            {
                CoreProperties core = properties.Core;
                new Members().Text("title", core.Title).Text("subject", core.Subject).Text("author", core.Creator).Text("keywords", core.Keywords).Text("category", core.Category)
                    .Text("description", core.Description).SetOn(builder, s_properties);
                if (properties.Custom.Count > 0)
                {
                    _ = builder.Set(s_customProperties, DeckViewValue.FromArray(properties.Custom.Select(Property)));
                }
            }

            foreach (SlideMaster master in node.Masters)
            {
                _ = builder.AddChild(s_masters, master);
            }

            if (builder.Detail >= DetailLevel.Full)
            {
                Settings(node, builder);
            }
        }

        private static DeckViewValue Property(CustomProperty property)
        {
            PropertyValue value = property.Value;
            Members members = new Members().Add("name", DeckViewValue.FromText(property.Name)).Token<PropertyValueKind>("type", value.Kind);
            if (value.TryGet(out string? text))
            {
                return members.Add("value", DeckViewValue.FromText(text)).ToValue();
            }

            if (value.TryGet(out bool flag))
            {
                return members.Flag("value", flag).ToValue();
            }

            if (value.TryGet(out DateTimeOffset time))
            {
                return members.Add("value", DeckViewValue.FromToken(ContentContributor.TimeToken(time))).ToValue();
            }

            if (value.TryGet(out int number))
            {
                return members.Number("value", number).ToValue();
            }

            if (value.TryGet(out long big))
            {
                return members.Number("value", big).ToValue();
            }

            if (value.TryGet(out double real) && double.IsFinite(real))
            {
                return members.Add("value", DeckViewValue.FromNumber(real)).ToValue();
            }

            // The other kinds have no JSON form that says the same; type tells what is there.
            return value.TryGet(out ReadOnlyMemory<byte> blob) ? members.Number("bytes", blob.Length).ToValue() : members.ToValue();
        }

        private static void Settings(Presentation node, DeckViewNodeBuilder builder)
        {
            if (node.CommentAuthorsOrNull is { Count: > 0 } authors)
            {
                _ = builder.Set(s_commentAuthors, DeckViewValue.FromArray(authors.Select(static author =>
                    new Members().Add("name", DeckViewValue.FromText(author.Name)).Text("initials", author.Initials).Text("userId", author.UserId).Text("providerId", author.ProviderId)
                        .Number("comments", author.Comments.Count).ToValue())));
            }

            if (node.ExistingProperties?.Extended is { } extended)
            {
                new Members().Text("application", extended.Application).Text("appVersion", extended.AppVersion).Text("company", extended.Company).Text("manager", extended.Manager)
                    .Text("template", extended.Template).Text("presentationFormat", extended.PresentationFormat).Text("hyperlinkBase", extended.HyperlinkBase)
                    .Number("totalEditingMinutes", extended.TotalEditingTime is { } time ? (long)time.TotalMinutes : null).SetOn(builder, s_extendedProperties);
            }

            ViewProperties view = node.ViewPropertiesForReading;
            Members viewMembers = new Members().Token<ViewType>("lastView", view.LastView == ViewType.NotDefined ? null : view.LastView).Flag("showComments", view.ShowComments);
            if (view.GridSpacing is { } grid)
            {
                _ = viewMembers.Add("gridSpacing", new Members().Number("cx", grid.Width.Emu).Number("cy", grid.Height.Emu).ToValue());
            }

            viewMembers.SetOn(builder, s_viewProperties);

            SlideShowSettings show = node.SlideShowForReading;
            Members showMembers = new Members().Token<SlideShowMode>("mode", show.Mode == SlideShowMode.Presenter ? null : show.Mode).Flag("loop", show.Loop).Flag("showNarration", show.ShowNarration)
                .Flag("showAnimation", show.ShowAnimation).Flag("useTimings", show.UseTimings).Flag("showMediaControls", show.ShowMediaControls).Flag("showScrollbar", show.ShowScrollbar)
                .Number("kioskRestartMs", show.KioskRestart is { } restart ? (long)restart.TotalMilliseconds : null);
            _ = show.Range.Kind switch
            {
                SlideShowRangeKind.Slides => showMembers.Number("from", show.Range.Start).Number("to", show.Range.End),
                SlideShowRangeKind.CustomShow => showMembers.Number("customShow", show.Range.Show?.Id),
                _ => showMembers,
            };
            showMembers.SetOn(builder, s_slideShow);

            if (node.CustomShowsOrNull is { Count: > 0 } shows)
            {
                _ = builder.Set(s_customShows, DeckViewValue.FromArray(shows.Select(custom =>
                    new Members().Number("id", custom.Id).Add("name", DeckViewValue.FromText(custom.Name)).Add("slideRefs", SlideRefs(custom.Slides, builder)).ToValue())));
            }

            PrintSettings print = node.PrintForReading;
            new Members().Token("what", print.What).Token("colorMode", print.ColorMode).Flag("hiddenSlides", print.PrintHiddenSlides).Flag("scaleToFitPaper", print.ScaleToFitPaper)
                .Flag("frameSlides", print.FrameSlides).SetOn(builder, s_print);
            if (node.PhotoAlbum is { } album)
            {
                _ = builder.Set(
                    s_photoAlbum,
                    new Members().Flag("blackAndWhite", album.BlackAndWhite).Flag("showCaptions", album.ShowCaptions).Token("layout", album.Layout).Token("frameShape", album.FrameShape).ToValue());
            }
        }
    }

    private sealed class SlideContributor : DeckViewContributor<Slide>
    {
        private static readonly DeckViewField s_layout = new("layout", DetailLevel.Outline, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_hasNotes = new("hasNotes", DetailLevel.Outline);
        private static readonly DeckViewField s_notes = new("notes", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_hyperlinks = new("hyperlinks", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_headerFooter = new("headerFooter", DetailLevel.Layout, DeckViewFieldKind.DocumentText);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_layout, s_hasNotes, s_notes, s_hyperlinks, s_headerFooter];

        protected override void ContributeCore(Slide node, DeckViewNodeBuilder builder)
        {
            if (node.Layout is { } layout && builder.TryGetRef(layout, out ElementRef? layoutRef))
            {
                _ = builder.Set(
                    s_layout,
                    new Members().Add("ref", DeckViewValue.FromRef(layoutRef)).Add("name", DeckViewValue.FromText(layout.Name ?? string.Empty)).Add("type", TypeToken(layout))
                        .ToValue());
            }

            _ = builder.Set(s_hasNotes, DeckViewValue.FromBoolean(node.Notes is not null));
            if (builder.Includes(s_notes))
            {
                if (node.Notes is { Text: { Length: > 0 } text } notes && builder.TryGetRef(notes, out ElementRef? notesRef) && builder.Keeps(notes, notesRef))
                {
                    _ = builder.Set(s_notes, DeckViewValue.FromText(text));
                }

                Links(node, builder);
            }

            if (builder.Includes(s_headerFooter))
            {
                // A view of its own: the property would cache one in the slide, and reading a deck must leave its model alone.
                HeaderFooter(new SlideHeaderFooter(node), builder);
            }
        }

        private static void Links(Slide node, DeckViewNodeBuilder builder)
        {
            var links = new List<DeckViewValue>();
            foreach (HyperlinkUse use in node.Hyperlinks)
            {
                if ((!builder.Options.IncludeHidden && IsHidden(use.Container)) || use.ContainerRef is not { } container
                    || !ElementRef.TryParse(container, out ElementRef? source) || !builder.Keeps(use.Container, source))
                {
                    continue;
                }

                var members = new List<KeyValuePair<string, DeckViewValue>> { new("sourceRef", DeckViewValue.FromRef(source)), new("trigger", Token(use.Trigger)) };
                members.AddRange(ContentContributor.Summarize(use.Value, builder).AsObject().Members);
                links.Add(DeckViewValue.FromObject(new DeckViewObject(members)));
            }

            if (links.Count > 0)
            {
                _ = builder.Set(s_hyperlinks, DeckViewValue.FromArray(links));
            }
        }

        private static bool IsHidden(ModelNode container)
        {
            for (ModelNode? current = container; current is not null and not SlideBase; current = current.Parent)
            {
                if (current is Shape { IsHidden: true })
                {
                    return true;
                }
            }

            return false;
        }

        private static void HeaderFooter(SlideHeaderFooter state, DeckViewNodeBuilder builder)
        {
            Members members = new Members().Text("footer", state.FooterText);
            if (state.IsSlideNumberVisible)
            {
                _ = members.Flag("slideNumber", true);
            }

            if (state.DateTime is { } time)
            {
                _ = members.Add(
                    "dateTime",
                    (time.Field is { } field ? new Members().Text("field", field.Token).Text("language", time.Language) : new Members().Add("text", DeckViewValue.FromText(time.Text))).ToValue());
            }

            members.SetOn(builder, s_headerFooter);
        }
    }

    private sealed class MasterContributor : DeckViewContributor<SlideMaster>
    {
        private static readonly DeckViewField s_name = new("name", DetailLevel.Layout, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_layouts = new("layouts", DetailLevel.Layout, DeckViewFieldKind.Nodes);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_name, s_layouts];

        protected override void ContributeCore(SlideMaster node, DeckViewNodeBuilder builder)
        {
            _ = builder.Set(s_name, DeckViewValue.FromText(node.Name ?? string.Empty));
            _ = builder.AddChildren(s_layouts, node.Layouts);
        }
    }

    private sealed class LayoutTreeContributor : DeckViewContributor<SlideLayout>
    {
        private static readonly DeckViewField s_name = new("name", DetailLevel.Layout, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_type = new("type", DetailLevel.Layout);
        private static readonly DeckViewField s_placeholders = new("placeholders", DetailLevel.Layout, DeckViewFieldKind.DocumentText);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_name, s_type, s_placeholders];

        protected override void ContributeCore(SlideLayout node, DeckViewNodeBuilder builder)
        {
            _ = builder.Set(s_name, DeckViewValue.FromText(node.Name ?? string.Empty));
            _ = builder.Set(s_type, TypeToken(node));
            _ = builder.Set(s_placeholders, DeckViewValue.FromArray(node.Shapes.Descendants().Where(static shape => shape.Placeholder is not null).Select(Describe)));
        }

        private static DeckViewValue Describe(Shape shape)
        {
            Placeholder placeholder = shape.Placeholder!.Value;
            Rect2D frame = shape.GetSlideBounds(BoundsKind.Frame);
            return new Members().Add("type", DeckViewValue.FromToken(placeholder.Type == PlaceholderType.Unknown ? "unknown" : placeholder.TypeToken)).Number("index", placeholder.EffectiveIndex)
                .Add("boundsEmu", new Members().Number("x", frame.X.Emu).Number("y", frame.Y.Emu).Number("cx", frame.Width.Emu).Number("cy", frame.Height.Emu).ToValue())
                .Text("prompt", (shape as ITextBodyOwner)?.TextBody?.GetPlainText()).ToValue();
        }
    }

    private sealed class CreationIdContributor : DeckViewContributor<ModelNode>
    {
        private static readonly DeckViewField s_creationId = new("creationId", DetailLevel.Full);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_creationId];

        protected override void ContributeCore(ModelNode node, DeckViewNodeBuilder builder)
        {
            DeckViewValue? id = node switch
            {
                SlideBase { CreationId: { } number } => DeckViewValue.FromInteger(number),
                Shape { CreationId: { } guid } => DeckViewValue.FromToken(guid.ToString("B").ToUpperInvariant()),
                _ => null,
            };
            if (id is not null)
            {
                _ = builder.Set(s_creationId, id);
            }
        }
    }
}

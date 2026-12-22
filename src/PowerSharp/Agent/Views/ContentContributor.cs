// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Media;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The contributors of the <see cref="DetailLevel.Content"/> fields of the core model (spec 38 section 5.1, FR-AIX-010): the shapes of a
/// slide with their text by placeholder role and paragraph level, alternative text, hyperlinks and comments, in the shapes of spec 07
/// section 12.1, spec 09 section 12.1 and spec 11 section 12.1. <see cref="DeckViewContributors.Default"/> registers them after the
/// Outline contributors and before the area contributors (<see cref="Areas"/>).
/// </summary>
/// <remarks>
/// <para>The fields, in the order a node writes them (value fields before child-node fields):</para>
/// <list type="bullet">
/// <item><description>
/// Slide: the child nodes <c>shapes</c>, the top-level shapes in paint order (always written, <c>[]</c> for a slide without shapes), and
/// <c>comments</c>, the top-level comments in file order (omitted when the slide has none).
/// </description></item>
/// <item><description>
/// Shape (ref <c>…/shape:&lt;id&gt;</c>, also for shapes inside groups): <c>kind</c> (the <see cref="ShapeKind"/> member in camelCase, such
/// as <c>textBox</c> or <c>picture</c>), <c>name</c>, <c>altText</c> and <c>altTitle</c> (each omitted when empty), <c>decorative</c> and
/// <c>hidden</c> (written only when <see langword="true"/>), <c>hyperlink</c> (the click action), then the child nodes <c>text</c> (the text
/// body) and, for a group, <c>children</c> in paint order. A shape whose <see cref="Shape.IsHidden"/> is set is left out unless
/// <see cref="DescribeOptions.IncludeHidden"/> is; so is a shape without a canonical ref (ID 0).
/// </description></item>
/// <item><description>
/// Text body (ref <c>…/shape:&lt;id&gt;/text</c>): <c>role</c>, the <c>ST_PlaceholderType</c> token of the owner's placeholder
/// (<c>title</c>, <c>ctrTitle</c>, <c>subTitle</c>, <c>body</c>, <c>obj</c>, …; <c>unknown</c> for a type the model does not know),
/// <c>textbox</c> for a text box and <c>shape</c> for any other shape, then the child nodes <c>paragraphs</c>.
/// </description></item>
/// <item><description>
/// Paragraph (ref <c>…/text/para:&lt;i&gt;</c>): <c>level</c> (0 to 8), <c>text</c> (the agent text of spec 11 section 6.5), <c>links</c>
/// [{<c>range</c>, <c>action</c>, <c>target</c>, <c>tooltip</c>}] for the click hyperlinks of its runs, fields and breaks, adjacent
/// items with equal links merged, and <c>fields</c> [{<c>range</c>, <c>type</c>, <c>value</c>}] for its text fields; each list is omitted
/// when empty. A range is [start, end] in paragraph agent-text offsets, end exclusive.
/// </description></item>
/// <item><description>
/// Comment (ref <c>slide:&lt;id&gt;/comment:&lt;n&gt;</c>): <c>author</c> (the author's name), <c>created</c> (ISO 8601 in UTC, such as <c>2026-03-05T08:30:00Z</c>),
/// <c>status</c> (modern comments: <c>active</c>, <c>resolved</c>, <c>closed</c>), <c>anchorRef</c> (the slide, the shape, or the text
/// range in paragraph form when it lies in one paragraph; omitted for an anchor the model does not interpret), <c>text</c>, then the
/// child nodes <c>replies</c> (omitted when there are none).
/// </description></item>
/// </list>
/// <para>
/// A hyperlink is {<c>action</c>, <c>target</c>, <c>tooltip</c>}: the action is a token of the <c>HyperlinkSpec</c> vocabulary of spec 07
/// section 12.3 (<c>unknown</c> for an action the model keeps as read); the target is the URL, path, macro name or raw target as document
/// text, the ref of the slide, the ID of the custom show or the OLE verb, and is omitted for actions without one (a
/// <c>presentation</c> link adds <c>slideIndex</c> when it names one). Document text appears only in <see cref="DeckViewFieldKind.DocumentText"/>
/// fields (spec 38 section 5.4).
/// </para>
/// <para>
/// Not yet described, because the model does not hold them (the fields are added by the tasks that add the model): the notes text of a
/// slide (slides are not linked to their notes slides, T07.11.01), effective bullets (the inherited paragraph formatting of S11.03),
/// evaluated field values (the cached text is shown), math as LaTeX (chapter 19), and picture, table, chart and SmartArt data, whose
/// model classes do not exist yet; their frames are described as shapes, with <c>kind</c>, names and alternative text.
/// </para>
/// </remarks>
internal static class ContentContributor
{
    /// <summary>Gets the core contributors in registration order: slide, shape, text body, paragraph, comment.</summary>
    internal static IDeckViewContributor[] All { get; } =
    [
        new SlideContentContributor(),
        new ShapeContentContributor(),
        new TextBodyContributor(),
        new ParagraphContributor(),
        new CommentContributor(),
    ];

    /// <summary>
    /// Gets the contributors of the area chapters whose models live in the core assembly, registered after <see cref="All"/>: the hook
    /// through which tables (<c>table</c> rows and merges, spec 13 section 12.1), charts (type, categories, series names and values, spec 16
    /// section 12.1), SmartArt (<c>nodes</c> trees, spec 18 section 12.1) and pictures (<c>image</c>, spec 14 section 12.1) add their
    /// fields to the shape nodes of their model types. A contributor for <c>Table</c> describes a table frame next to the shape
    /// contributor, so it declares only names the shape node does not use. Empty until those model classes exist.
    /// </summary>
    internal static IDeckViewContributor[] Areas { get; } = [.. PictureViewContributor.All, .. SmartArtViewBuilder.All];

    /// <summary>Returns the <c>kind</c> token of a shape: the <see cref="ShapeKind"/> member name in camelCase.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The token.</returns>
    internal static string KindToken(ShapeKind kind)
    {
        return kind switch
        {
            ShapeKind.AutoShape => "autoShape",
            ShapeKind.TextBox => "textBox",
            ShapeKind.Group => "group",
            ShapeKind.Connector => "connector",
            ShapeKind.Picture => "picture",
            ShapeKind.Audio => "audio",
            ShapeKind.Video => "video",
            ShapeKind.Table => "table",
            ShapeKind.Chart => "chart",
            ShapeKind.SmartArt => "smartArt",
            ShapeKind.OleObject => "oleObject",
            ShapeKind.LegacyDiagram => "legacyDiagram",
            ShapeKind.SlideZoom => "slideZoom",
            ShapeKind.SectionZoom => "sectionZoom",
            ShapeKind.SummaryZoom => "summaryZoom",
            ShapeKind.Model3D => "model3D",
            ShapeKind.CameraFeed => "cameraFeed",
            ShapeKind.Ink => "ink",
            ShapeKind.InkActions => "inkActions",
            ShapeKind.UnknownGraphicFrame => "unknownGraphicFrame",
            ShapeKind.UnknownContentPart => "unknownContentPart",
            _ => "unknownShape",
        };
    }

    /// <summary>Returns the <c>action</c> token of a hyperlink: the <c>HyperlinkSpec</c> vocabulary of spec 07 section 12.3.</summary>
    /// <param name="action">The action.</param>
    /// <returns>The token.</returns>
    internal static string ActionToken(HyperlinkActionType action)
    {
        return action switch
        {
            HyperlinkActionType.NoAction => "none",
            HyperlinkActionType.Url => "url",
            HyperlinkActionType.FirstSlide => "firstSlide",
            HyperlinkActionType.PreviousSlide => "previousSlide",
            HyperlinkActionType.NextSlide => "nextSlide",
            HyperlinkActionType.LastSlide => "lastSlide",
            HyperlinkActionType.EndShow => "endShow",
            HyperlinkActionType.LastViewedSlide => "lastViewedSlide",
            HyperlinkActionType.Slide => "slide",
            HyperlinkActionType.CustomShow => "customShow",
            HyperlinkActionType.OpenFile => "file",
            HyperlinkActionType.OpenPresentation => "presentation",
            HyperlinkActionType.StartStopMedia => "media",
            HyperlinkActionType.Macro => "macro",
            HyperlinkActionType.Program => "program",
            HyperlinkActionType.OleVerb => "oleVerb",
            _ => "unknown",
        };
    }

    /// <summary>Returns the <c>role</c> token of a text body from its owner (spec 11 section 12.1).</summary>
    /// <param name="body">The text body.</param>
    /// <returns>The token, or <see langword="null"/> when the owner is not a shape.</returns>
    internal static string? RoleOf(TextBody body)
    {
        if (body.Owner is not Shape shape)
        {
            return null;
        }

        if (shape.Placeholder is { } placeholder)
        {
            return placeholder.Type == PlaceholderType.Unknown ? "unknown" : placeholder.TypeToken;
        }

        return shape.Kind == ShapeKind.TextBox ? "textbox" : "shape";
    }

    /// <summary>Summarizes a hyperlink as {range, action, target, tooltip} (see the remarks of <see cref="ContentContributor"/>).</summary>
    /// <param name="link">The link.</param>
    /// <param name="builder">The builder, for the ref of a target slide.</param>
    /// <param name="start">The start of the range of a text link, or -1 for none.</param>
    /// <param name="end">The end of the range.</param>
    /// <returns>The object.</returns>
    internal static DeckViewValue Summarize(Hyperlink link, DeckViewNodeBuilder builder, int start = -1, int end = -1)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>>(5);
        if (start >= 0)
        {
            members.Add(new("range", Range(start, end)));
        }

        members.Add(new("action", DeckViewValue.FromToken(ActionToken(link.ActionType))));
        DeckViewValue? target = link.ActionType switch
        {
            HyperlinkActionType.Url => DeckViewValue.FromText(link.Url),
            HyperlinkActionType.Slide when builder.TryGetRef(link.TargetSlide, out ElementRef? slide) => DeckViewValue.FromRef(slide),
            HyperlinkActionType.CustomShow when link.TargetCustomShow is { } show => DeckViewValue.FromInteger(show.Id),
            HyperlinkActionType.OpenFile or HyperlinkActionType.OpenPresentation or HyperlinkActionType.Program => DeckViewValue.FromText(link.Path),
            HyperlinkActionType.Macro => DeckViewValue.FromText(link.MacroName),
            HyperlinkActionType.OleVerb when link.OleVerb is { } verb => DeckViewValue.FromInteger(verb),
            HyperlinkActionType.Unknown => DeckViewValue.FromText(link.RawTarget),
            _ => null,
        };
        if (target is { Kind: not DeckViewValueKind.Null })
        {
            members.Add(new("target", target));
        }

        if (link.ActionType == HyperlinkActionType.OpenPresentation && link.SlideIndexInTarget is { } slideIndex)
        {
            members.Add(new("slideIndex", DeckViewValue.FromInteger(slideIndex)));
        }

        if (link.Tooltip is { Length: > 0 } tooltip)
        {
            members.Add(new("tooltip", DeckViewValue.FromText(tooltip)));
        }

        return DeckViewValue.FromObject(new DeckViewObject(members));
    }

    /// <summary>Returns a range as the array [start, end].</summary>
    /// <param name="start">The start offset.</param>
    /// <param name="end">The end offset, exclusive.</param>
    /// <returns>The value.</returns>
    internal static DeckViewValue Range(int start, int end)
    {
        return DeckViewValue.FromArray(DeckViewValue.FromInteger(start), DeckViewValue.FromInteger(end));
    }

    /// <summary>
    /// Returns the <c>created</c> token of a comment: the instant in UTC as ISO 8601 with <c>Z</c>, with fractions of a second only when
    /// present, so that the same instant gives the same token whatever offset the file stored.
    /// </summary>
    /// <param name="value">The time.</param>
    /// <returns>The token, for example <c>2026-03-05T08:30:00Z</c> or <c>2026-03-05T10:00:00.5Z</c>.</returns>
    internal static string TimeToken(DateTimeOffset value)
    {
        DateTime utc = value.UtcDateTime;
        long fraction = utc.Ticks % TimeSpan.TicksPerSecond;
        string fractionText = fraction == 0
            ? string.Empty
            : "." + fraction.ToString("D7", CultureInfo.InvariantCulture).TrimEnd('0');
        return utc.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) + fractionText + "Z";
    }

    /// <summary>Returns the shapes of a collection that the view describes: visible or with hidden shapes included, and addressable.</summary>
    /// <param name="shapes">The shapes in paint order.</param>
    /// <param name="builder">The builder.</param>
    /// <returns>The kept shapes in paint order.</returns>
    private static List<object> Described(ShapeCollection shapes, DeckViewNodeBuilder builder)
    {
        var kept = new List<object>(shapes.Count);
        foreach (Shape shape in shapes)
        {
            if ((builder.Options.IncludeHidden || !shape.IsHidden) && builder.TryGetRef(shape, out _))
            {
                kept.Add(shape);
            }
        }

        return kept;
    }

    /// <summary>The slide fields: shapes and comments.</summary>
    private sealed class SlideContentContributor : DeckViewContributor<Slide>
    {
        private static readonly DeckViewField s_shapes = new("shapes", DetailLevel.Content, DeckViewFieldKind.Nodes);
        private static readonly DeckViewField s_comments = new("comments", DetailLevel.Content, DeckViewFieldKind.Nodes);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_shapes, s_comments];

        protected override void ContributeCore(Slide node, DeckViewNodeBuilder builder)
        {
            _ = builder.AddChildren(s_shapes, Described(node.Shapes.Shapes, builder));
            if (node.CommentsOrNull is { Count: > 0 } comments)
            {
                foreach (Comment comment in comments)
                {
                    if (builder.TryGetRef(comment, out ElementRef? reference))
                    {
                        _ = builder.AddChild(s_comments, comment, reference);
                    }
                }
            }
        }
    }

    /// <summary>The shape fields of spec 09 section 12.1 that the model holds, the text body and the children of a group.</summary>
    private sealed class ShapeContentContributor : DeckViewContributor<Shape>
    {
        private static readonly DeckViewField s_kind = new("kind", DetailLevel.Content);
        private static readonly DeckViewField s_name = new("name", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_altText = new("altText", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_altTitle = new("altTitle", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_decorative = new("decorative", DetailLevel.Content);
        private static readonly DeckViewField s_hidden = new("hidden", DetailLevel.Content);
        private static readonly DeckViewField s_hyperlink = new("hyperlink", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_text = new("text", DetailLevel.Content, DeckViewFieldKind.Node);
        private static readonly DeckViewField s_children = new("children", DetailLevel.Content, DeckViewFieldKind.Nodes);

        private static readonly DeckViewField s_media = new("media", DetailLevel.Content, DeckViewFieldKind.DocumentText);

        public override IReadOnlyList<DeckViewField> Fields { get; } =
            [s_kind, s_name, s_altText, s_altTitle, s_decorative, s_hidden, s_hyperlink, s_media, s_text, s_children];

        protected override void ContributeCore(Shape node, DeckViewNodeBuilder builder)
        {
            _ = builder.Set(s_kind, DeckViewValue.FromToken(KindToken(node.Kind)));
            SetText(builder, s_name, node.Name);
            SetText(builder, s_altText, node.AltText);
            SetText(builder, s_altTitle, node.AltTextTitle);
            if (node.IsDecorative)
            {
                _ = builder.Set(s_decorative, DeckViewValue.FromBoolean(true));
            }

            if (node.IsHidden)
            {
                _ = builder.Set(s_hidden, DeckViewValue.FromBoolean(true));
            }

            if (node.ClickAction is { } click)
            {
                _ = builder.Set(s_hyperlink, Summarize(click, builder));
            }

            if (node is VideoFrame { Captions.Count: > 0 } video)
            {
                _ = builder.Set(s_media, DeckViewValue.FromObject(new DeckViewObject([new("captions", DeckViewValue.FromArray(video.Captions.Select(Caption)))])));
            }

            if (node is ITextBodyOwner { TextBody: { } body })
            {
                _ = builder.AddChild(s_text, body, builder.Ref.Append(RefStep.Text));
            }

            if (node is GroupShape group)
            {
                _ = builder.AddChildren(s_children, Described(group.Shapes, builder));
            }
        }

        // Caption text is text of the document, so it goes into a data field and nowhere else (spec 38 section 5.4).
        private static DeckViewValue Caption(CaptionTrack track)
        {
            List<KeyValuePair<string, DeckViewValue>> members = [new("label", DeckViewValue.FromText(track.Label))];
            if (track.Language is { } language)
            {
                members.Add(new("language", DeckViewValue.FromText(language)));
            }

            members.Add(new("text", DeckViewValue.FromText(CaptionText.Get(track))));
            return DeckViewValue.FromObject(new DeckViewObject(members));
        }

        private static void SetText(DeckViewNodeBuilder builder, DeckViewField field, string? value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                _ = builder.Set(field, DeckViewValue.FromText(value));
            }
        }
    }

    /// <summary>The text body fields: role and paragraphs.</summary>
    private sealed class TextBodyContributor : DeckViewContributor<TextBody>
    {
        private static readonly DeckViewField s_role = new("role", DetailLevel.Content);
        private static readonly DeckViewField s_paragraphs = new("paragraphs", DetailLevel.Content, DeckViewFieldKind.Nodes);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_role, s_paragraphs];

        protected override void ContributeCore(TextBody node, DeckViewNodeBuilder builder)
        {
            if (RoleOf(node) is { } role)
            {
                _ = builder.Set(s_role, DeckViewValue.FromToken(role));
            }

            // The field is written even when the scope keeps no paragraph. The refs are positional and computed here: asking the step
            // resolvers would search the paragraph list once per paragraph.
            if (!builder.AddChildren(s_paragraphs, []))
            {
                return;
            }

            IReadOnlyList<Paragraph> paragraphs = node.Paragraphs;
            for (int i = 0; i < paragraphs.Count; i++)
            {
                _ = builder.AddChild(s_paragraphs, paragraphs[i], builder.Ref.Append(RefStep.Paragraph(i)));
            }
        }
    }

    /// <summary>The paragraph fields: level, agent text, click links and text fields.</summary>
    private sealed class ParagraphContributor : DeckViewContributor<Paragraph>
    {
        private static readonly DeckViewField s_level = new("level", DetailLevel.Content);
        private static readonly DeckViewField s_text = new("text", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_links = new("links", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_fields = new("fields", DetailLevel.Content, DeckViewFieldKind.DocumentText);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_level, s_text, s_links, s_fields];

        protected override void ContributeCore(Paragraph node, DeckViewNodeBuilder builder)
        {
            _ = builder.Set(s_level, DeckViewValue.FromInteger(node.Level));
            _ = builder.Set(s_text, DeckViewValue.FromText(AgentText.GetText(node)));

            var links = new List<DeckViewValue>();
            var fields = new List<DeckViewValue>();
            Hyperlink? open = null;
            int openStart = 0;
            int offset = 0;
            foreach (InlineItem item in node.Items)
            {
                int length = item.AgentLength;
                if (item is TextField textField)
                {
                    fields.Add(FieldOf(textField, offset, offset + length));
                }

                // An item without agent text neither opens nor closes a link range.
                if (length == 0)
                {
                    continue;
                }

                Hyperlink? link = item switch
                {
                    Run run => run.Properties.ClickHyperlink,
                    TextField field => field.Properties.ClickHyperlink,
                    LineBreak lineBreak => lineBreak.Properties.ClickHyperlink,
                    _ => null,
                };
                if (!Equals(link, open))
                {
                    if (open is not null)
                    {
                        links.Add(Summarize(open, builder, openStart, offset));
                    }

                    open = link;
                    openStart = offset;
                }

                offset += length;
            }

            if (open is not null)
            {
                links.Add(Summarize(open, builder, openStart, offset));
            }

            if (links.Count > 0)
            {
                _ = builder.Set(s_links, DeckViewValue.FromArray(links));
            }

            if (fields.Count > 0)
            {
                _ = builder.Set(s_fields, DeckViewValue.FromArray(fields));
            }
        }

        // {range, type, value}: a known type as its token, a type the model does not know as document text, the cached text as value.
        private static DeckViewValue FieldOf(TextField field, int start, int end)
        {
            FieldType type = field.Type;
            DeckViewValue typeValue = type.Kind == FieldKind.Unknown ? DeckViewValue.FromText(type.Token) : DeckViewValue.FromToken(type.Token);
            return DeckViewValue.FromObject(new DeckViewObject(
            [
                new("range", Range(start, end)),
                new("type", typeValue),
                new("value", DeckViewValue.FromText(field.CachedText)),
            ]));
        }
    }

    /// <summary>The comment fields of spec 07 section 12.1.</summary>
    private sealed class CommentContributor : DeckViewContributor<Comment>
    {
        private static readonly DeckViewField s_author = new("author", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_created = new("created", DetailLevel.Content);
        private static readonly DeckViewField s_status = new("status", DetailLevel.Content);
        private static readonly DeckViewField s_anchorRef = new("anchorRef", DetailLevel.Content);
        private static readonly DeckViewField s_text = new("text", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_replies = new("replies", DetailLevel.Content, DeckViewFieldKind.Nodes);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_author, s_created, s_status, s_anchorRef, s_text, s_replies];

        protected override void ContributeCore(Comment node, DeckViewNodeBuilder builder)
        {
            _ = builder.Set(s_author, DeckViewValue.FromText(node.Author.Name));
            if (node.Created is { } created)
            {
                _ = builder.Set(s_created, DeckViewValue.FromToken(TimeToken(created)));
            }

            if (node.Status is { } status)
            {
                _ = builder.Set(s_status, DeckViewValue.FromToken(status switch
                {
                    CommentStatus.Resolved => "resolved",
                    CommentStatus.Closed => "closed",
                    _ => "active",
                }));
            }

            if (AnchorRef(node, builder) is { } anchor)
            {
                _ = builder.Set(s_anchorRef, DeckViewValue.FromRef(anchor));
            }

            _ = builder.Set(s_text, DeckViewValue.FromText(node.Text));
            foreach (Comment reply in node.Replies)
            {
                if (builder.TryGetRef(reply, out ElementRef? reference))
                {
                    _ = builder.AddChild(s_replies, reply, reference);
                }
            }
        }

        // The slide, the shape, or the text range: in paragraph form when the shape's text holds the range in one paragraph (spec 11
        // section 12.2), else on the text body. A reply has the anchor of its thread.
        private static ElementRef? AnchorRef(Comment comment, DeckViewNodeBuilder builder)
        {
            if (comment.Slide is not { } slide || !builder.TryGetRef(slide, out ElementRef? slideRef))
            {
                return null;
            }

            switch (comment.Anchor)
            {
                case SlideAnchor:
                    return slideRef;
                case ShapeAnchor shape:
                    return slideRef.Append(RefStep.Shape(shape.ShapeId));
                case TextRangeAnchor range when range.Start >= 0 && range.Length >= 0 && range.Start <= int.MaxValue - range.Length:
                    ElementRef text = slideRef.Append(RefStep.Shape(range.ShapeId)).Append(RefStep.Text);
                    int end = range.Start + range.Length;
                    if (slide.Shapes.FindById(range.ShapeId) is ITextBodyOwner { TextBody: { } body }
                        && AgentText.TryGetParagraphOffset(body, range.Start, out int paragraph, out int start)
                        && AgentText.TryGetParagraphOffset(body, end, out int endParagraph, out int endOffset)
                        && paragraph == endParagraph)
                    {
                        return text.Append(RefStep.Paragraph(paragraph)).WithRange(new RefRange(start, endOffset));
                    }

                    return text.WithRange(new RefRange(range.Start, end));
                default:
                    return null;
            }
        }
    }
}

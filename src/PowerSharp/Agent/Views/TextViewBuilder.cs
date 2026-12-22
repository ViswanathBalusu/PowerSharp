// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Equations;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The text fields of the Outline and Content levels (spec 11 section 12.1, FR-TXT-400, FR-TXT-401): the title rule and the contributors of text bodies and
/// paragraphs, which <see cref="ContentContributor"/> registers and describes. Each paragraph is a node of its own, so that a view can be cut between
/// paragraphs (FR-TXT-405).
/// </summary>
internal static class TextViewBuilder
{
    /// <summary>The most characters of a title in a view.</summary>
    internal const int MaxTitleLength = 200;

    /// <summary>Gets the contributor of a text body.</summary>
    internal static IDeckViewContributor Body { get; } = new TextBodyContributor();

    /// <summary>Gets the contributor of a paragraph.</summary>
    internal static IDeckViewContributor Paragraphs { get; } = new ParagraphContributor();

    /// <summary>Returns the text of a title on one line: paragraphs and line breaks joined by one space, at most <see cref="MaxTitleLength"/> characters.</summary>
    /// <param name="body">The text of the title.</param>
    /// <returns>The title.</returns>
    internal static string TitleOf(TextBody body)
    {
        string text = AgentText.GetText(body).Replace('\n', ' ').Replace('\v', ' ');
        if (text.Length <= MaxTitleLength)
        {
            return text;
        }

        return text[..(char.IsHighSurrogate(text[MaxTitleLength - 1]) ? MaxTitleLength - 1 : MaxTitleLength)];
    }
    private sealed class TextBodyContributor : DeckViewContributor<TextBody>
    {
        private static readonly DeckViewField s_role = new("role", DetailLevel.Content);
        private static readonly DeckViewField s_paragraphs = new("paragraphs", DetailLevel.Content, DeckViewFieldKind.Nodes);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_role, s_paragraphs];

        protected override void ContributeCore(TextBody node, DeckViewNodeBuilder builder)
        {
            if (ContentContributor.RoleOf(node) is { } role)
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

    private sealed class ParagraphContributor : DeckViewContributor<Paragraph>
    {
        private static readonly DeckViewField s_level = new("level", DetailLevel.Content);
        private static readonly DeckViewField s_bullet = new("bullet", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_text = new("text", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_links = new("links", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_fields = new("fields", DetailLevel.Content, DeckViewFieldKind.DocumentText);
        private static readonly DeckViewField s_math = new("math", DetailLevel.Content, DeckViewFieldKind.DocumentText);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_level, s_bullet, s_text, s_links, s_fields, s_math];

        protected override void ContributeCore(Paragraph node, DeckViewNodeBuilder builder)
        {
            _ = builder.Set(s_level, DeckViewValue.FromInteger(node.Level));
            if (BulletOf(node.GetEffectiveBullet()) is { } bullet)
            {
                _ = builder.Set(s_bullet, bullet);
            }

            _ = builder.Set(s_text, DeckViewValue.FromText(AgentText.GetText(node)));

            var links = new List<DeckViewValue>();
            var fields = new List<DeckViewValue>();
            var math = new List<DeckViewValue>();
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

                if (item is MathItem equation)
                {
                    math.Add(MathOf(equation, builder.Ref.Append(RefStep.WithIndex(RefStepKind.Math, math.Count)), offset, offset + length));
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
                        links.Add(ContentContributor.Summarize(open, builder, openStart, offset));
                    }

                    open = link;
                    openStart = offset;
                }

                offset += length;
            }

            if (open is not null)
            {
                links.Add(ContentContributor.Summarize(open, builder, openStart, offset));
            }

            if (links.Count > 0)
            {
                _ = builder.Set(s_links, DeckViewValue.FromArray(links));
            }

            if (fields.Count > 0)
            {
                _ = builder.Set(s_fields, DeckViewValue.FromArray(fields));
            }

            if (math.Count > 0)
            {
                _ = builder.Set(s_math, DeckViewValue.FromArray(math));
            }
        }

        // {range, type, value}: a known type as its token, a type the model does not know as document text, the text the field shows as value.
        private static DeckViewValue FieldOf(TextField field, int start, int end)
        {
            FieldType type = field.Type;
            DeckViewValue typeValue = type.Kind == FieldKind.Unknown ? DeckViewValue.FromText(type.Token) : DeckViewValue.FromToken(type.Token);
            return DeckViewValue.FromObject(new DeckViewObject(
            [
                new("range", ContentContributor.Range(start, end)),
                new("type", typeValue),
                new("value", DeckViewValue.FromText(ValueOf(field))),
            ]));
        }

        // The character or the label a reader sees; a picture bullet as the token "picture".
        private static DeckViewValue? BulletOf(EffectiveBullet bullet)
        {
            string? label = bullet.Kind == BulletKind.Character ? bullet.Character : bullet.Label;
            return !bullet.IsVisible ? null
                : !string.IsNullOrEmpty(label) ? DeckViewValue.FromText(label)
                : bullet.Kind == BulletKind.Picture ? DeckViewValue.FromToken("picture") : null;
        }

        // Describing never changes or reports anything, so a type the model does not know does not go through the evaluator, which reports it.
        private static string ValueOf(TextField field)
        {
            return field.Type.Kind == FieldKind.Unknown || LayoutContributor.PageOf(field) is not { } page
                ? field.CachedText
                : field.Evaluate(Paragraph.ContextOf(page, field.Type.Kind));
        }

        private static DeckViewValue MathOf(MathItem math, ElementRef reference, int start, int end)
        {
            return DeckViewValue.FromObject(new DeckViewObject(
            [
                new("ref", DeckViewValue.FromRef(reference)),
                new("range", ContentContributor.Range(start, end)),
                new("latex", DeckViewValue.FromText(math.ToLatex())),
                new("display", DeckViewValue.FromBoolean(math.IsDisplay)),
            ]));
        }
    }
}

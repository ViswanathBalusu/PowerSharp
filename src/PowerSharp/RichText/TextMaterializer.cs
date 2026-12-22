// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Themes;

namespace PowerSharp.RichText
{
    /// <summary>Materializing a paragraph or body (spec 11 FR-TXT-246).</summary>
    public sealed partial class Paragraph
    {
        /// <summary>
        /// Writes the effective paragraph values and the effective values of every run, line break, field and end-of-paragraph mark as declared values,
        /// so that the paragraph stops depending on its master and layout (FR-TXT-246). Theme fonts become typefaces; scheme colors stay. Effects,
        /// outlines, gradient and pattern fills and underline lines that are only inherited are not copied yet. The call is one change.
        /// </summary>
        public void Materialize()
        {
            using var batch = ChangeBatch.Begin(this);
            TextMaterializer.Materialize(this, this, default);
        }
    }

    /// <content>Materializing a body.</content>
    public sealed partial class TextBody
    {
        /// <summary>Materializes every paragraph of the body, as <see cref="Paragraph.Materialize"/> does (FR-TXT-246). The call is one change.</summary>
        public void Materialize()
        {
            TextMaterializer.MaterializeAll(this, [this]);
        }
    }

    /// <summary>What differs where the copy of materialized text goes.</summary>
    /// <param name="SourceTheme">The theme of the source page.</param>
    /// <param name="TargetTheme">The theme of the target page.</param>
    /// <param name="Image">The translation of picture bullet images, or <see langword="null"/> to keep them.</param>
    internal readonly record struct TextMove(EffectiveTheme? SourceTheme, EffectiveTheme? TargetTheme, Func<PowerSharp.Pictures.ImageReference, PowerSharp.Pictures.ImageReference?>? Image);

    /// <summary>
    /// Writes effective values as declared values (spec 11 FR-TXT-246). The values are read from a source paragraph and written into a target with
    /// the same items, which is the source itself or its copy.
    /// </summary>
    internal static class TextMaterializer
    {
        private const string FillSource = "fill";

        internal static void MaterializeAll(ModelNode scope, IEnumerable<TextBody> bodies)
        {
            using var batch = ChangeBatch.Begin(scope);
            foreach (TextBody body in bodies)
            {
                foreach (Paragraph paragraph in body.Paragraphs)
                {
                    Materialize(paragraph, paragraph, default);
                }
            }
        }

        /// <summary>Writes the effective values of <paramref name="source"/> onto <paramref name="target"/>.</summary>
        /// <param name="source">The paragraph the values are read from.</param>
        /// <param name="target">The paragraph they are declared on, with the items of the source.</param>
        /// <param name="move">What changes on the way to the target; default when the target is the source itself.</param>
        internal static void Materialize(Paragraph source, Paragraph target, TextMove move)
        {
            // Every value is read before the first change, because a change of the source invalidates what it has computed.
            EffectiveParagraphProperties paragraph = source.GetEffective();
            var runs = new List<EffectiveRunProperties?>(source.Items.Count);
            foreach (InlineItem item in source.Items)
            {
                runs.Add(item switch
                {
                    Run run => run.GetEffective(),
                    TextField field => field.GetEffective(),
                    LineBreak lineBreak => lineBreak.GetEffective(),
                    _ => null,
                });
            }

            EffectiveRunProperties end = source.GetEffectiveEndProperties();
            Apply(target.Properties, paragraph, move);
            for (int i = 0; i < runs.Count && i < target.Items.Count; i++)
            {
                if (runs[i] is { } values && RunSplitter.PropertiesOf(target.Items[i]) is { } properties)
                {
                    Apply(properties, values, move);
                }
            }

            Apply(target.EndProperties, end, move);
        }

        private static void Apply(ParagraphProperties target, EffectiveParagraphProperties values, TextMove move)
        {
            target.Level = values.Level == 0 ? target.Level : values.Level;
            target.MarginLeft = values.MarginLeft;
            target.MarginRight = values.MarginRight;
            target.Indent = values.Indent;
            if (values.Alignment != TextAlignment.Unknown)
            {
                target.Alignment = values.Alignment;
            }

            target.LoadDefaultTabSize(values.DefaultTabSize);
            target.RightToLeft = values.RightToLeft;
            target.EastAsianLineBreak = values.EastAsianLineBreak;
            target.LatinLineBreak = values.LatinLineBreak;
            target.HangingPunctuation = values.HangingPunctuation;
            if (values.FontAlignment != FontAlignment.Unknown)
            {
                target.FontAlignment = values.FontAlignment;
            }

            target.LineSpacing = values.LineSpacing;
            target.SpaceBefore = values.SpaceBefore;
            target.SpaceAfter = values.SpaceAfter;
            if (values.TabStops.Count > 0)
            {
                target.LoadTabStops(values.TabStops);
            }

            ApplyBullet(target, values.Bullet, move);
        }

        private static void ApplyBullet(ParagraphProperties target, EffectiveBullet bullet, TextMove move)
        {
            switch (bullet.Kind)
            {
                case BulletKind.None:
                    target.Bullet = new Bullet.None();
                    return;
                case BulletKind.Character when bullet.Character is { } character:
                    target.Bullet = new Bullet.Character(character);
                    break;
                case BulletKind.AutoNumber when bullet.Scheme is { } scheme && scheme != AutoNumberScheme.Unknown:
                    target.Bullet = new Bullet.AutoNumber(scheme, bullet.StartAt);
                    break;
                case BulletKind.Picture when target.Bullet is not Bullet.Picture && bullet.Picture is { } picture && (move.Image is null ? picture : move.Image(picture)) is { } image:
                    target.Bullet = new Bullet.Picture(image);
                    break;
                default:
                    break;
            }

            if (bullet.ColorFollowsText)
            {
                target.BulletColor = new BulletColor.FollowText();
            }
            else if (bullet.Color is { } color)
            {
                target.BulletColor = new BulletColor.Explicit(Concrete(color, move));
            }

            target.BulletSize = bullet.Size;
            if (bullet.FontFollowsText)
            {
                target.BulletFont = new BulletTypeface.FollowText();
            }
            else if (bullet.Font is { } font)
            {
                target.BulletFont = new BulletTypeface.Explicit(Concrete(font));
            }
        }

        private static void Apply(RunProperties target, EffectiveRunProperties values, TextMove move)
        {
            target.Size = values.Size;
            target.Bold = values.Bold;
            target.Italic = values.Italic;

            // The link decides the underline and fill of its text; declaring them would keep that look after the link is gone.
            if (!values.HasHyperlinkAppearance && values.Underline != TextUnderline.Unknown)
            {
                target.Underline = values.Underline;
            }

            if (values.Strike != TextStrike.Unknown)
            {
                target.Strike = values.Strike;
            }

            if (values.Caps != TextCaps.Unknown)
            {
                target.Caps = values.Caps;
            }

            target.Spacing = values.Spacing;
            target.KerningMinSize = values.KerningMinSize;
            target.SetBaselineFromFile(values.Baseline);
            target.SetLanguageFromFile(values.Language);
            target.SetAlternateLanguageFromFile(values.AlternateLanguage);
            target.Latin = Concrete(values.Latin);
            target.EastAsian = Concrete(values.EastAsian);
            target.ComplexScript = Concrete(values.ComplexScript);
            target.Symbol = values.Symbol is { } symbol ? Concrete(symbol) : target.Symbol;
            target.Highlight = values.Highlight is { } highlight ? Concrete(highlight, move) : target.Highlight;
            target.RightToLeft = values.RightToLeft ? true : target.RightToLeft;
            target.Kumimoji = values.Kumimoji ? true : target.Kumimoji;
            target.NormalizeHeight = values.NormalizeHeight ? true : target.NormalizeHeight;
            target.NoProof = values.NoProof ? true : target.NoProof;
            if (!values.HasHyperlinkAppearance)
            {
                ApplyFill(target, values.Fill, move);
            }
        }

        private static TextFont Concrete(ResolvedTextFont font)
        {
            return font.ThemeReference is null || font.Typeface.Length == 0 ? font.Declared : new TextFont(font.Typeface);
        }

        // A scheme color stays while the theme of the target gives it the value it had; else its value is declared.
        private static ColorSpec Concrete(ColorSpec color, TextMove move)
        {
            if (color.Kind != ColorKind.Scheme || move.SourceTheme is null || move.TargetTheme is null)
            {
                return color;
            }

            ColorF resolved = ColorResolver.Resolve(color, move.SourceTheme, null);
            if (resolved == ColorResolver.Resolve(color, move.TargetTheme, null))
            {
                return color;
            }

            var concrete = ColorSpec.FromSrgb(Quantization.ToRgb24(resolved));
            return resolved.A < 1f ? concrete.WithAlpha(PowerSharp.Primitives.Ratio.FromFraction(resolved.A)) : concrete;
        }
        // The fill has no typed member until T11.28.01, so it is a preserved element.
        private static void ApplyFill(RunProperties target, Fill fill, TextMove move)
        {
            if (fill is not (SolidFill or NoFill))
            {
                return;
            }

            bool declared = false;
            if (target.PreservedOrNull is { } preserved)
            {
                foreach (PreservedPayload payload in preserved)
                {
                    declared |= IsFill(payload);
                }
            }

            // A declared fill comes along as it is, unless the target would give its scheme color another value.
            ColorSpec? color = fill is SolidFill solid ? Concrete(solid.Color, move) : null;
            if (declared && (fill is not SolidFill original || color == original.Color))
            {
                return;
            }

            PreservedPayload written = WriteFill(color);
            var kept = new List<PreservedPayload>();
            var after = new List<PreservedPayload>();
            if (target.PreservedOrNull is { } held)
            {
                foreach (PreservedPayload payload in held)
                {
                    // The outline stands in front of the fill (SR-TXT-094).
                    if (string.Equals(payload.LocalName, "ln", StringComparison.Ordinal))
                    {
                        kept.Add(payload);
                    }
                    else if (!IsFill(payload))
                    {
                        after.Add(payload);
                    }
                }
            }

            target.Preserved.RestorePayloads([.. kept, written, .. after]);
        }

        private static bool IsFill(PreservedPayload payload)
        {
            return payload.Kind == PreservedKind.Element
                && string.Equals(payload.NamespaceUri, PptxNames.DrawingMl, StringComparison.Ordinal)
                && payload.LocalName is "noFill" or "solidFill" or "gradFill" or "blipFill" or "pattFill" or "grpFill";
        }

        // a:solidFill with the color, or a:noFill for no color.
        private static PreservedPayload WriteFill(ColorSpec? color)
        {
            string localName = color is null ? "noFill" : "solidFill";
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
            using var output = new MemoryStream();
            var namespaces = new NamespaceOrder("p", PptxNames.PresentationMl);
            _ = namespaces.UseKnown("a");
            using (var writer = new PptxXmlWriter(output, scope, FillSource))
            {
                writer.StartRoot("w", namespaces);
                writer.StartElement("a", localName);
                if (color is not null)
                {
                    DrawingColorWriter.WriteChoice(writer, color, "a");
                }

                writer.EndElement();
                writer.EndElement();
                writer.Complete();
            }

            output.Position = 0;
            using var reader = XmlReader.Create(output, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            var element = (XElement)XElement.Load(reader).FirstNode!;
            return PreservedPayload.CreateXml(
                PreservedFormat.Ooxml,
                PreservedKind.Element,
                PreservedAnchor.BeforeChild(0),
                PptxNames.DrawingMl,
                localName,
                element.ToString(System.Xml.Linq.SaveOptions.DisableFormatting),
                "a");
        }
    }
}

namespace PowerSharp.Shapes
{
    /// <content>Materializing the text of a shape.</content>
    public abstract partial class Shape
    {
        /// <summary>
        /// Materializes every text body that the shape contains, as <see cref="Paragraph.Materialize"/> does (FR-TXT-246): its own, those of the shapes of a
        /// group, of table cells and of SmartArt nodes. The call is one change.
        /// </summary>
        public void MaterializeText()
        {
            TextMaterializer.MaterializeAll(this, TextScopeWalker.Bodies([this]));
        }
    }
}

namespace PowerSharp
{
    /// <content>Materializing the text of a page.</content>
    public abstract partial class SlideBase
    {
        /// <summary>Materializes every text body of the shapes of the page, as <see cref="Paragraph.Materialize"/> does (FR-TXT-246). The call is one change.</summary>
        public void MaterializeText()
        {
            TextMaterializer.MaterializeAll(this, TextScopeWalker.Bodies(Shapes.Shapes));
        }
    }
}

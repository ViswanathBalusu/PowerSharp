// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Themes;

namespace PowerSharp.RichText
{
    /// <summary>Materializing a paragraph or body (spec 11 FR-TXT-246).</summary>
    public sealed partial class Paragraph
    {
        /// <summary>
        /// Writes the effective paragraph values and the effective values of every run, line break, field and end-of-paragraph mark as declared values,
        /// so that the paragraph stops depending on its master and layout (FR-TXT-246). Theme fonts become typefaces; scheme colors stay.
        /// The call is one change.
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
            ApplyFormatting(target, values, move);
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

        private static Fill? Concrete(Fill fill, TextMove move)
        {
            return RunProperties.MapFill(ColorMapping.Map(fill, color => Concrete(color, move)), move.Image);
        }

        private static LineProperties Concrete(LineProperties line, TextMove move)
        {
            return ColorMapping.Map(line, color => Concrete(color, move));
        }

        // The target is the source or its copy: what it declares itself has its images already, so only an inherited value takes them along.
        private static void ApplyFormatting(RunProperties target, EffectiveRunProperties values, TextMove move)
        {
            if (values.Outline is { } outline)
            {
                target.Outline = Concrete(outline, move);
            }

            if (values.Effects is { } effects)
            {
                EffectProperties own = target.Effects ?? RunProperties.MapEffects(effects, move.Image) ?? new EffectList();
                target.Effects = ColorMapping.Map(own, color => Concrete(color, move));
            }

            // The link decides the fill and the underline of its text.
            if (values.HasHyperlinkAppearance)
            {
                return;
            }

            if (target.Fill is not null)
            {
                target.Fill = ColorMapping.Map(target.Fill, color => Concrete(color, move));
            }
            else
            {
                target.Fill = Concrete(values.Fill, move);
            }

            // What follows the text is what no declaration means.
            if (values.UnderlineLine is UnderlineLine.Explicit { Line: { } line })
            {
                target.UnderlineLine = new UnderlineLine.Explicit(Concrete(line, move));
            }

            if ((target.UnderlineFill as UnderlineFill.Explicit)?.Fill is { } declared)
            {
                target.UnderlineFill = new UnderlineFill.Explicit(ColorMapping.Map(declared, color => Concrete(color, move)));
            }
            else if (target.UnderlineFill is null && values.UnderlineFill is UnderlineFill.Explicit { Fill: { } inherited } && Concrete(inherited, move) is { } fill)
            {
                target.UnderlineFill = new UnderlineFill.Explicit(fill);
            }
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

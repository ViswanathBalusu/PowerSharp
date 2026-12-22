// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Equations;

namespace PowerSharp.RichText;

/// <content>The plain-text projection.</content>
public sealed partial class TextBody
{
    private const char PictureBullet = '\u2022';

    /// <summary>
    /// Gets the text of the body for people to read (FR-TXT-321, FR-TXT-322): the paragraphs joined by
    /// <see cref="PlainTextOptions.ParagraphSeparator"/>. Preserved inline content has no text and is left out. The result does not
    /// depend on the host culture, time zone or platform; it is not the coordinate space of ranges, which is the agent text.
    /// </summary>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="PlainTextOptions.Default"/>.</param>
    /// <returns>The plain text.</returns>
    /// <exception cref="ArgumentException">An option has an invalid value.</exception>
    /// <exception cref="InvalidOperationException">
    /// The body has a field and <see cref="PlainTextOptions.Fields"/> is <see cref="FieldTextMode.Evaluated"/>, or math and
    /// <see cref="PlainTextOptions.Math"/> is <see cref="MathTextMode.Latex"/>; neither is available yet.
    /// </exception>
    public string GetPlainText(PlainTextOptions? options = null)
    {
        options ??= PlainTextOptions.Default;
        options.Validate();
        IReadOnlyDictionary<Paragraph, int>? numbers = options.IncludeBullets ? NumberingSequencer.GetNumbers(this) : null;
        var builder = new StringBuilder();
        for (int i = 0; i < _paragraphs.Count; i++)
        {
            if (i > 0)
            {
                builder.Append(options.ParagraphSeparator);
            }

            Paragraph paragraph = _paragraphs[i];
            if (numbers is not null)
            {
                AppendBullet(builder, paragraph, numbers);
            }

            foreach (InlineItem item in paragraph.Items)
            {
                AppendItem(builder, item, options);
            }
        }

        return builder.ToString();
    }

    private static void AppendBullet(StringBuilder builder, Paragraph paragraph, IReadOnlyDictionary<Paragraph, int> numbers)
    {
        builder.Append(' ', 2 * paragraph.Level);
        // Not GetEffectiveBullet: it numbers a body outside a presentation anew for every paragraph.
        EffectiveBullet bullet = BulletResolver.Resolve(paragraph, TextQuery.Of(paragraph, null));
        if (!bullet.IsVisible)
        {
            return;
        }

        switch (bullet.Kind)
        {
            case BulletKind.Character:
                builder.Append(bullet.Character).Append(' ');
                break;
            case BulletKind.AutoNumber when numbers.TryGetValue(paragraph, out int number) && bullet.Scheme is { } scheme:
                builder.Append(AutoNumberFormatter.Format(scheme, number)).Append(' ');
                break;
            case BulletKind.Picture:
                builder.Append(PictureBullet).Append(' ');
                break;
        }
    }

    private static void AppendItem(StringBuilder builder, InlineItem item, PlainTextOptions options)
    {
        switch (item)
        {
            case Run run:
                builder.Append(run.Text);
                break;
            case LineBreak:
                builder.Append(options.LineBreak);
                break;
            case TextField field:
                if (options.Fields == FieldTextMode.Evaluated)
                {
                    throw new InvalidOperationException("Evaluated field text needs the field evaluation of S11.05, which is not available yet.");
                }

                builder.Append(field.CachedText);
                break;
            case MathItem math:
                builder.Append(MathPlainText.GetPlainText(math.Content, options.Math));
                break;
        }
    }
}

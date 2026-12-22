// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <content>The default hanging indent.</content>
public sealed partial class Paragraph
{
    /// <summary>
    /// Gives a bulleted paragraph the default hanging indent of the built-in PowerSharp template (FR-TXT-071):
    /// <c>MarginLeft</c> of 228600 + 457200 × <see cref="Level"/> EMU and <c>Indent</c> of -228600 EMU.
    /// </summary>
    /// <remarks>
    /// A paragraph whose effective bullet is none is left alone. Each of the two values is declared only when no level of the
    /// inheritance chain, the paragraph included, declares it.
    /// </remarks>
    public void ApplyDefaultIndents()
    {
        if (GetEffectiveBullet().Kind == BulletKind.None)
        {
            return;
        }

        var query = TextQuery.Of(this, null);
        bool margin = ParagraphChains.Explain(ParagraphProperty.MarginLeft, query).Source == SourceLevel.BuiltInDefault;
        bool indent = ParagraphChains.Explain(ParagraphProperty.Indent, query).Source == SourceLevel.BuiltInDefault;
        if (margin)
        {
            Properties.MarginLeft = new Length(228_600 + (457_200L * Level));
        }

        if (indent)
        {
            Properties.Indent = new Length(-228_600);
        }
    }
}

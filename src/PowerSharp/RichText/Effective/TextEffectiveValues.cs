// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.RichText;

// The effective values of text (spec 11 section 3.4, FR-TXT-130, FR-TXT-143). Each is cached under its node until the presentation changes (FR-TXT-142); a node outside a presentation
// computes it on every call.
public sealed partial class Run
{
    private static readonly EffectiveGroup<Run, EffectiveRunProperties> s_effective =
        new("EffectiveRunProperties", static run => HyperlinkAppearance.Apply(RunChains.Resolve(TextQuery.Of(run.Paragraph, run.Properties))));

    /// <summary>Gets the formatting of the run after inheritance (FR-TXT-130).</summary>
    /// <returns>An immutable snapshot, cached until the presentation changes. Safe to call from several threads while nothing changes the presentation.</returns>
    public EffectiveRunProperties GetEffective()
    {
        return s_effective.Get(this);
    }
}

/// <content>The effective values.</content>
public sealed partial class TextField
{
    private static readonly EffectiveGroup<TextField, EffectiveRunProperties> s_effective =
        new("EffectiveRunProperties", static field => HyperlinkAppearance.Apply(RunChains.Resolve(TextQuery.Of(field.Paragraph, field.Properties))));

    /// <summary>Gets the formatting of the field after inheritance, with the same chain as a run (FR-TXT-143).</summary>
    /// <returns>An immutable snapshot, cached until the presentation changes.</returns>
    public EffectiveRunProperties GetEffective()
    {
        return s_effective.Get(this);
    }
}

/// <content>The effective values.</content>
public sealed partial class LineBreak
{
    private static readonly EffectiveGroup<LineBreak, EffectiveRunProperties> s_effective =
        new("EffectiveRunProperties", static lineBreak => RunChains.Resolve(TextQuery.Of(lineBreak.Paragraph, lineBreak.Properties)));

    /// <summary>Gets the formatting of the line break after inheritance, with the same chain as a run (FR-TXT-143).</summary>
    /// <returns>An immutable snapshot, cached until the presentation changes.</returns>
    public EffectiveRunProperties GetEffective()
    {
        return s_effective.Get(this);
    }
}

/// <content>The effective values.</content>
public sealed partial class Paragraph
{
    private static readonly EffectiveGroup<Paragraph, EffectiveParagraphProperties> s_effective =
        new("EffectiveParagraphProperties", static paragraph => ParagraphChains.Resolve(TextQuery.Of(paragraph, null), paragraph.GetEffectiveBullet()));

    private static readonly EffectiveGroup<Paragraph, EffectiveBullet> s_effectiveBullet =
        new("EffectiveBullet", static paragraph => NumberingSequencer.Apply(paragraph, BulletResolver.Resolve(paragraph, TextQuery.Of(paragraph, null))));

    private static readonly EffectiveGroup<Paragraph, EffectiveRunProperties> s_effectiveEnd =
        new("EffectiveEndProperties", static paragraph => RunChains.Resolve(TextQuery.Of(paragraph, paragraph.EndProperties)));

    /// <summary>Gets the formatting of the paragraph after inheritance (FR-TXT-130).</summary>
    /// <returns>An immutable snapshot, cached until the presentation changes. Safe to call from several threads while nothing changes the presentation.</returns>
    public EffectiveParagraphProperties GetEffective()
    {
        return s_effective.Get(this);
    }

    /// <summary>Gets the bullet of the paragraph after inheritance (FR-TXT-065).</summary>
    /// <returns>An immutable snapshot, cached until the presentation changes.</returns>
    public EffectiveBullet GetEffectiveBullet()
    {
        return s_effectiveBullet.Get(this);
    }

    /// <summary>Gets the formatting of the paragraph end (<see cref="EndProperties"/>) after inheritance, with the same chain as a run (FR-TXT-143).</summary>
    /// <returns>An immutable snapshot, cached until the presentation changes.</returns>
    public EffectiveRunProperties GetEffectiveEndProperties()
    {
        return s_effectiveEnd.Get(this);
    }
}

/// <content>The effective values.</content>
public sealed partial class TextBody
{
    private static readonly EffectiveGroup<TextBody, EffectiveTextBodyProperties> s_effective =
        new("EffectiveTextBodyProperties", static body => BodyPropertiesResolver.Resolve(new TextQuery(TextScope.Of(body), 0, null, null)));

    /// <summary>Gets the body properties after inheritance (FR-TXT-139).</summary>
    /// <returns>An immutable snapshot, cached until the presentation changes. Safe to call from several threads while nothing changes the presentation.</returns>
    public EffectiveTextBodyProperties GetEffective()
    {
        return s_effective.Get(this);
    }
}

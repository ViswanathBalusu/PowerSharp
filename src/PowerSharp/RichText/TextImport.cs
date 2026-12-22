// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Diagnostics;
using PowerSharp.Pictures;

namespace PowerSharp.RichText;

/// <summary>
/// What text takes along when it comes to another slide or presentation (spec 11 FR-TXT-195, spec 01 section 6.1). A link is a value
/// without a relationship ID, so the save of the target part creates its relationship there; only a jump to a slide or custom show names
/// a node, which has to be one of the destination (FR-DOM-225). Text and shape import use this class for their links.
/// </summary>
internal static class TextImport
{
    /// <summary>Gets the translation of link targets into a presentation, as <c>Shape.CopyHyperlinksFrom</c> and <see cref="TextCloneMap"/> take it.</summary>
    /// <param name="destination">The presentation the copy goes to.</param>
    /// <param name="counterparts">Gives the slide or custom show of the destination that stands for one of the source, or <see langword="null"/>; without it there are none.</param>
    /// <returns>A map that keeps the nodes of the destination, and gives <see langword="null"/>, which makes the link do nothing, for a node without counterpart.</returns>
    internal static Func<ModelNode, ModelNode?> MapTargets(Presentation destination, Func<ModelNode, ModelNode?>? counterparts = null)
    {
        ArgumentNullException.ThrowIfNull(destination);
        return node => ReferenceEquals(node.Presentation, destination) ? node : counterparts?.Invoke(node);
    }

    /// <summary>Creates the map for <see cref="TextBody.Clone(TextCloneMap?)"/> and <see cref="Paragraph.Clone(TextCloneMap?)"/> of text that goes to <paramref name="destination"/>.</summary>
    /// <param name="destination">The presentation the copy goes to.</param>
    /// <param name="counterparts">See <see cref="MapTargets"/>.</param>
    /// <param name="relationshipId">The translation of the relationship IDs of preserved payloads, or <see langword="null"/>.</param>
    /// <param name="image">The translation of picture bullet images, or <see langword="null"/>.</param>
    /// <returns>The map.</returns>
    internal static TextCloneMap CreateMap(
        Presentation destination,
        Func<ModelNode, ModelNode?>? counterparts = null,
        Func<string, string?>? relationshipId = null,
        Func<ImageReference, ImageReference?>? image = null)
    {
        return new TextCloneMap(relationshipId, MapTargets(destination, counterparts), image);
    }

    /// <summary>
    /// Makes the links of a detached paragraph that is about to come into a presentation valid there: a jump to a slide or custom show of
    /// another presentation does nothing, with PS0703. Text of a body that is in no presentation keeps its links.
    /// </summary>
    /// <param name="paragraph">A detached paragraph.</param>
    /// <param name="destination">The presentation, or <see langword="null"/>.</param>
    internal static void Adopt(Paragraph paragraph, Presentation? destination)
    {
        if (destination is null)
        {
            return;
        }

        foreach (InlineItem item in paragraph.Items)
        {
            Adopt(item, destination);
        }

        Adopt(paragraph.EndProperties, destination);
    }

    /// <summary>Does what <see cref="Adopt(Paragraph, Presentation?)"/> does for a whole body that is about to get an owner, with its list style.</summary>
    /// <param name="body">A detached body, or <see langword="null"/>.</param>
    /// <param name="destination">The presentation of the owner, or <see langword="null"/>.</param>
    internal static void Adopt(TextBody? body, Presentation? destination)
    {
        if (body is null || destination is null || body.Parent is not null)
        {
            return;
        }

        foreach (Paragraph paragraph in body.Paragraphs)
        {
            Adopt(paragraph, destination);
        }

        Adopt(body.ListStyle.DefaultLevel, destination);
        for (int level = 0; level < ListStyle.LevelCount; level++)
        {
            Adopt(body.ListStyle.GetLevel(level), destination);
        }
    }

    /// <summary>Does what <see cref="Adopt(Paragraph, Presentation?)"/> does for one detached item.</summary>
    /// <param name="item">A detached item, or one of a detached paragraph.</param>
    /// <param name="destination">The presentation, or <see langword="null"/>.</param>
    internal static void Adopt(InlineItem item, Presentation? destination)
    {
        if (destination is not null && RunSplitter.PropertiesOf(item) is { } properties)
        {
            Adopt(properties, destination);
        }
    }

    private static void Adopt(ParagraphProperties? level, Presentation destination)
    {
        if (level?.DefaultRunPropertiesOrNull is { } properties)
        {
            Adopt(properties, destination);
        }
    }

    private static void Adopt(RunProperties properties, Presentation destination)
    {
        properties.ClickHyperlink = Import(properties.ClickHyperlink, destination);
        properties.HoverHyperlink = Import(properties.HoverHyperlink, destination);
    }

    private static Hyperlink? Import(Hyperlink? link, Presentation destination)
    {
        // A slide that is in no presentation yet, as while a file is read, is not foreign.
        ModelNode? target = (ModelNode?)link?.TargetSlide ?? link?.CustomShowTarget;
        if (target?.Presentation is not { } home || ReferenceEquals(home, destination))
        {
            return link;
        }

        destination.EditDiagnostics?.Report(DiagnosticDescriptors.HyperlinkTargetRemoved);
        return HyperlinkRetargeting.Retarget(link, static _ => null);
    }
}

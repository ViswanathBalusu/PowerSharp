// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Disclosure;
using PowerSharp.Shapes;

namespace PowerSharp.Inspection.Detectors;

/// <summary>Finds the slides with AI-generated content that no disclosure tells of (spec 40 FR-ENH-165, T40.24.05).</summary>
internal static class AiContentDetector
{
    /// <summary>The content type of a C2PA manifest store in a presentation (FR-ENH-162).</summary>
    internal const string ManifestContentType = "application/vnd.powersharp.c2pa+cbor";

    /// <summary>Gives the finding of the inspector: the slides without the disclosure that the policy asks for.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options.</param>
    /// <returns>One finding, or none.</returns>
    internal static IEnumerable<InspectionFinding> Detect(Presentation presentation, InspectionOptions options)
    {
        if (!options.Categories.Contains(InspectionCategory.AiContentWithoutDisclosure))
        {
            yield break;
        }

        IReadOnlyList<Slide> slides = Find(presentation, options.AiDisclosure, DisclosureOptions.DefaultText);
        if (slides.Count > 0)
        {
            yield return new InspectionFinding(
                InspectionCategory.AiContentWithoutDisclosure,
                slides.Count,
                slides.Select(static slide => ElementRef.Of(slide)),
                detail: slides.Count.ToString(CultureInfo.InvariantCulture) + (slides.Count == 1 ? " slide" : " slides") + " with AI-generated content and no disclosure");
        }
    }

    /// <summary>Lists the slides that a policy objects to.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="policy">The policy.</param>
    /// <param name="text">The words that count as a disclosure.</param>
    /// <returns>The slides in their order.</returns>
    internal static IReadOnlyList<Slide> Find(Presentation presentation, AiDisclosurePolicy policy, string text)
    {
        if (policy == AiDisclosurePolicy.None || (policy != AiDisclosurePolicy.VisibleText && HasManifest(presentation)))
        {
            return [];
        }

        IReadOnlyList<Slide> slides = AiContentMarking.FindSlides(presentation);
        return policy == AiDisclosurePolicy.Manifest ? slides : [.. slides.Where(slide => !HasText(slide, text))];
    }

    private static bool HasManifest(Presentation presentation)
    {
        return presentation.PreservedContent.Parts.Any(static part => string.Equals(part.ContentType, ManifestContentType, StringComparison.OrdinalIgnoreCase));
    }

    // Also a text that a person wrote counts. A hidden one does not: nobody sees it.
    private static bool HasText(Slide slide, string text)
    {
        return slide.Shapes.Descendants().Any(shape => shape is AutoShape { TextBody: { } body }
            && !IsHidden(shape)
            && body.GetPlainText() is { } content
            && (content.Contains(text, StringComparison.OrdinalIgnoreCase) || (DisclosureStamper.IsStamp(shape) && !string.IsNullOrWhiteSpace(content))));
    }

    private static bool IsHidden(Shape shape)
    {
        for (ModelNode? node = shape; node is not null; node = node.Parent)
        {
            if (node is Shape { IsHidden: true })
            {
                return true;
            }
        }

        return false;
    }
}

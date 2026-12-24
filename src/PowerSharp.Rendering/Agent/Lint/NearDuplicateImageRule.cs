// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Lint.Pictures;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Rendering.Images;

namespace PowerSharp.Rendering.Lint;

/// <summary>
/// PSL1408: an image that looks like one the deck shows before it, but is stored a second time (spec 14 section 12.4). Because its operation replaces the image, the rule wants more
/// than near hashes: the shape and the mean colours have to be the same too.
/// </summary>
internal sealed class NearDuplicateImageRule : ILintRule
{
    // An image never changes, so what was measured holds as long as the image lives; null inside means that it has no look.
    private static readonly ConditionalWeakTable<PresentationImage, StrongBox<ImageLook?>> s_looks = [];

    public LintRuleDescriptor Descriptor { get; } = new(
        "PSL1408",
        LintRuleTarget.Deck,
        [new("maxDistance", NearDuplicateFinder.DefaultMaxDistance, 0, 64, "The number of bits in which the difference hashes of two copies differ at most.")]);

    public void Check(LintContext context)
    {
        int distance = (int)context.GetThreshold("maxDistance");
        var seen = new HashSet<PresentationImage>();
        var originals = new List<(PresentationImage Image, ImageLook Look)>();
        foreach (Slide slide in context.Presentation.Slides)
        {
            foreach ((ElementRef target, PictureFill fill, _) in PictureUses.OfSlide(slide))
            {
                if (fill.Blip.Image is not { } reference
                    || context.Presentation.Images.FindForUse(reference) is not { } image
                    || !seen.Add(image)
                    || LookOf(image, context.CancellationToken) is not { } look)
                {
                    continue;
                }

                int index = originals.FindIndex(original => look.IsCopyOf(original.Look, distance));
                if (index < 0)
                {
                    originals.Add((image, look));
                    continue;
                }

                PresentationImage earlier = originals[index].Image;
                context.Report(
                    target,
                    "The image {image} looks like {earlier}, which the deck already has.",
                    [new LintValue("image", image.Ref), new LintValue("earlier", earlier.Ref)],
                    [new ReplaceImageOperation { Target = image.Ref, Source = new ImageSourceSpecJson { Image = earlier.Ref } }]);
            }
        }
    }

    private static ImageLook? LookOf(PresentationImage image, CancellationToken cancellationToken)
    {
        if (!s_looks.TryGetValue(image, out StrongBox<ImageLook?>? look))
        {
            look = new StrongBox<ImageLook?>(NearDuplicateFinder.TryGetLook(image, cancellationToken));
            s_looks.AddOrUpdate(image, look);
        }

        return look.Value;
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Disclosure;
using PowerSharp.Pictures;
using PowerSharp.Provenance.Verification;

namespace PowerSharp.Provenance.Agent;

/// <summary>What a presentation and its images say of their origin; the source of the tool and of the DeckView summary.</summary>
internal sealed class DeckProvenance
{
    /// <summary>The content type of the manifest part of a presentation (FR-ENH-162).</summary>
    internal const string ManifestContentType = "application/vnd.powersharp.c2pa+cbor";

    /// <summary>Why the manifest of a presentation has no state.</summary>
    internal const string NotCheckedReason = "How a manifest is bound to the bytes of a presentation is not defined yet, so it cannot be checked.";

    private DeckProvenance(bool hasManifest, int imageCount, IReadOnlyList<ImageProvenance> images, IReadOnlyList<AiChangeSet> records)
    {
        HasManifest = hasManifest;
        ImageCount = imageCount;
        Images = images;
        Records = records;
    }

    /// <summary>Gets whether the presentation has a manifest part.</summary>
    public bool HasManifest { get; }

    /// <summary>Gets the number of images that the document uses. An added image that nothing uses is not part of it.</summary>
    public int ImageCount { get; }

    /// <summary>Gets the images with a manifest or a mark, in document order.</summary>
    public IReadOnlyList<ImageProvenance> Images { get; }

    /// <summary>Gets the records of what models made.</summary>
    public IReadOnlyList<AiChangeSet> Records { get; }

    /// <summary>Reads everything.</summary>
    /// <param name="presentation">The presentation, which is not changed.</param>
    /// <param name="options">The options.</param>
    /// <returns>The result.</returns>
    public static DeckProvenance Read(Presentation presentation, ProvenanceVerifierOptions options)
    {
        var images = new List<ImageProvenance>();
        int count = 0;
        foreach (PresentationImage image in presentation.Images.Where(static image => image.Usages.Count > 0))
        {
            count++;
            VerificationResult result = ProvenanceVerifier.Verify(image.ReadAllBytes(), options);
            string? mark = AiContentMarking.GetDigitalSourceType(image);
            if (result.Status != ManifestStatus.None || mark is not null)
            {
                images.Add(new ImageProvenance(image.Ref, result, mark));
            }
        }

        return new DeckProvenance(
            presentation.PreservedContent.Parts.Any(static part => string.Equals(part.ContentType, ManifestContentType, StringComparison.OrdinalIgnoreCase)),
            count,
            images,
            AiContentMarking.GetChangeSets(presentation));
    }

    /// <summary>One image.</summary>
    /// <param name="Ref">The name that the agent interface has for the image.</param>
    /// <param name="Manifest">The result of the check.</param>
    /// <param name="SourceType">The digital source type of the metadata, which nobody signed.</param>
    internal sealed record ImageProvenance(string Ref, VerificationResult Manifest, string? SourceType)
    {
        /// <summary>Gets whether the image says that a model made it or parts of it. An invalid manifest says nothing.</summary>
        public bool IsAiGenerated => Manifest.IsAiGenerated
            || SourceType is Provenance.Manifest.DigitalSourceTypes.TrainedAlgorithmicMedia or Provenance.Manifest.DigitalSourceTypes.CompositeWithTrainedAlgorithmicMedia;
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Disclosure;
using PowerSharp.Formats.Pptx.CustomParts;
using PowerSharp.Pictures;
using PowerSharp.Provenance.Verification;

namespace PowerSharp.Provenance.Agent;

/// <summary>What a presentation and its images say of their origin; the source of the tool and of the DeckView summary.</summary>
internal sealed class DeckProvenance
{
    private const string NoFileReason = "The file that the deck was loaded from is not open any more, so its manifest cannot be checked.";

    private DeckProvenance(VerificationResult? manifest, string? notCheckedReason, bool isSigned, int imageCount, IReadOnlyList<ImageProvenance> images, IReadOnlyList<AiChangeSet> records)
    {
        Manifest = manifest;
        NotCheckedReason = notCheckedReason;
        IsSigned = isSigned;
        ImageCount = imageCount;
        Images = images;
        Records = records;
    }

    /// <summary>Gets the result of the check of the file that the presentation was loaded from, or <see langword="null"/> when it was not checked. Changes since then are not part of it.</summary>
    public VerificationResult? Manifest { get; }

    /// <summary>Gets why the manifest of the presentation was not checked, or <see langword="null"/>.</summary>
    public string? NotCheckedReason { get; }

    /// <summary>Gets whether the presentation has a manifest part.</summary>
    public bool HasManifest => NotCheckedReason is not null || Manifest is not null;

    /// <summary>Gets the state of the manifest: none, valid, invalid or notChecked.</summary>
    public string Status => NotCheckedReason is not null ? "notChecked" : ReadProvenanceTool.NameOf(Manifest?.Status ?? ManifestStatus.None);

    /// <summary>Gets whether files that are saved from now on get a signed manifest (<c>addProvenance</c>).</summary>
    public bool IsSigned { get; }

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

        (VerificationResult? manifest, string? reason) = Check(presentation, options);
        return new DeckProvenance(
            manifest,
            reason,
            presentation.PackageSealer is DeckSealer,
            count,
            images,
            AiContentMarking.GetChangeSets(presentation));
    }

    // The manifest is bound to the bytes of the file, which the presentation still has.
    private static (VerificationResult? Manifest, string? Reason) Check(Presentation presentation, ProvenanceVerifierOptions options)
    {
        if (!PowerSharpPartTypes.HasProvenance(presentation))
        {
            return default;
        }

        if (presentation.SourcePackage is not { } source)
        {
            return (null, NoFileReason);
        }

        using Stream file = source.Document.OpenRead();
        VerificationResult result = ProvenanceVerifier.VerifyStream(file, options);

        // The part is there, so an archive in which the headers do not lead to it is not as it was signed.
        return (result.Status == ManifestStatus.None ? new VerificationResult(ManifestStatus.Invalid, ManifestLocation.Pptx, "The file is no package in which a manifest can be checked.") : result, null);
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

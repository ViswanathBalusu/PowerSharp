// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Disclosure;
using PowerSharp.Provenance.Verification;

namespace PowerSharp.Provenance.Agent;

/// <summary>
/// Adds the member <c>provenance</c> to the deck node of a <c>DeckView</c> of level <see cref="DetailLevel.Full"/> (spec 40 FR-ENH-908, T40.24.02): whether the deck has a manifest
/// and whether the file it was loaded from is as it was signed, how many images have a valid or an invalid one, and what models made. <see cref="ReadProvenanceTool"/> has the details.
/// </summary>
/// <param name="options">The anchors, the limits and the clock, or <see langword="null"/> for the default ones.</param>
/// <example>
/// <code>
/// var options = new DescribeOptions(DetailLevel.Full) { Contributors = new ProvenanceDeckViewContributor().WithDefaults() };
/// </code>
/// </example>
public sealed class ProvenanceDeckViewContributor(ProvenanceVerifierOptions? options = null) : DeckViewContributor<Presentation>
{
    private static readonly DeckViewField s_provenance = new("provenance", DetailLevel.Full);

    /// <inheritdoc/>
    public override IReadOnlyList<DeckViewField> Fields { get; } = [s_provenance];

    /// <summary>Makes a set of the default contributors and this one.</summary>
    /// <returns>The set, for <see cref="DescribeOptions.Contributors"/>.</returns>
    public DeckViewContributors WithDefaults()
    {
        return new DeckViewContributors([.. DeckViewContributors.Default.Contributors, this]);
    }

    /// <inheritdoc/>
    protected override void ContributeCore(Presentation node, DeckViewNodeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(builder);
        if (!builder.Includes(s_provenance))
        {
            return;
        }

        var provenance = DeckProvenance.Read(node, options ?? ProvenanceVerifierOptions.Default);
        var members = new List<KeyValuePair<string, DeckViewValue>>
        {
            new("manifest", DeckViewValue.FromBoolean(provenance.HasManifest)),
            new("status", DeckViewValue.FromToken(provenance.Status)),
        };
        if (provenance.Manifest is { Status: ManifestStatus.Valid } manifest)
        {
            members.Add(new("trust", DeckViewValue.FromToken(ReadProvenanceTool.NameOf(manifest.Trust))));
            members.Add(new("aiGenerated", DeckViewValue.FromBoolean(manifest.IsAiGenerated)));
        }

        if (provenance.IsSigned)
        {
            members.Add(new("signsOnSave", DeckViewValue.FromBoolean(true)));
        }

        AddCount(members, "validImages", provenance.Images.Count(static image => image.Manifest.Status == ManifestStatus.Valid));
        AddCount(members, "trustedImages", provenance.Images.Count(static image => image.Manifest.Trust == SignerTrust.Trusted));
        AddCount(members, "invalidImages", provenance.Images.Count(static image => image.Manifest.Status == ManifestStatus.Invalid));
        AddCount(members, "aiGeneratedImages", provenance.Images.Count(static image => image.IsAiGenerated));
        AddCount(members, "aiGeneratedSlides", AiContentMarking.FindSlides(node).Count);
        _ = builder.Set(s_provenance, DeckViewValue.FromObject(new DeckViewObject(members)));
    }

    private static void AddCount(List<KeyValuePair<string, DeckViewValue>> members, string name, int count)
    {
        if (count > 0)
        {
            members.Add(new(name, DeckViewValue.FromInteger(count)));
        }
    }
}

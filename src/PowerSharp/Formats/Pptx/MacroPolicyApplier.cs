// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Vba;

namespace PowerSharp.Formats.Pptx;

/// <summary>What <see cref="MacroPolicyApplier.Apply"/> decided and the candidates it leaves for <see cref="PartPlan.Build"/>.</summary>
/// <param name="Vba">The plan of the VBA project: the outcome, the part, its relationship, its bytes and the main content type of the variant.</param>
/// <param name="Candidates">
/// The parts the save would write, in the order they were given: the presentation part with the content type of the variant and the vbaProject
/// relationship the plan wants, the <c>vbaProject.bin</c> part of the plan in the place of the one the source had (or at the end when it had none), and
/// no stale <c>vbaProject.bin</c> candidate. A new list; the one that was passed is not changed.
/// </param>
/// <param name="Hyperlinks">
/// The macro actions that the save writes as <see cref="Hyperlink.None"/> (FR-VBA-101), when the project was dropped and the presentation was given;
/// otherwise <see langword="null"/>.
/// </param>
internal sealed record MacroPolicyResult(VbaPartPlan Vba, List<PartPlanEntry> Candidates, MacroHyperlinkCleanup? Hyperlinks)
{
    /// <summary>Gets what the plan decided about the VBA project.</summary>
    public VbaPartOutcome Outcome => Vba.Outcome;

    /// <summary>Gets the bytes of the <c>vbaProject.bin</c> part, which <c>IPptxPartContent.GetBlob</c> returns for the part, or <see langword="null"/> when none is written.</summary>
    public IBlobSource? Content => Vba.Content;
}

/// <summary>
/// Applies the macro policy of a PPTX-family save to the candidates of the plan (spec 21 FR-PPTX-161, FR-PPTX-162, section 5.1): the one step between
/// <see cref="PptxWriter.ResolveVariant"/> and <see cref="PartPlan.Build"/> that decides what happens to the VBA project, its part and its relationship.
/// </summary>
/// <remarks>
/// <para>
/// <b>What it does.</b> It asks <see cref="MacroFreeSavePolicy"/> and <see cref="VbaPartWriter"/> (the decision and the part of T33.04.04 and T33.05.01,
/// which this does not repeat) and puts the answer into the candidates. A macro-free variant with a project drops the project: the
/// <c>vbaProject.bin</c> candidate leaves the list, the vbaProject relationship leaves the presentation part, so that <see cref="PartPlan.Build"/> drops
/// the parts that only the project led to (its signature parts), and <c>PS3306</c> is reported once. With <see cref="VbaRemovalPolicy.Fail"/> the call
/// throws <see cref="FeatureNotSupportedException"/> before it returns anything, so nothing was planned, let alone written. A macro-enabled variant
/// keeps the project (FR-VBA-102) and one without a project writes neither part nor relationship and reports nothing (FR-PPTX-162). The presentation
/// part gets the main content type of the variant in every case, so the caller need not apply <see cref="PptxWriter.ApplyVariant"/> as well.
/// </para>
/// <para>
/// <b>One policy, one code.</b> The task text of T21.05.03 and an earlier edition of FR-PPTX-161 say <c>PS2115</c>. Spec 33 FR-VBA-100 governs and
/// names <c>PS3306</c>, and <see cref="MacroFreeSavePolicy"/> documents the same decision, so this reports <c>PS3306</c> and never <c>PS2115</c>. The
/// stricter <see cref="PptxSaveOptions.Macros"/> still applies to the PPTX family through <see cref="MacroFreeSavePolicy.Resolve"/>.
/// </para>
/// <para>
/// <b>ActiveX.</b> The spec says a drop also removes the macro bindings of dependent ActiveX binaries, but no part of an ActiveX control stores a
/// macro binding: a control is an <c>ax:ocx</c> part with its property bag or binary persistence (spec 15 section 5.3), and the code that answers its
/// events lives in the VBA project, found by the control's name. Dropping the project therefore leaves nothing in the control parts to remove, and
/// they stay as they are, byte for byte (SR-MED-042), as PowerPoint keeps controls in a macro-free file. The macro actions of shapes and text are the
/// other dependent of the project; when the presentation is given, <see cref="MacroPolicyResult.Hyperlinks"/> carries them for the writers and reports
/// each as part of the one <c>PS3306</c> (FR-VBA-101).
/// </para>
/// <para>
/// The model is not changed, and neither is the list that is passed in.
/// </para>
/// </remarks>
internal static class MacroPolicyApplier
{
    /// <summary>Applies the macro policy of a save to the candidates of its plan.</summary>
    /// <param name="candidates">The parts the model and the writers would write, with exactly one presentation part. A <c>vbaProject.bin</c> candidate may be among them.</param>
    /// <param name="variant">The variant of the save, from <see cref="PptxWriter.ResolveVariant"/>.</param>
    /// <param name="project">The VBA project of the model, or <see langword="null"/> for none.</param>
    /// <param name="options">The options of the save: <see cref="SaveOptions.Vba"/> and <see cref="SaveOptions.Pptx"/>.</param>
    /// <param name="scope">The operation of the save, for the diagnostic and the serialization of the project.</param>
    /// <param name="presentation">The presentation, to find the macro actions of a dropped project, or <see langword="null"/> to leave them to the caller.</param>
    /// <param name="sourcePart">The part the project was loaded from, or <see langword="null"/> (see <see cref="VbaPartWriter.Plan"/>).</param>
    /// <param name="signatureRelationships">The relationships from the project part to the signature parts that the save keeps, or default for none.</param>
    /// <returns>The plan of the project and the candidates to build the plan of the save from.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="candidates"/>, <paramref name="variant"/>, <paramref name="options"/> or <paramref name="scope"/> is <see langword="null"/>, or <paramref name="candidates"/> holds <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="candidates"/> holds no presentation part or more than one, or <paramref name="variant"/> is not one of the six variants.
    /// </exception>
    /// <exception cref="FeatureNotSupportedException">
    /// The project would be dropped and the policy is <c>Fail</c> (<c>PS3306</c>, reported first), or the project holds a character its code page cannot encode (<c>PS3305</c>).
    /// </exception>
    internal static MacroPolicyResult Apply(
        IReadOnlyList<PartPlanEntry> candidates,
        PptxVariant variant,
        VbaProject? project,
        SaveOptions options,
        OperationScope scope,
        Presentation? presentation = null,
        PartName? sourcePart = null,
        ImmutableArray<Relationship> signatureRelationships = default)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(variant);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);

        int mainIndex = -1;
        for (int i = 0; i < candidates.Count; i++)
        {
            PartPlanEntry candidate = candidates[i];
            ArgumentNullException.ThrowIfNull(candidate, nameof(candidates));
            if (candidate.Kind != PartKind.Presentation)
            {
                continue;
            }

            if (mainIndex >= 0)
            {
                throw new ArgumentException("The candidates hold more than one presentation part.", nameof(candidates));
            }

            mainIndex = i;
        }

        if (mainIndex < 0)
        {
            throw new ArgumentException("The candidates hold no presentation part.", nameof(candidates));
        }

        // The decision comes first: with Fail it throws here, before anything is built.
        VbaRemovalPolicy policy = MacroFreeSavePolicy.Resolve(options, variant.Format);
        VbaPartPlan vba = VbaPartWriter.Plan(variant.Format, project, candidates[mainIndex].Name, policy, scope, sourcePart, signatureRelationships);
        MacroHyperlinkCleanup? hyperlinks = vba.Outcome == VbaPartOutcome.Dropped && presentation is not null
            ? MacroHyperlinkCleanup.Plan(presentation, scope, VbaPartWriter.PartNameValue)
            : null;

        var result = new List<PartPlanEntry>(candidates.Count + 1);
        bool placed = false;
        for (int i = 0; i < candidates.Count; i++)
        {
            PartPlanEntry candidate = candidates[i];
            if (i == mainIndex)
            {
                result.Add(vba.ApplyTo(candidate));
            }
            else if (candidate.Kind != PartKind.VbaProject)
            {
                result.Add(candidate);
            }
            else if (vba.Entry is { } entry && candidate.Name == entry.Name)
            {
                // The project part of the source, under the name the save writes: the plan's entry takes its place.
                result.Add(entry);
                placed = true;
            }

            // Any other project candidate is stale: the model's project is the one that counts, so a dropped or renamed one is not planned.
        }

        if (vba.Entry is { } added && !placed)
        {
            result.Add(added);
        }

        return new MacroPolicyResult(vba, result, hyperlinks);
    }
}

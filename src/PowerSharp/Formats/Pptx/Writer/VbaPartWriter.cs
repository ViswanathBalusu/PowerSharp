// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Vba;

namespace PowerSharp.Formats.Pptx.Writer;

/// <summary>What <see cref="VbaPartWriter.Plan"/> decided about the VBA project of a save.</summary>
internal enum VbaPartOutcome
{
    /// <summary>The presentation has no VBA project, so there is no part. Saving to a macro-enabled variant without a project is allowed (FR-PPTX-162).</summary>
    NoProject = 0,

    /// <summary>The project is written as the <c>vbaProject.bin</c> part, with its relationship from the presentation part (FR-VBA-090).</summary>
    Emitted,

    /// <summary>The target variant cannot carry macros and the policy drops the project: no part, no relationship, PS2115 reported (FR-PPTX-161).</summary>
    Dropped,
}

/// <summary>
/// The plan of the VBA project of a PPTX-family save: the part, its relationship and the main-part content type that go with the target variant
/// (spec 33 FR-VBA-090, SR-VBA-007, SR-VBA-008; spec 21 FR-PPTX-160 to FR-PPTX-162).
/// </summary>
/// <param name="Variant">The target variant; its <see cref="PptxVariant.MainContentType"/> is the one the presentation part is written with.</param>
/// <param name="Outcome">What the plan decided.</param>
/// <param name="Entry">The <c>vbaProject.bin</c> candidate for <c>PartPlan.Build</c> when <paramref name="Outcome"/> is <see cref="VbaPartOutcome.Emitted"/>; otherwise <see langword="null"/>.</param>
/// <param name="Relationship">The relationship from the presentation part to <paramref name="Entry"/> (with the identifier <see cref="VbaPartWriter.PendingRelationshipId"/> until <see cref="ApplyTo"/> numbers it); otherwise <see langword="null"/>.</param>
/// <param name="Content">The bytes of the part, which the <c>IPptxPartContent.GetBlob</c> of the save returns for <paramref name="Entry"/>; otherwise <see langword="null"/>.</param>
internal sealed record VbaPartPlan(PptxVariant Variant, VbaPartOutcome Outcome, PartPlanEntry? Entry, Relationship? Relationship, IBlobSource? Content)
{
    /// <summary>Gets the content type of the presentation part for the target variant (FR-PPTX-160).</summary>
    public string MainContentType => Variant.MainContentType;

    /// <summary>
    /// Applies the plan to the presentation part's candidate: the content type of the target variant, and its relationships with the vbaProject
    /// relationship (SR-VBA-008) in place: kept under its identifier when the part had one, added with the next free <c>rId</c> otherwise, and
    /// removed when the plan emits no part.
    /// </summary>
    /// <param name="presentation">The candidate of the presentation part, as the model would write it.</param>
    /// <returns>The candidate with its content type and relationships set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="presentation"/> is not the presentation part, or its relationships are not initialized.</exception>
    public PartPlanEntry ApplyTo(PartPlanEntry presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        if (presentation.Kind != PartKind.Presentation)
        {
            throw new ArgumentException("The part is not the presentation part.", nameof(presentation));
        }

        if (presentation.Part.Relationships.IsDefault)
        {
            throw new ArgumentException("The relationships of the presentation part are not initialized.", nameof(presentation));
        }

        ImmutableArray<Relationship> relationships = VbaPartWriter.WithRelationship(presentation.Part.Relationships, Relationship);
        return presentation with { Part = presentation.Part with { ContentType = MainContentType, Relationships = relationships } };
    }
}

/// <summary>
/// Places the VBA project in a PPTX-family package: the <c>vbaProject.bin</c> part with its content type, the relationship from the presentation
/// part, and the macro-enabled main content type (spec 33 FR-VBA-090, SR-VBA-007, SR-VBA-008; spec 21 FR-PPTX-160 to FR-PPTX-162, section 5).
/// </summary>
/// <remarks>
/// <para>
/// <b>What the PPTX writer calls.</b> This is a component of the save, not a writer of its own: before <c>PartPlan.Build</c> the save calls
/// <see cref="Plan"/> with the target format, the model's project and the save options' <c>Macros</c> policy, adds <see cref="VbaPartPlan.Entry"/> to the
/// candidates, passes the presentation candidate through <see cref="VbaPartPlan.ApplyTo"/>, and answers <c>IPptxPartContent.GetBlob</c> for that entry
/// with <see cref="VbaPartPlan.Content"/>. The main part content type of the target variant is then the one that <c>[Content_Types].xml</c> gets
/// (FR-PPTX-160), and the <c>vbaProject.bin</c> part gets an override for <c>application/vnd.ms-office.vbaProject</c> through the same builder, as any
/// part does, so no special case exists in the writer of the archive.
/// </para>
/// <para>
/// <b>Macro-free variants.</b> A project cannot be written into PPTX, PPSX or POTX (FR-VBA-090). With <see cref="MacroPolicy.Fail"/> the plan reports
/// PS2115 and throws <see cref="FeatureNotSupportedException"/> before any output exists; with <see cref="MacroPolicy.DropWithWarning"/> it reports
/// PS2115 once, plans no part and removes the relationship. A macro-enabled variant without a project is allowed and writes neither part nor
/// relationship (FR-PPTX-162).
/// </para>
/// <para>
/// <b>Bytes.</b> The part is the compound file of <see cref="VbaProject.ToBinary()"/>, which decides itself whether the project is written source-only or
/// copied verbatim (FR-VBA-086). When the project was loaded from a part of the source (<c>sourcePart</c>) and is unedited, the candidate carries that
/// source, so that the planner copies the compressed entry verbatim and the project is not serialized at all unless the plan rewrites the part; otherwise
/// the bytes are built when the plan is made, so that a project that cannot be written (PS3305, a limit) fails before any entry is written.
/// </para>
/// <para>
/// <b>Signatures.</b> The relationships of the signature parts of the project belong to <c>vbaProject.bin</c> (SR-VBA-008); the caller passes the ones it
/// keeps and they are written with the part. Dropping the signatures of an edited project (PS3308) is the concern of the signature writer.
/// </para>
/// </remarks>
internal static class VbaPartWriter
{
    /// <summary>The name of the VBA project part (spec 21 section 5, the table row of the VBA project).</summary>
    internal const string PartNameValue = "/ppt/vbaProject.bin";

    /// <summary>The content type of <c>vbaProject.bin</c> (SR-VBA-007).</summary>
    internal const string ProjectContentType = "application/vnd.ms-office.vbaProject";

    /// <summary>The relationship type from the presentation part to <c>vbaProject.bin</c>, in the Transitional and the Strict vocabulary alike (SR-VBA-008).</summary>
    internal const string ProjectRelationshipType = "http://schemas.microsoft.com/office/2006/relationships/vbaProject";

    /// <summary>The content type of the legacy signature part (SR-VBA-007).</summary>
    internal const string LegacySignatureContentType = "application/vnd.ms-office.vbaProjectSignature";

    /// <summary>The content type of the agile signature part (SR-VBA-007). Written from [MS-OVBA], which the repository does not hold.</summary>
    internal const string AgileSignatureContentType = "application/vnd.ms-office.vbaProjectSignatureAgile";

    /// <summary>The content type of the V3 signature part (SR-VBA-007). Written from [MS-OVBA], which the repository does not hold.</summary>
    internal const string V3SignatureContentType = "application/vnd.ms-office.vbaProjectSignatureV3";

    /// <summary>The relationship type from <c>vbaProject.bin</c> to the legacy signature part (SR-VBA-008).</summary>
    internal const string LegacySignatureRelationshipType = "http://schemas.microsoft.com/office/2006/relationships/vbaProjectSignature";

    /// <summary>The relationship type from <c>vbaProject.bin</c> to the agile signature part (SR-VBA-008). Written from [MS-OVBA], which the repository does not hold.</summary>
    internal const string AgileSignatureRelationshipType = "http://schemas.microsoft.com/office/2014/relationships/vbaProjectSignatureAgile";

    /// <summary>The relationship type from <c>vbaProject.bin</c> to the V3 signature part (SR-VBA-008). Written from [MS-OVBA], which the repository does not hold.</summary>
    internal const string V3SignatureRelationshipType = "http://schemas.microsoft.com/office/2020/07/relationships/vbaProjectSignatureV3";

    /// <summary>The identifier of the planned relationship until <see cref="VbaPartPlan.ApplyTo"/> numbers it.</summary>
    internal const string PendingRelationshipId = "";

    /// <summary>Plans the VBA project of a save.</summary>
    /// <param name="target">The target format: one of the six variants of the PPTX family.</param>
    /// <param name="project">The VBA project of the model, or <see langword="null"/> for none.</param>
    /// <param name="presentationPart">The name of the presentation part in the saved package, from which the relationship target is written.</param>
    /// <param name="policy">What to do with a project when the target variant cannot carry macros (<c>PptxSaveOptions.Macros</c>).</param>
    /// <param name="scope">The operation of the save: diagnostics for PS2115, and the scope the project is serialized in.</param>
    /// <param name="sourcePart">The part the project was loaded from, or <see langword="null"/> for a project that was not loaded from the source package.</param>
    /// <param name="signatureRelationships">The relationships from <c>vbaProject.bin</c> to its signature parts that the save keeps, or default for none.</param>
    /// <returns>The plan.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="target"/> is not one of the six variants (flat OPC XML has no main content type of its own), or <paramref name="presentationPart"/> is
    /// <c>default</c>.
    /// </exception>
    /// <exception cref="FeatureNotSupportedException">
    /// The project is to be written into a macro-free variant and <paramref name="policy"/> is <see cref="MacroPolicy.Fail"/> (PS2115), or the project holds
    /// a character its code page cannot encode (PS3305).
    /// </exception>
    internal static VbaPartPlan Plan(
        DocumentFormat target,
        VbaProject? project,
        PartName presentationPart,
        MacroPolicy policy,
        OperationScope scope,
        PartName? sourcePart = null,
        ImmutableArray<Relationship> signatureRelationships = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (presentationPart == default)
        {
            throw new ArgumentException("The presentation part name is the default value, which names no part.", nameof(presentationPart));
        }

        if (!PptxVariants.TryGetByFormat(target, out PptxVariant? variant))
        {
            throw new ArgumentException("The format " + target + " is not one of the six variants of the PPTX family, so it has no main content type.", nameof(target));
        }

        if (project is null)
        {
            return new VbaPartPlan(variant, VbaPartOutcome.NoProject, null, null, null);
        }

        var name = PartName.Parse(PartNameValue);
        if (!variant.IsMacroEnabled)
        {
            return RefuseOrDrop(variant, name, policy, scope);
        }

        // The vbaProject type is a Microsoft one, which the Strict vocabulary does not translate, so one type serves every conformance class.
        var relationship = new Relationship(PendingRelationshipId, ProjectRelationshipType, presentationPart.MakeRelative(name), TargetMode.Internal)
        {
            ResolvedTarget = name,
        };

        bool verbatim = sourcePart is not null && !project.IsEdited;
        IBlobSource content = verbatim ? new ProjectBlob(() => project.ToBinary(scope)) : new ProjectBlob(project.ToBinary(scope));
        var part = new PlannedPart(name, ProjectContentType, signatureRelationships.IsDefault ? [] : signatureRelationships)
        {
            Source = sourcePart,
            ContentChanged = project.IsEdited,
        };
        return new VbaPartPlan(variant, VbaPartOutcome.Emitted, new PartPlanEntry(part, PartKind.VbaProject), relationship, content);
    }

    /// <summary>
    /// Sets the vbaProject relationship in the relationships of the presentation part: the existing one is replaced in place and keeps its identifier,
    /// a new one gets the next free <c>rId</c> at the end, and with <see langword="null"/> every vbaProject relationship is removed.
    /// </summary>
    /// <param name="relationships">The relationships of the presentation part.</param>
    /// <param name="relationship">The relationship to the project part, or <see langword="null"/> for none.</param>
    /// <returns>The relationships.</returns>
    /// <exception cref="ArgumentException"><paramref name="relationships"/> is not initialized.</exception>
    internal static ImmutableArray<Relationship> WithRelationship(ImmutableArray<Relationship> relationships, Relationship? relationship)
    {
        if (relationships.IsDefault)
        {
            throw new ArgumentException("The relationships are not initialized.", nameof(relationships));
        }

        ImmutableArray<Relationship>.Builder result = ImmutableArray.CreateBuilder<Relationship>(relationships.Length + 1);
        string? keptId = null;
        var ids = new RelationshipIdAllocator();
        foreach (Relationship existing in relationships)
        {
            if (IsProjectRelationship(existing))
            {
                if (relationship is not null && keptId is null)
                {
                    keptId = existing.Id;
                    result.Add(relationship with { Id = keptId });
                    _ = ids.Reserve(keptId);
                }

                continue;
            }

            _ = ids.Reserve(existing.Id);
            result.Add(existing);
        }

        if (relationship is not null && keptId is null)
        {
            result.Add(relationship with { Id = ids.Allocate() });
        }

        return result.ToImmutable();
    }

    /// <summary>Tells whether a relationship leads from the presentation part to the VBA project (a relationship of the vbaProject type, however it is written).</summary>
    /// <param name="relationship">The relationship.</param>
    /// <returns><see langword="true"/> for a vbaProject relationship.</returns>
    internal static bool IsProjectRelationship(Relationship relationship)
    {
        ArgumentNullException.ThrowIfNull(relationship);
        return string.Equals(relationship.Type, ProjectRelationshipType, StringComparison.Ordinal)
            || string.Equals(relationship.OriginalType, ProjectRelationshipType, StringComparison.Ordinal);
    }

    private static VbaPartPlan RefuseOrDrop(PptxVariant variant, PartName name, MacroPolicy policy, OperationScope scope)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.MacroContentDropped;
        var location = new DiagnosticLocation(PartName: name.Value);
        if (policy == MacroPolicy.Fail)
        {
            string message = "The presentation has a VBA project and the target format " + variant.Format
                + " cannot carry macros; save to a macro-enabled format or set the macro policy to drop the project.";
            scope.Diagnostics.ReportAndThrow(descriptor, new FeatureNotSupportedException(descriptor.Code, message, location), location);
        }

        scope.Diagnostics.Report(descriptor, location);
        return new VbaPartPlan(variant, VbaPartOutcome.Dropped, null, null, null);
    }

    // The bytes of the part, built when first needed when the plan may copy the part from the source instead.
    private sealed class ProjectBlob : IBlobSource
    {
        private readonly Func<byte[]>? _build;
        private byte[]? _bytes;

        internal ProjectBlob(byte[] bytes)
        {
            _bytes = bytes;
        }

        internal ProjectBlob(Func<byte[]> build)
        {
            _build = build;
        }

        public long Length => Bytes().Length;

        public Stream OpenRead()
        {
            return new MemoryStream(Bytes(), writable: false);
        }

        public bool TryGetMemory(out ReadOnlyMemory<byte> memory)
        {
            memory = Bytes();
            return true;
        }

        private byte[] Bytes()
        {
            return _bytes ??= _build!();
        }
    }
}

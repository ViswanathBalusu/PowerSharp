// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Harness;

namespace PowerSharp.Conformance.Pptx;

/// <summary>One normalization that a PPTX round trip may rely on.</summary>
/// <param name="RuleId">The rule of the semantic diff (spec 36 section 6.2).</param>
/// <param name="Kind">What the rule accepts.</param>
/// <param name="Reason">Why a PPTX-family package means the same with and without the difference.</param>
public sealed record PptxNormalization(string RuleId, NormalizationKind Kind, string Reason);

/// <summary>
/// The configuration of the chapter 36 semantic diff for PPTX round trips (T21.16.01, TR-PPTX-002). The rules themselves are the JSON files of
/// <c>Normalizations</c> (SR-TST-010); this class says which of them hold for PPTX and why. <c>docs/testing/pptx-normalizations.md</c> documents the same list.
/// </summary>
public static class PptxNormalizations
{
    /// <summary>Gets the profile of PPTX round trips: the profile of the repository, which holds the generic rules and those of <c>Normalizations/pptx.json</c> (NR-21).</summary>
    public static NormalizationProfile Profile => NormalizationProfile.Default;

    /// <summary>Gets every rule of the profile with its PPTX reason, in the order of the rule IDs.</summary>
    public static IReadOnlyList<PptxNormalization> Documented { get; } =
    [
        new("NR-21-01", NormalizationKind.AddedEmptyElement, "A writer must emit an empty a:effectLst in a p:bgPr without effects (SR-FMT-041), which a background means anyway."),
        new("NR-21-02", NormalizationKind.AddedEmptyElement, "A writer must emit an empty a:lstStyle for a text body whose list style declares nothing (SR-TXT-120)."),
        new("NR-21-03", NormalizationKind.AddedPart, "A writer of the presentation part must add the missing presentation-properties, view-properties and table-styles parts with defaults (FR-PPTX-076)."),
        new("NR-21-04", NormalizationKind.AddedEmptyElement, "A theme writer must always write a:objectDefaults and a:extraClrSchemeLst, empty when the theme has none (SR-THM-001)."),
        new("NR-36-01", NormalizationKind.NamespacePrefixes, "PresentationML and DrawingML names are namespace URI and local name (TR-PPTX-002); PowerSharp declares prefixes in the order of spec 21 section 6.8."),
        new("NR-36-02", NormalizationKind.AttributeOrder, "Attribute order has no meaning (TR-PPTX-002)."),
        new("NR-36-03", NormalizationKind.SchemaDefaults, "A PresentationML or DrawingML attribute with its listed schema default is the same as none (TR-PPTX-002); attributes that inherit when absent are never listed."),
        new("NR-36-04", NormalizationKind.TypedValues, "Producers write booleans as 1 or true and Strict percentages with a percent sign; the value is the same."),
        new("NR-36-05", NormalizationKind.RelationshipIds, "A relationship ID only names a relationship of its part (TR-PPTX-002)."),
        new("NR-36-06", NormalizationKind.UnorderedChildren, "The document property parts docProps/app.xml and docProps/core.xml are xsd:all content models."),
        new("NR-36-07", NormalizationKind.NamespaceSets, "mc:Ignorable and Requires are sets of namespaces; PowerPoint files and PowerSharp list them in different orders."),
        new("NR-36-08", NormalizationKind.InsignificantWhitespace, "Indentation between elements of element-only content, which LibreOffice writes, is not content (TR-PPTX-002); the text of a:t is kept."),
        new("NR-36-09", NormalizationKind.PrologAndComments, "The XML declaration and comments of a part are no part of the presentation."),
        new("NR-36-10", NormalizationKind.ZipContainer, "A rewritten package orders and compresses its ZIP entries as spec 21 section 6.7 says, whatever the producer did."),
        new("NR-36-11", NormalizationKind.ContentTypeForm, "A part has one content type, whether a Default or an Override entry gives it."),
        new("NR-36-12", NormalizationKind.RelationshipOrder, "PowerSharp writes relationships in ascending ID order (SR-PPTX-003); the order has no meaning."),
        new("NR-36-13", NormalizationKind.ModelPrecision, "The model keeps a percentage as whole thousandths of a percent (spec 04), which a Strict file can exceed."),
    ];
}

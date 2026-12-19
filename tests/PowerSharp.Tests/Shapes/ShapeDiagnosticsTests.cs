// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests of the registration of the shape diagnostic codes (spec 09 section 8, FR-SHP-304, T09.17.02). The expected codes, severities and meanings
/// are the rows of the diagnostics table of section 8, not values read back from the registry; the names are those of the registry, which the table
/// does not give.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ShapeDiagnosticsTests
{
    [TestMethod]
    [Requirement("FR-SHP-304")]
    [DataRow("PS0901", "UnknownShapeTreeElementPreserved", DiagnosticSeverity.Info, "Unknown shape-tree element preserved as UnknownShape.")]
    [DataRow("PS0902", "DuplicateShapeIDRepaired", DiagnosticSeverity.Warning, "The duplicate shape ID {oldId} of {name} in {part} was repaired to {newId}.")]
    [DataRow("PS0903", "MissingOrPartialTransform", DiagnosticSeverity.Warning, "Missing or partial transform; components inherited or defaulted.")]
    [DataRow("PS0904", "ZeroChildExtentInGroupTransform", DiagnosticSeverity.Warning, "Zero child extent in a group transform; scale 1 used.")]
    [DataRow("PS0905", "AlternateContentBranchOrFallbackKeptStale", DiagnosticSeverity.Warning, "AlternateContent branch or fallback kept stale after an edit.")]
    [DataRow("PS0906", "UnknownPresetGeometryOrTextWarp", DiagnosticSeverity.Warning, "Unknown preset geometry or text-warp token preserved; rectangle or no warp used.")]
    [DataRow("PS0907", "InvalidGeometry", DiagnosticSeverity.Warning, "Invalid geometry ({reason}); guide {guide}, reference {reference}; affected values evaluate to 0.")]
    [DataRow("PS0908", "ConnectorEndReferencesMissingShape", DiagnosticSeverity.Warning, "Connector end references a missing shape or connection site.")]
    [DataRow("PS0909", "CoordinateOutsideItsSimpleTypeRange", DiagnosticSeverity.Warning, "Coordinate outside its simple-type range clamped.")]
    [DataRow("PS0910", "NonFiniteGeometryResult", DiagnosticSeverity.Warning, "Non-finite geometry result; {dropped} path(s) dropped, the first is path {path}: {reason}.")]
    [DataRow("PS0911", "GroupNestingDeeperThanMaxGroupDepth", DiagnosticSeverity.Warning, "Group nesting deeper than MaxGroupDepth.")]
    public void Codes_OfTheShapeChapter_AreRegisteredOnceWithSeverityAndRemediation(string code, string name, DiagnosticSeverity severity, string message)
    {
        var parsed = DiagnosticCode.Parse(code);

        Assert.AreEqual(1, CodeCatalog.All.Count(info => info.Code == parsed), code + " is registered once.");
        Assert.AreEqual(1, CodeCatalog.All.Count(info => info.Kind == DiagnosticCodeKind.Diagnostic && info.Name == name), name + " is a unique name.");
        Assert.IsTrue(CodeCatalog.TryGet(parsed, out CodeInfo? info));
        Assert.AreEqual(name, info.Name);
        Assert.AreEqual(DiagnosticCodeKind.Diagnostic, info.Kind);
        Assert.AreEqual(9, info.Chapter);
        Assert.AreEqual(severity, info.Severity);
        Assert.AreEqual(message, info.MessageTemplate);
        Assert.IsFalse(info.IsRetired);
        Assert.IsGreaterThan(80, info.Remediation.Length, code + " has remediation text that says how to avoid or fix what it reports.");
        StringAssert.EndsWith(info.HelpUrl, "/docs/reference/codes.md#" + code.ToLowerInvariant(), code + " is catalogued in docs/reference/codes.md.");

        DiagnosticDescriptor descriptor = ShapeDiagnostics.Descriptors.Single(d => d.Code == parsed);
        Assert.AreEqual(name, descriptor.Name);
        Assert.AreEqual(severity, descriptor.DefaultSeverity);
        Assert.AreEqual(message, descriptor.MessageTemplate.Template);
        Assert.AreEqual(code.ToLowerInvariant(), descriptor.HelpAnchor);
    }

    [TestMethod]
    [Requirement("FR-SHP-304")]
    public void Descriptors_AreTheElevenCodesPS0901ToPS0911InNumberOrder()
    {
        string[] expected = [.. Enumerable.Range(901, 11).Select(number => "PS0" + number)];

        CollectionAssert.AreEqual(expected, ShapeDiagnostics.Descriptors.Select(d => d.Code.Value).ToArray());
        Assert.AreEqual(
            11,
            CodeCatalog.All.Count(info => info.Kind == DiagnosticCodeKind.Diagnostic && info.Chapter == 9 && info.Code.Value.CompareTo("PS0901") >= 0 && info.Code.Value.CompareTo("PS0911") <= 0));
    }

    [TestMethod]
    [Requirement("FR-SHP-304")]
    public void Properties_ReturnTheDescriptorOfTheirCode()
    {
        Assert.AreEqual("PS0901", ShapeDiagnostics.UnknownShapeTreeElementPreserved.Code.Value);
        Assert.AreEqual("PS0902", ShapeDiagnostics.DuplicateShapeIdRepaired.Code.Value);
        Assert.AreEqual("PS0903", ShapeDiagnostics.MissingOrPartialTransform.Code.Value);
        Assert.AreEqual("PS0904", ShapeDiagnostics.ZeroChildExtentInGroupTransform.Code.Value);
        Assert.AreEqual("PS0905", ShapeDiagnostics.AlternateContentKeptStale.Code.Value);
        Assert.AreEqual("PS0906", ShapeDiagnostics.UnknownPresetGeometryOrTextWarp.Code.Value);
        Assert.AreEqual("PS0907", ShapeDiagnostics.InvalidGeometry.Code.Value);
        Assert.AreEqual("PS0908", ShapeDiagnostics.ConnectorEndReferencesMissingShape.Code.Value);
        Assert.AreEqual("PS0909", ShapeDiagnostics.CoordinateOutsideRange.Code.Value);
        Assert.AreEqual("PS0910", ShapeDiagnostics.NonFiniteGeometryResult.Code.Value);
        Assert.AreEqual("PS0911", ShapeDiagnostics.GroupNestingDeeperThanMaxGroupDepth.Code.Value);
    }

    [TestMethod]
    [Requirement("FR-SHP-304")]
    [Requirement("FR-SHP-303")]
    public void Remediation_OfTheLimitCodes_NamesTheLimitsThatCanBeRaised()
    {
        Assert.IsTrue(CodeCatalog.TryGet(DiagnosticCode.Parse("PS0907"), out CodeInfo? geometry));
        foreach (string limit in new[] { "MaxGeometryGuides", "MaxGeometryPathCommands", "MaxGeometryPaths", "MaxGeometryConnectionSites", "MaxGeometryHandles" })
        {
            StringAssert.Contains(geometry.Remediation, limit, "PS0907 names " + limit + ".");
        }

        Assert.IsTrue(CodeCatalog.TryGet(DiagnosticCode.Parse("PS0911"), out CodeInfo? depth));
        StringAssert.Contains(depth.Remediation, "MaxGroupDepth");
    }
}

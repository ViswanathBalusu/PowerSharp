// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface.Enhancements;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.AgentInterface;

/// <summary>The table of the enhancement operations and tools (T40.35.01) against spec 40 section 12, the operation registry, the embedded schemas and the code catalog.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-900")]
[Requirement("FR-ENH-905")]
public sealed class EnhancementCatalogTests
{
    // The names of the table of section 12.
    private static readonly string[] s_names =
    [
        "diffDecks", "mergeDecks", "bindTemplate", "importMarkdown", "inspectDocument", "sanitizeDocument", "checkBrandKit", "applyBrandKit", "resizeSlides", "exportXliff", "importXliff",
        "pseudoLocalize", "mirrorForRtl", "addProvenance", "readProvenance", "scanSecurity", "fixReadingOrder", "fixTableHeaders", "fixContrast", "fixAltText", "exportOperationLog",
        "replayOperationLog", "estimateRehearsal", "exportDeckAsCode", "importDeckAsCode", "extractBindingSchema", "deriveBrandKit", "previewReflow", "checkAccessibility",
    ];

    // FR-ENH-905.
    private static readonly string[] s_destructive = ["sanitizeDocument", "mergeDecks", "applyBrandKit", "resizeSlides", "mirrorForRtl", "importXliff", "replayOperationLog"];

    // The rows that section 12 marks as read-only tools.
    private static readonly string[] s_readOnly =
    [
        "diffDecks", "inspectDocument", "checkBrandKit", "scanSecurity", "estimateRehearsal", "exportDeckAsCode", "extractBindingSchema", "deriveBrandKit", "previewReflow", "checkAccessibility",
    ];

    [TestMethod]
    public void Entries_AreTheNamesOfTheSpecification()
    {
        CollectionAssert.AreEqual(s_names, EnhancementCatalog.Entries.Select(static entry => entry.Name).ToArray());
        Assert.IsTrue(EnhancementCatalog.TryGet("resizeSlides", out EnhancementEntry? found));
        Assert.AreEqual("resizeSlides", found.Name);
        Assert.IsFalse(EnhancementCatalog.TryGet("ResizeSlides", out _));
    }

    [TestMethod]
    public void Annotations_AreThoseOfTheSpecification()
    {
        CollectionAssert.AreEquivalent(s_destructive, EnhancementCatalog.Entries.Where(static entry => entry.IsDestructive).Select(static entry => entry.Name).ToArray());
        EnhancementEntry[] tools = [.. EnhancementCatalog.Entries.Where(static entry => entry.IsReadOnlyTool)];
        Assert.IsEmpty(s_readOnly.Except(tools.Select(static entry => entry.Name)));
        Assert.IsTrue(tools.All(static entry => entry.Annotations == (OperationFlags.ReadOnly | OperationFlags.Idempotent)));
    }

    // An operation that a later task registers fails here until its entry names its schemas and its descriptor has the annotations of the table.
    [TestMethod]
    public void RegisteredOperations_HaveTheAnnotationsAndSchemasOfTheirEntry()
    {
        int registered = 0;
        foreach (EnhancementEntry entry in EnhancementCatalog.Entries)
        {
            if (!OperationRegistry.Core.TryGetDescriptor(entry.Name, out OperationDescriptor? descriptor))
            {
                Assert.IsTrue(entry.IsReadOnlyTool || entry.InputSchema is null, entry.Name + " has a schema, but is not registered.");
                continue;
            }

            registered++;
            Assert.IsFalse(entry.IsReadOnlyTool, entry.Name);
            Assert.AreEqual(entry.Annotations, descriptor.Flags & ~OperationFlags.Idempotent, entry.Name);
            Assert.AreEqual("operations/" + entry.Name, entry.InputSchema);
            Assert.AreEqual("apply-result", entry.OutputSchema);
        }

        Assert.IsGreaterThanOrEqualTo(2, registered);
    }

    [TestMethod]
    public void Schemas_AreEmbedded()
    {
        string[] schemas = [.. EnhancementCatalog.Entries.SelectMany(static entry => new[] { entry.InputSchema, entry.OutputSchema }).OfType<string>().Distinct()];

        Assert.IsNotEmpty(schemas);
        Assert.IsEmpty(schemas.Except(AgentSchemas.Names));
    }

    [TestMethod]
    public void ErrorCodes_AreRegistered()
    {
        foreach (string code in EnhancementCatalog.Entries.SelectMany(static entry => entry.ErrorCodes))
        {
            Assert.IsTrue(CodeCatalog.TryGet(DiagnosticCode.Parse(code, CultureInfo.InvariantCulture), out _), code);
        }
    }
}

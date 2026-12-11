// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Layout;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Tests.Fonts.OpenType;

/// <summary>
/// The layout readers of T12.01.07 over the bundled open-licensed test fonts (FR-TST-023): every GDEF, GSUB, GPOS and MATH
/// structure of a well-made font parses without a fault. Inconclusive when the corpus has not been fetched.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LayoutFontSmokeTests
{
    [TestMethod]
    [Requirement("FR-LYT-018")]
    [Requirement("FR-LYT-019")]
    [Requirement("FR-LYT-021")]
    public void TestFontSet_LayoutTables_ParseWithoutFaults()
    {
        IReadOnlyList<TestFontFile> fonts = TestFontFiles.Fonts;
        _ = TestFontFiles.Paths;
        int lookups = 0;
        foreach (TestFontFile font in fonts)
        {
            (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
            var directory = SfntDirectory.Open(TableSource.FromMemory(font.ReadAllBytes(), reporter, font.FileName), 0, reporter);

            var gdef = GdefTable.Load(directory, reporter);
            foreach (OpenTypeLayoutTable? table in new OpenTypeLayoutTable?[] { GsubTable.Load(directory, reporter), GposTable.Load(directory, reporter) })
            {
                if (table is null)
                {
                    continue;
                }

                LayoutValidationSummary summary = table.Validate();
                Assert.AreEqual(0, summary.InvalidLookupCount, font.Id);
                Assert.AreEqual(0, summary.InvalidSubtableCount, font.Id);
                lookups += summary.LookupCount;
            }

            var math = MathTable.Load(directory, reporter);
            if (math is not null)
            {
                Assert.IsGreaterThan(0, math.GetConstant(MathConstant.AxisHeight), font.Id);
            }

            _ = gdef?.MarkGlyphSetCount;
            IReadOnlyList<Diagnostic> faults = LayoutTestData.Faults(sink);
            Assert.IsEmpty(faults, font.Id + ": " + LayoutTestData.Describe(sink));
        }

        Assert.IsGreaterThan(0, lookups, "The test fonts have layout lookups.");
    }
}

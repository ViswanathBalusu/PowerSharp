// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conformance.Pptx;
using PowerSharp.Conformance.RoundTrip;
using PowerSharp.Sanitization;
using PowerSharp.Testing;
using PowerSharp.Tests.Inspection.Fixtures;

namespace PowerSharp.Conformance.Sanitization;

/// <summary>What the sanitizer writes is a file that loads and saves without a change (T40.14.05).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-ENH-402")]
public sealed class SanitizedRoundTripTests
{
    private static readonly IRoundTripSubject s_pptm = RoundTripSubject.Create(
        "pptm",
        static input => Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptm }),
        static (presentation, output) => presentation.Save(output, DocumentFormat.Pptm));

    public static IEnumerable<SanitizeCategory> Categories()
    {
        return Enum.GetValues<SanitizeCategory>();
    }

    [TestMethod]
    [DynamicData(nameof(Categories))]
    public void ACategory_LeavesAFileThatRoundTrips(SanitizeCategory category)
    {
        AssertRoundTrips(category.ToString(), [category]);
    }

    [TestMethod]
    public void AllCategories_LeaveAFileThatRoundTrips()
    {
        AssertRoundTrips("all", [.. Enum.GetValues<SanitizeCategory>()]);
    }

    private static void AssertRoundTrips(string name, IReadOnlyList<SanitizeCategory> categories)
    {
        using var input = new MemoryStream(SeededDeckBuilder.Build(), writable: false);
        using var deck = Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptm });
        _ = deck.Sanitize(new SanitizeOptions { Categories = categories });
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptm);

        RoundTripFileResult result = new RoundTripHarness(s_pptm, PptxNormalizations.Profile).RunFile(name, output.ToArray());

        Assert.IsNull(result.SkipReason);
        Assert.IsEmpty(result.Failures, string.Join("\n", result.Failures.Take(10)));
    }
}

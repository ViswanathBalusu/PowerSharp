// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Spreadsheets;

namespace PowerSharp.Tests.Importing;

/// <summary>Tests of the <c>origin</c> field of <c>DeckView</c> (T31.28.06, FR-IMP-479).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-479")]
public sealed class ImportDeckViewContributorTests
{
    private const string Hash = "51d0e7c3aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

    private static void Collect(JsonElement element, List<string> origins)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in element.EnumerateArray())
            {
                Collect(item, origins);
            }
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (property.Name == "origin")
                {
                    origins.Add(property.Value.GetRawText());
                }
                else
                {
                    Collect(property.Value, origins);
                }
            }
        }
    }

    private static string[] Origins(Presentation presentation, DetailLevel detail)
    {
        List<string> origins = [];
        Collect(JsonElement.Parse(presentation.Describe(new DescribeOptions(detail)).ToJson()), origins);
        return [.. origins];
    }

    [TestMethod]
    public void Origin_IsAtFullOnly()
    {
        using var host = new ImportHost();
        Rect2D bounds = new(Length.Zero, Length.Zero, Length.FromPoints(100), Length.FromPoints(20));
        Add(host.Presentation.Slides[0].CustomData, new ImportProvenance(ImportSourceKind.Pdf, Hash, "1.0.0", page: 3));
        Add(host.Shapes.AddTextBox(bounds).CustomData, new ImportProvenance(ImportSourceKind.Workbook, Hash, "1.0.0", range: "Sales!A1:F12"));
        Add(host.Shapes.AddTextBox(bounds).CustomData, new ImportProvenance(ImportSourceKind.Workbook, Hash, "1.0.0", chart: "Sales!Chart 2"));
        _ = host.Shapes.AddTextBox(bounds);

        string[] expected =
        [
            """{"kind":"pdf","source":"51d0e7c3","page":3,"importerVersion":"1.0.0"}""",
            """{"kind":"workbook","source":"51d0e7c3","range":"Sales!A1:F12","importerVersion":"1.0.0"}""",
            """{"kind":"workbook","source":"51d0e7c3","sheet":"Sales","chart":"Chart 2","importerVersion":"1.0.0"}""",
        ];
        CollectionAssert.AreEquivalent(
            expected,
            Origins(host.Presentation, DetailLevel.Full));
        Assert.IsEmpty(Origins(host.Presentation, DetailLevel.Content));
        Assert.IsEmpty(Origins(host.Presentation, DetailLevel.Outline));

        static void Add(PowerSharp.CustomData data, ImportProvenance provenance)
        {
            _ = ProvenanceTags.Write(data, provenance, true);
        }
    }
}

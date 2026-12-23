// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.SmartArt.Library;

/// <summary>The identity table of the built-in layouts (T18.11.02, spec 18 section 3.8).</summary>
[TestClass]
[Requirement("FR-SMA-092")]
public sealed class IdentityTableTests
{
    private const string Prefix = "urn:microsoft.com/office/officeart/2005/8/layout/";

    private static readonly string[] s_fields =
    [
        "member", "uniqueId", "title", "categories", "priority", "defaultNodeCount", "recommendedMaxNodes", "displayedDepth", "supportsAssistants", "pictureShapes", "textCapacity", "primaryClass",
        "supportedClasses", "definition", "source", "status",
    ];

    private static readonly JsonElement[] s_rows = Read("src/PowerSharp/SmartArt/Library/layouts.json");

    [TestMethod]
    public void Table_HasThe135Layouts_OnceEach()
    {
        Assert.HasCount(135, s_rows);
        Assert.HasCount(135, s_rows.Select(static row => Text(row, "member")).Distinct(StringComparer.Ordinal).ToList());
        Assert.HasCount(135, s_rows.Select(static row => Text(row, "uniqueId")).Distinct(StringComparer.Ordinal).ToList());

        // Every member of the enumeration has its row.
        string[] members = [.. Enum.GetNames<SmartArtLayout>().Where(static name => name != nameof(SmartArtLayout.Custom)).Order(StringComparer.Ordinal)];
        Assert.AreSequenceEqual(members, s_rows.Select(static row => Text(row, "member")).Order(StringComparer.Ordinal).ToArray());
    }

    [TestMethod]
    public void Rows_HaveTheFieldsOfTheSchema()
    {
        string[] classes = ["flat", "twoLevel", "deep", "organization"];
        foreach (JsonElement row in s_rows)
        {
            string member = Text(row, "member");
            Assert.AreSequenceEqual(s_fields, row.EnumerateObject().Select(static property => property.Name).ToArray(), member);
            Assert.StartsWith("urn:microsoft.com/office/officeart/", Text(row, "uniqueId"), member);
            Assert.AreNotEqual(SmartArtCategory.Other, SmartArtLibrary.BuiltIn.Layouts.Single(info => info.Layout.ToString() == member).Category, member);
            Assert.IsGreaterThan(0, row.GetProperty("defaultNodeCount").GetInt32(), member);
            // Every layout that can be made has its measured text capacity (T18.31.01).
            Assert.AreEqual(row.GetProperty("definition").ValueKind != JsonValueKind.Null, row.GetProperty("textCapacity").ValueKind == JsonValueKind.Number, member);
            Assert.IsInRange(1, 12, row.GetProperty("recommendedMaxNodes").GetInt32(), member);
            Assert.Contains(Text(row, "primaryClass"), classes, member);
            Assert.IsTrue(row.GetProperty("supportedClasses").EnumerateArray().All(value => classes.Contains(value.GetString()) && value.GetString() != Text(row, "primaryClass")), member);
            Assert.AreEqual(row.GetProperty("supportsAssistants").GetBoolean(), Text(row, "primaryClass") == "organization", member);

            // A row has a definition as soon as somebody wrote it. It is verified when the layout engine passes its cases (docs/smartart/authoring.md).
            bool isAuthored = row.GetProperty("definition").ValueKind == JsonValueKind.String;
            string status = Text(row, "status");
            Assert.IsTrue(isAuthored ? status is "authored" or "verified" : status == "identified", member);
            Assert.IsTrue(!isAuthored || Text(row, "definition") == "Layouts/" + member + ".xml", member);
            Assert.IsTrue(File.Exists(RepositoryFiles.Path(Text(row, "source"))), member);
        }
    }

    [TestMethod]
    [DataRow("BasicBlockList", "default", "P0")]
    [DataRow("VerticalBulletList", "vList2", "P0")]
    [DataRow("BasicProcess", "process1", "P0")]
    [DataRow("BasicCycle", "cycle2", "P0")]
    [DataRow("OrganizationChart", "orgChart1", "P0")]
    [DataRow("Hierarchy", "hierarchy1", "P0")]
    [DataRow("BasicRadial", "radial1", "P1")]
    [DataRow("BasicVenn", "venn1", "P0")]
    [DataRow("BasicPyramid", "pyramid1", "P0")]
    public void FixedEntries_HaveTheIdentifierOfTheSpec(string member, string name, string priority)
    {
        JsonElement row = s_rows.Single(row => Text(row, "member") == member);

        Assert.AreEqual((Prefix + name, priority), (Text(row, "uniqueId"), Text(row, "priority")));
    }

    [TestMethod]
    public void Priorities_AreThoseOfThe10Subset()
    {
        ILookup<string, string> members = s_rows.ToLookup(static row => Text(row, "priority"), static row => Text(row, "member"));

        Assert.AreEqual(
            "BasicBlockList BasicChevronProcess BasicCycle BasicMatrix BasicProcess BasicPyramid BasicVenn Hierarchy OrganizationChart VerticalBulletList",
            string.Join(' ', members["P0"].Order(StringComparer.Ordinal)));
        Assert.HasCount(22, members["P1"].ToList());
        Assert.HasCount(103, members["P2"].ToList());
    }

    [TestMethod]
    public void Table_SaysWhatPowerPointReported()
    {
        Dictionary<string, JsonElement> observed = Read("corpus/smartart/identity/observations.json").ToDictionary(static row => Text(row, "uniqueId"), StringComparer.Ordinal);

        Assert.HasCount(146, observed);
        Assert.AreEqual(11, observed.Values.Count(static row => !row.GetProperty("inIdentityTable").GetBoolean()));
        foreach (JsonElement row in s_rows)
        {
            JsonElement source = observed[Text(row, "uniqueId")];
            Assert.IsTrue(source.GetProperty("inIdentityTable").GetBoolean());
            Assert.AreEqual((Text(source, "title"), Text(source, "category")), (Text(row, "title"), Text(row.GetProperty("categories")[0], "type")));
            Assert.AreEqual(source.GetProperty("defaultTopLevelNodes").GetInt32(), row.GetProperty("defaultNodeCount").GetInt32());
        }
    }

    private static JsonElement[] Read(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path(path)));
        return [.. document.RootElement.GetProperty("layouts").EnumerateArray().Select(static row => row.Clone())];
    }

    private static string Text(JsonElement row, string property)
    {
        return row.GetProperty(property).GetString()!;
    }
}

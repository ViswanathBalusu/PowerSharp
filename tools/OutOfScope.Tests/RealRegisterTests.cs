using System.Text.Json;
using System.Text.RegularExpressions;

namespace PowerSharp.OutOfScope.Tests;

/// <summary>
/// Tests of the real register against the real spec and schema (T37.01.01, FR-CMP-001). The expected values come from
/// the table of spec 37 section 3.4, read as text, and from the requirement and code catalogs, not from the generator.
/// </summary>
[TestClass]
public sealed partial class RealRegisterTests
{
    private static readonly string[] s_specOrder =
    [
        "SWF export",
        "Licensing APIs",
        "Metering APIs",
        "Build-version constants",
        "Live map geodata",
        "Vendor AI clients",
        "PowerPoint 95 write",
        "Xamarin-specific resources",
        "Product non-goals",
    ];

    [TestMethod]
    public void RealRegister_ValidatesAndTheCommittedPageAndTableAreUpToDate()
    {
        var options = RegisterGenOptions.ForRoot(TestRepository.RealRoot());

        GenerationResult result = RegisterGen.Generate(options);

        Assert.AreEqual(0, result.Findings.Count, string.Join('\n', result.Findings));
        Assert.AreEqual(0, RegisterGen.CheckDrift(options, result.Files).Count, "the page or the runtime table is out of date; run 'powersharp-out-of-scope generate'");
    }

    [TestMethod]
    public void RealRegister_HasTheRowsOfSpecSection34InTheirOrder()
    {
        string[] specRows = SpecRegisterRows().Select(cells => cells[0]).ToArray();
        Register register = LoadRegister();

        CollectionAssert.AreEqual(s_specOrder, specRows);
        CollectionAssert.AreEqual(s_specOrder, register.Items.Select(i => i.Item).ToArray());
    }

    [TestMethod]
    public void RealRegister_InventoryEvidenceNamesTheTypesOfTheSpecRow()
    {
        Register register = LoadRegister();
        var specRows = SpecRegisterRows().ToDictionary(cells => cells[0], cells => cells, StringComparer.Ordinal);

        foreach (RegisterItem item in register.Items)
        {
            string specEvidence = specRows[item.Item][1];
            foreach (string name in item.InventoryEvidence.Where(e => e.StartsWith('`')))
            {
                StringAssert.Contains(specEvidence, name, "evidence of '" + item.Id + "' is not in the spec row");
            }
        }
    }

    [TestMethod]
    public void RealRegister_SwfExport_NamesHtml5GifAndPdfAndFailsAsSpecified()
    {
        RegisterItem swf = LoadRegister().Items.Single(i => i.Id == "swf-export");

        CollectionAssert.AreEqual(new[] { "html5", "gif", "pdf" }, swf.Alternatives.Select(a => a.Id).ToArray());
        Assert.AreEqual("UnsupportedFormatException", swf.Behaviour.Exception);
        Assert.AreEqual("PSA3701", swf.Behaviour.OperationErrorCode);
        CollectionAssert.AreEqual(new[] { "swf" }, swf.RequestKeys.ToArray());
        Assert.AreEqual("format", swf.Kind);
    }

    [TestMethod]
    public void RealRegister_MapChartGeodata_FailsWithFeatureNotSupportedAndPsa3702()
    {
        RegisterItem map = LoadRegister().Items.Single(i => i.Id == "map-chart-geodata");

        Assert.AreEqual("FeatureNotSupportedException", map.Behaviour.Exception);
        Assert.AreEqual("PSA3702", map.Behaviour.OperationErrorCode);
        Assert.IsTrue(map.Alternatives.Any(a => a.Text.Contains("caller-supplied geometry", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void RealRegister_PowerPoint95_ThrowsUnsupportedFormatAndOffersPptAndPptx()
    {
        RegisterItem ppt95 = LoadRegister().Items.Single(i => i.Id == "powerpoint-95-write");

        Assert.AreEqual("UnsupportedFormatException", ppt95.Behaviour.Exception);
        CollectionAssert.AreEqual(new[] { "ppt97", "pptx" }, ppt95.Alternatives.Select(a => a.Id).ToArray());
        CollectionAssert.AreEqual(new[] { "ppt95" }, ppt95.RequestKeys.ToArray());
    }

    [TestMethod]
    public void RealRegister_EveryRequirementIdIsDefinedInSpec37()
    {
        string spec = File.ReadAllText(Spec37Path());
        Register register = LoadRegister();

        foreach (string requirement in register.Items.SelectMany(i => i.Requirements).Distinct(StringComparer.Ordinal))
        {
            StringAssert.Contains(spec, "| " + requirement + " |", requirement + " is not a requirement row of spec 37");
        }
    }

    [TestMethod]
    public void RealRegister_EveryErrorCodeIsInTheCodeCatalog()
    {
        string codes = File.ReadAllText(Path.Combine(TestRepository.RealRoot(), "src", "PowerSharp", "Agent", "Catalog", "codes.json"));
        Register register = LoadRegister();

        foreach (string code in register.Items.Select(i => i.Behaviour.OperationErrorCode).OfType<string>().Distinct(StringComparer.Ordinal))
        {
            StringAssert.Contains(codes, "\"code\": \"" + code + "\"");
        }
    }

    [TestMethod]
    public void RealRegister_ExceptionAndCodeFieldsAgreeWithTheSpecBehaviourColumn()
    {
        Register register = LoadRegister();
        var specRows = SpecRegisterRows().ToDictionary(cells => cells[0], cells => cells, StringComparer.Ordinal);

        foreach (RegisterItem item in register.Items)
        {
            string behaviour = specRows[item.Item][4];
            foreach (string name in new[] { "UnsupportedFormatException", "FeatureNotSupportedException", "PSA3701", "PSA3702" })
            {
                bool inSpec = behaviour.Contains(name, StringComparison.Ordinal);
                bool inRegister = item.Behaviour.Exception == name || item.Behaviour.OperationErrorCode == name;
                Assert.AreEqual(inSpec, inRegister, item.Id + " and the spec row disagree about " + name);
            }
        }
    }
    [TestMethod]
    public void RealSchema_IsDraft2020_12AndTitled()
    {
        using var schema = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(TestRepository.RealRoot(), "schemas", "compat", "out-of-scope-register.schema.json")));

        Assert.AreEqual("https://json-schema.org/draft/2020-12/schema", schema.RootElement.GetProperty("$schema").GetString());
        Assert.AreEqual("PowerSharp out-of-scope register", schema.RootElement.GetProperty("title").GetString());
    }

    private static Register LoadRegister()
    {
        var options = RegisterGenOptions.ForRoot(TestRepository.RealRoot());
        GenerationResult result = RegisterGen.Generate(options);
        Assert.IsNotNull(result.Register, string.Join('\n', result.Findings));
        return result.Register;
    }

    private static string Spec37Path()
    {
        return Directory.GetFiles(Path.Combine(TestRepository.RealRoot(), "docs", "spec"), "37-*.md").Single();
    }

    /// <summary>Reads the data rows of the table under "### 3.4 Out-of-scope register" and splits them into cells.</summary>
    private static List<string[]> SpecRegisterRows()
    {
        string[] lines = File.ReadAllLines(Spec37Path());
        int start = Array.FindIndex(lines, l => l.StartsWith("### 3.4 Out-of-scope register", StringComparison.Ordinal));
        Assert.IsTrue(start >= 0, "section 3.4 not found");
        List<string[]> rows = [];
        foreach (string line in lines.Skip(start + 1).SkipWhile(l => !l.StartsWith('|')).TakeWhile(l => l.StartsWith('|')).Skip(2))
        {
            rows.Add([.. CellSeparator().Split(line.Trim().Trim('|')).Select(c => c.Trim())]);
        }

        return rows;
    }

    [GeneratedRegex(@"(?<!\\)\|", RegexOptions.CultureInvariant)]
    private static partial Regex CellSeparator();
}

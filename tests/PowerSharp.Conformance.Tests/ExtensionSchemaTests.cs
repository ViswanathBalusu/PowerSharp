// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Conformance.Tests;

/// <summary>Tests of the second pass with extension schemas (T36.05.05; FR-TST-193), with a fixture extension.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-193")]
public sealed class ExtensionSchemaTests
{
    private const string Prefix = "<doc xmlns='urn:fixture' xmlns:e='urn:fixture-ext' xmlns:mc='http://schemas.openxmlformats.org/markup-compatibility/2006' mc:Ignorable='e'>";

    [TestMethod]
    public void WithoutExtensionSchemas_ThePassIsSkippedWithANote()
    {
        SchemaValidationResult result = SchemaFixtures.Validate(Prefix + "<item size='1'><extLst><e:glow radius='x'/></extLst></item></doc>");

        Assert.IsTrue(result.IsValid, string.Join("\n", result.Findings));
        Assert.IsTrue(result.Notes.Any(static note => note.Contains("extension pass was skipped", StringComparison.Ordinal)));
    }

    [TestMethod]
    [DataRow("<item size='1'><extLst><e:glow radius='5'/></extLst></item>", null, null)]
    [DataRow("<item size='1' e:dur='20'/>", null, null)]
    [DataRow("<item size='1'/><item size='1'><extLst><e:glow radius='x'/></extLst></item>", "/doc[1]/item[2]/extLst[1]/e:glow[1]", "radius")]
    [DataRow("<item size='1'><extLst><e:glow/></extLst></item>", "/doc[1]/item[1]/extLst[1]/e:glow[1]", "radius")]
    [DataRow("<item size='1'><extLst><e:shine/></extLst></item>", "/doc[1]/item[1]/extLst[1]/e:shine[1]", "e:shine|urn:fixture-ext:shine")]
    [DataRow("<item size='1' e:dur='soon'/>", "/doc[1]/item[1]/@e:dur", "soon")]
    [DataRow("<item size='1' e:late='1'/>", "/doc[1]/item[1]/@e:late", "does not declare")]
    [DataRow("<mc:AlternateContent><mc:Choice Requires='e'><item size='1'><extLst><e:glow/></extLst></item></mc:Choice></mc:AlternateContent>", "/doc[1]/item[1]/extLst[1]/e:glow[1]", "radius")]
    public void WithExtensionSchemas_ExtensionContentIsValidated(string content, string? path, string? message)
    {
        SchemaValidationResult result = SchemaFixtures.Validate(Prefix + content + "</doc>", SchemaFixtures.ExtensionDocument);

        if (path is null)
        {
            Assert.AreEqual(string.Empty, string.Join("\n", result.Findings));
            return;
        }

        SchemaFinding finding = result.Findings.Single();
        Assert.AreEqual("PSH-SC-003", finding.RuleId);
        Assert.AreEqual(path, finding.Path);
        Assert.IsTrue(message!.Split('|').Any(finding.Message.Contains), finding.Message);
    }

    [TestMethod]
    public void ReadDirectory_TakesTheSchemasInOrder()
    {
        using TestTempDirectory directory = new();
        File.WriteAllText(Path.Combine(directory.Path, "b.xsd"), "b");
        File.WriteAllText(Path.Combine(directory.Path, "a.xsd"), "a");
        File.WriteAllText(Path.Combine(directory.Path, "readme.txt"), "c");

        CollectionAssert.AreEqual((string[])["a.xsd", "b.xsd"], ExtensionSchemas.ReadDirectory(directory.Path).Select(static document => document.Name).ToArray());
        Assert.IsEmpty(ExtensionSchemas.ReadDirectory(Path.Combine(directory.Path, "missing")));
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.SmartArt.Library;

/// <summary>The rules of docs/smartart/authoring.md for every definition of the library.</summary>
[TestClass]
[Requirement("FR-SMA-091")]
[Requirement("FR-SMA-097")]
public sealed partial class ProvenanceTests
{
    public static IEnumerable<object[]> Resources => typeof(SmartArtLibrary).Assembly.GetManifestResourceNames()
        .Where(static name => name.StartsWith("PowerSharp.SmartArt.", StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal)).Order(StringComparer.Ordinal).Select(static name => new object[] { name });

    [TestMethod]
    public void Resources_AreTheFilesOfTheTables()
    {
        string[] listed = [.. new[] { ("layouts.json", "layouts"), ("styles.json", "colorStyles"), ("styles.json", "quickStyles") }.SelectMany(static table =>
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path("src/PowerSharp/SmartArt/Library/" + table.Item1)));
            return document.RootElement.GetProperty(table.Item2).EnumerateArray().Select(static row => row.GetProperty("definition").GetString()).OfType<string>().ToArray();
        }).Select(static path => "PowerSharp.SmartArt." + path.Replace('/', '.')).Order(StringComparer.Ordinal)];

        Assert.AreSequenceEqual(listed, Resources.Select(static row => (string)row[0]).ToArray());
        Assert.HasCount(56, listed);
    }

    [TestMethod]
    [DynamicData(nameof(Resources))]
    public void Definition_StartsWithItsProvenance(string resource)
    {
        Match header = Header().Match(Read(resource));

        Assert.IsTrue(header.Success, resource);
        string[] parts = resource.Split('.');
        Assert.AreEqual(parts[^2], header.Groups["member"].Value);
        Assert.AreEqual(parts[^3], header.Groups["kind"].Value switch { "layout" => "Layouts", "color style" => "Colors", _ => "QuickStyles" });
        Assert.IsTrue(File.Exists(RepositoryFiles.Path(header.Groups["observations"].Value)), header.Groups["observations"].Value);
    }

    /// <summary>
    /// No definition is the text of one that PowerPoint saved: the normalized texts, without identifier, titles, descriptions and categories, have other hashes
    /// than all 197 of PowerPoint, whichever entry they belong to.
    /// </summary>
    [TestMethod]
    public void Definitions_AreNoCopiesOfThoseThatPowerPointSaves()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(RepositoryFiles.Path("corpus/smartart/observations/definition-hashes.json")));
        var saved = document.RootElement.GetProperty("hashes").EnumerateObject().ToDictionary(static pair => pair.Name, static pair => pair.Value.GetString()!, StringComparer.Ordinal);
        Assert.HasCount(197, saved);

        foreach (string resource in Resources.Select(static row => (string)row[0]))
        {
            var definition = XElement.Parse(Read(resource));
            string uniqueId = (string)definition.Attribute("uniqueId")!;
            Assert.IsTrue(saved.ContainsKey(uniqueId), "definition-hashes.json does not cover " + uniqueId);
            string hash = Hash(definition);
            Assert.IsFalse(saved.ContainsValue(hash), resource + " is the text of PowerPoint's definition.");
        }
    }

    /// <summary>The comparison finds a copy although its identifier, title, comments, prefixes, attribute order and white space differ.</summary>
    [TestMethod]
    public void Hash_FindsADisguisedCopy()
    {
        const string Original = "<d:x xmlns:d=\"urn:d\" uniqueId=\"a\"><d:title val=\"A\"/><d:node name=\"n\" type=\"t\"><d:leaf/></d:node></d:x>";
        const string Copy = "<x xmlns=\"urn:d\" uniqueId=\"b\">\n  <!-- ours -->\n  <title val=\"B\"/>\n  <node type=\"t\" name=\"n\">\n    <leaf/>\n  </node>\n</x>";

        Assert.AreEqual(Hash(XElement.Parse(Original)), Hash(XElement.Parse(Copy)));
        Assert.AreNotEqual(Hash(XElement.Parse(Original)), Hash(XElement.Parse(Copy.Replace("\"n\"", "\"m\"", StringComparison.Ordinal))));
    }

    [TestMethod]
    [DynamicData(nameof(Resources))]
    public void Definition_HasNoDescription_AndNothingUnknown(string resource)
    {
        var definition = XElement.Parse(Read(resource));

        // PowerPoint's descriptions are text of Microsoft; PowerSharp has none.
        Assert.AreEqual(string.Empty, (string?)definition.Elements().Single(static element => element.Name.LocalName == "desc").Attribute("val"));

        // The writer gives every element and attribute back, so the reader understood them all.
        definition.DescendantNodesAndSelf().OfType<XComment>().Remove();
        XElement written = DefinitionXml.RoundTrip(definition.ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
        Assert.AreEqual(definition.DescendantsAndSelf().Count(), written.DescendantsAndSelf().Count());
        if (definition.Name.LocalName == "layoutDef")
        {
            LayoutDefinition layout = DefinitionXml.ReadPart(definition.ToString())!;
            Assert.AreEqual(string.Empty, string.Join("; ", layout.Validate().Findings.Select(static finding => finding.Path + ": " + finding.Message)));
        }
    }

    private static string Read(string resource)
    {
        using var reader = new StreamReader(typeof(SmartArtLibrary).Assembly.GetManifestResourceStream(resource)!);
        return reader.ReadToEnd();
    }

    // The same as in tools/SmartArtIdentity/DefinitionHashes.cs.
    private static string Hash(XElement definition)
    {
        var text = new StringBuilder();
        Append(text, definition);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    private static void Append(StringBuilder text, XElement element)
    {
        _ = text.Append('<').Append(element.Name.LocalName);
        foreach (XAttribute attribute in element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration && attribute.Name.LocalName != "uniqueId").OrderBy(static attribute => attribute.Name.LocalName, StringComparer.Ordinal))
        {
            _ = text.Append(' ').Append(attribute.Name.LocalName).Append('=').Append(attribute.Value);
        }

        _ = text.Append('>');
        foreach (XNode node in element.Nodes())
        {
            if (node is XElement child && child.Name.LocalName is not ("title" or "desc" or "catLst"))
            {
                Append(text, child);
            }
            else if (node is XText value && !string.IsNullOrWhiteSpace(value.Value))
            {
                _ = text.Append(value.Value.Trim());
            }
        }

        _ = text.Append("</>");
    }

    [GeneratedRegex("""
        ^<\?xml version="1\.0" encoding="utf-8"\?>\n<!--
          PowerSharp (?<kind>layout|color style|quick style) (?<member>\w+)\. Licensed under the MIT license\.
          Author: PowerSharp team\. Date: \d{4}-\d{2}-\d{2}\.
          Observations: (?<observations>corpus/smartart/[\w./-]+\.json)\.
          Written from (what PowerPoint draws|the positions PowerPoint gives its shapes), not from a definition of Microsoft \(docs/smartart/authoring\.md\)\.
        -->\n
        """, RegexOptions.CultureInvariant)]
    private static partial Regex Header();
}

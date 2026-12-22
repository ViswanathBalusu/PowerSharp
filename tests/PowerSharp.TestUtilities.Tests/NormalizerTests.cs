// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Testing.Tests;

/// <summary>T36.20.02: the normalizers of snapshots. The JSON cases are the examples of RFC 8785 (sections 3.2.2 and 3.2.3 and appendix B).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-301")]
public sealed class NormalizerTests
{
    private static readonly string[] s_sorted = ["Carriage Return", "One", "Control", "Latin Small Letter O With Diaeresis", "Euro Sign", "Emoji: Grinning Face", "Hebrew Letter Dalet With Dagesh"];

    [TestMethod]
    public void Canonicalize_ExampleOfSection322_GivesTheFormOfTheRfc()
    {
        const string Input = """
            {
              "numbers": [333333333.33333329, 1E30, 4.50, 2e-3, 0.000000000000000000000000001],
              "string": "\u20ac$\u000F\u000aA'\u0042\u0022\u005c\\\"\/",
              "literals": [null, true, false]
            }
            """;
        const string Expected = """{"literals":[null,true,false],"numbers":[333333333.3333333,1e+30,4.5,0.002,1e-27],"string":"€$\u000f\nA'B\"\\\\\"/"}""";

        Assert.AreEqual(Expected, JsonCanonicalizer.Canonicalize(Input));
    }

    [TestMethod]
    public void Canonicalize_ExampleOfSection323_SortsByUtf16CodeUnits()
    {
        const string Input = """
            {
              "\u20ac": "Euro Sign",
              "\r": "Carriage Return",
              "\ufb33": "Hebrew Letter Dalet With Dagesh",
              "1": "One",
              "\ud83d\ude00": "Emoji: Grinning Face",
              "\u0080": "Control",
              "\u00f6": "Latin Small Letter O With Diaeresis"
            }
            """;

        using var canonical = JsonDocument.Parse(JsonCanonicalizer.Canonicalize(Input));

        CollectionAssert.AreEqual(
            s_sorted,
            canonical.RootElement.EnumerateObject().Select(static p => p.Value.GetString()).ToArray());
    }

    [TestMethod]
    [DataRow("0000000000000000", "0")]
    [DataRow("8000000000000000", "0")]
    [DataRow("0000000000000001", "5e-324")]
    [DataRow("8000000000000001", "-5e-324")]
    [DataRow("7fefffffffffffff", "1.7976931348623157e+308")]
    [DataRow("ffefffffffffffff", "-1.7976931348623157e+308")]
    [DataRow("4340000000000000", "9007199254740992")]
    [DataRow("c340000000000000", "-9007199254740992")]
    [DataRow("4430000000000000", "295147905179352830000")]
    [DataRow("44b52d02c7e14af5", "9.999999999999997e+22")]
    [DataRow("44b52d02c7e14af6", "1e+23")]
    [DataRow("44b52d02c7e14af7", "1.0000000000000001e+23")]
    [DataRow("444b1ae4d6e2ef4e", "999999999999999700000")]
    [DataRow("444b1ae4d6e2ef4f", "999999999999999900000")]
    [DataRow("444b1ae4d6e2ef50", "1e+21")]
    [DataRow("3eb0c6f7a0b5ed8c", "9.999999999999997e-7")]
    [DataRow("3eb0c6f7a0b5ed8d", "0.000001")]
    [DataRow("41b3de4355555553", "333333333.3333332")]
    [DataRow("41b3de4355555554", "333333333.33333325")]
    [DataRow("41b3de4355555555", "333333333.3333333")]
    [DataRow("41b3de4355555556", "333333333.3333334")]
    [DataRow("41b3de4355555557", "333333333.33333343")]
    [DataRow("becbf647612f3696", "-0.0000033333333333333333")]
    [DataRow("43143ff3c1cb0959", "1424953923781206.2")]
    public void Canonicalize_NumbersOfAppendixB_AreWrittenAsEcmaScriptDoes(string bits, string expected)
    {
        double number = BitConverter.Int64BitsToDouble(long.Parse(bits, NumberStyles.HexNumber, CultureInfo.InvariantCulture));

        Assert.AreEqual(expected, JsonCanonicalizer.Canonicalize(number.ToString("E17", CultureInfo.InvariantCulture)));
    }

    [TestMethod]
    [DataRow("{\"a\":1,\"a\":2}")]
    [DataRow("1e400")]
    [DataRow("\"\\ud800\"")]
    [DataRow("{")]
    public void Canonicalize_NotIJson_Throws(string json)
    {
        Assert.Throws<JsonException>(() => JsonCanonicalizer.Canonicalize(json));
    }

    [TestMethod]
    public void Write_Xml_SortsAttributesRenamesPrefixesAndIndents()
    {
        const string Input = "<?xml version=\"1.0\"?><x:sld xmlns:x=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:d=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:q=\"urn:other\">"
            + "<!-- c --><x:cSld q:z=\"2\" name=\"n\" b=\"1\">\r\n <d:t> two\nlines </d:t></x:cSld></x:sld>";
        const string Expected = "<p:sld xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:ns1=\"urn:other\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\">\n"
            + "  <p:cSld b=\"1\" name=\"n\" ns1:z=\"2\">\n"
            + "    <a:t> two&#xA;lines </a:t>\n"
            + "  </p:cSld>\n"
            + "</p:sld>\n";

        string written = CanonicalXmlWriter.Write(Input);

        Assert.AreEqual(Expected, written);
        Assert.AreEqual(Expected, CanonicalXmlWriter.Write(written));
    }

    [TestMethod]
    public void Write_MarkupCompatibility_RenamesThePrefixesInValues()
    {
        const string Input = "<r xmlns:m=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:y=\"urn:y\" m:Ignorable=\"y\"/>";

        Assert.AreEqual(
            "<r xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:ns1=\"urn:y\" mc:Ignorable=\"ns1\"/>\n",
            CanonicalXmlWriter.Write(Input));
    }

    [TestMethod]
    public void Match_JsonAndXmlGolden_CompareByMeaning()
    {
        using var folder = new TestTempDirectory();
        string json = folder.GetPath("a.json");
        string xml = folder.GetPath("a.xml");
        File.WriteAllText(json, "{\r\n  \"b\": 1.0,\r\n  \"a\": []\r\n}\r\n");
        File.WriteAllText(xml, "<r b=\"2\" a=\"1\">\r\n  <s/>\r\n</r>\r\n");

        Snapshot.MatchAt("{\"a\":[],\"b\":1}", json, static _ => null);
        Snapshot.MatchAt("<r a=\"1\" b=\"2\"><s></s></r>", xml, static _ => null);
        Assert.Throws<AssertFailedException>(() => Snapshot.MatchAt("{\"a\":[],\"b\":2}", json, static _ => null));
        Assert.Throws<AssertFailedException>(() => Snapshot.MatchAt("not xml", xml, static _ => null));
    }
}

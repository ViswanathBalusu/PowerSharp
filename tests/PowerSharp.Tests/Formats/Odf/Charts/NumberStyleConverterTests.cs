// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Charts;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Charts;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class NumberStyleConverterTests
{
    [TestMethod]
    [DataRow("<number:number-style style:name=\"N\"><number:number number:min-integer-digits=\"1\"/></number:number-style>", "General")]
    [DataRow("<number:number-style style:name=\"N\"><number:number number:decimal-places=\"2\" number:min-integer-digits=\"1\" number:grouping=\"true\"/></number:number-style>", "#,##0.00")]
    [DataRow("<number:number-style style:name=\"N\"><number:scientific-number number:decimal-places=\"2\" number:min-integer-digits=\"1\" number:min-exponent-digits=\"2\"/></number:number-style>", "0.00E+00")]
    [DataRow("<number:percentage-style style:name=\"N\"><number:number number:decimal-places=\"0\" number:min-integer-digits=\"1\"/><number:text>%</number:text></number:percentage-style>", "0%")]
    [DataRow("<number:date-style style:name=\"N\"><number:year number:style=\"long\"/><number:text>-</number:text><number:month number:style=\"long\"/><number:text>-</number:text><number:day number:style=\"long\"/></number:date-style>", "yyyy-mm-dd")]
    [Requirement("FR-ODP-278")]
    public void DataStyle_BecomesACode(string style, string expected)
    {
        Assert.AreEqual(expected, Read(style)!.Value.Code.Replace("\\", string.Empty, StringComparison.Ordinal).Replace("\"", string.Empty, StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("FR-ODP-278")]
    public void Currency_KeepsItsSymbol()
    {
        ConvertedNumberFormat format = Read("<number:currency-style style:name=\"N\"><number:currency-symbol>$</number:currency-symbol><number:number number:decimal-places=\"2\" number:min-integer-digits=\"1\" number:grouping=\"true\"/></number:currency-style>")!.Value;

        Assert.EndsWith("#,##0.00", format.Code);
        Assert.Contains("$", format.Code);
        Assert.IsFalse(format.IsApproximated);
    }

    [TestMethod]
    [Requirement("FR-ODP-278")]
    public void Conditions_BecomeSections()
    {
        ConvertedNumberFormat format = Read(
            "<number:number-style style:name=\"NP0\"><number:number number:decimal-places=\"0\" number:min-integer-digits=\"1\"/></number:number-style>"
            + "<number:number-style style:name=\"N\"><style:text-properties fo:color=\"#ff0000\"/><number:text>-</number:text><number:number number:decimal-places=\"0\" number:min-integer-digits=\"1\"/><style:map style:condition=\"value()&gt;=0\" style:apply-style-name=\"NP0\"/></number:number-style>")!.Value;

        Assert.StartsWith("0;[Red]", format.Code);
        Assert.IsFalse(format.IsApproximated);
    }

    [TestMethod]
    [Requirement("FR-ODP-278")]
    public void MissingStyle_IsReported()
    {
        using var run = new OdfReadRun();

        Assert.IsNull(NumberStyleConverter.Find(run.Index, "N7", OdfStyleSource.Content, run.Scope, null));
        Assert.AreEqual(1, run.Count("PS2306"));
        Assert.IsNull(NumberStyleConverter.Find(run.Index, null, OdfStyleSource.Content, run.Scope, null));
    }

    [TestMethod]
    [DataRow("General")]
    [DataRow("0")]
    [DataRow("0.00")]
    [DataRow("#,##0")]
    [DataRow("#,##0.00")]
    [DataRow("0%")]
    [DataRow("0.0%")]
    [DataRow("0.00E+00")]
    [DataRow("#,##0;-#,##0")]
    [DataRow("0.0;-0.0;0")]
    [DataRow("yyyy-mm-dd")]
    [DataRow("m/d/yyyy")]
    [DataRow("d-mmm-yy")]
    [DataRow("mmmm yyyy")]
    [DataRow("h:mm:ss")]
    [Requirement("FR-ODP-278")]
    [Requirement("FR-ODP-383")]
    public void Code_WrittenAndReadBack_IsTheSame(string code)
    {
        (string xml, bool isExact) = Write(code);

        Assert.IsTrue(isExact, xml);
        Assert.AreEqual(code, Read(xml)!.Value.Code.Replace("\\", string.Empty, StringComparison.Ordinal).Replace("\"", string.Empty, StringComparison.Ordinal), xml);
    }

    [TestMethod]
    [DataRow("[>100]0;0.0")]
    [Requirement("FR-ODP-383")]
    public void Code_ThatOdfCannotSay_IsWrittenAndNotExact(string code)
    {
        Assert.IsFalse(Write(code).IsExact);
    }

    private static (string Xml, bool IsExact) Write(string code)
    {
        using var run = new OdfReadRun();
        using var output = new MemoryStream();
        bool isExact = false;
        OdfXmlPartWriter.Write(output, OdfRootKind.Content, OdfVersion.Odf13, xml => isExact = NumberStyleConverter.Write(xml, "N", code), run.Scope);
        string text = Encoding.UTF8.GetString(output.ToArray());
        int start = text.IndexOf("<number:", StringComparison.Ordinal);
        return (text[start..text.LastIndexOf("</office:", StringComparison.Ordinal)], isExact);
    }

    private static ConvertedNumberFormat? Read(string styles)
    {
        using var run = new OdfReadRun();
        using XmlReader reader = run.Open(Encoding.UTF8.GetBytes("<office:document-content " + OdfReadRun.Namespaces + "><office:automatic-styles>" + styles + "</office:automatic-styles></office:document-content>"), "content.xml");
        run.Index.ReadPart(reader, OdfStyleSource.Content);
        ConvertedNumberFormat? format = NumberStyleConverter.Find(run.Index, "N", OdfStyleSource.Content, run.Scope, null);
        Assert.AreEqual(0, run.Count("PS2306"));
        return format;
    }
}

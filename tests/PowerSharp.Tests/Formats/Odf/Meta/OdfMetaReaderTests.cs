// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Meta;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Meta;

/// <summary>Tests of <see cref="OdfMetaReader"/> (T23.13.04): each row of table 5.14 and each value type. The names are invented.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-324")]
[Requirement("FR-ODP-325")]
[Requirement("SR-ODP-006")]
public sealed class OdfMetaReaderTests
{
    [TestMethod]
    [DataRow("<dc:title>A &amp; B</dc:title>", "Title", "A & B")]
    [DataRow("<dc:subject>S</dc:subject>", "Subject", "S")]
    [DataRow("<dc:description>D</dc:description>", "Description", "D")]
    [DataRow("<meta:keyword>one</meta:keyword><meta:keyword> two, three </meta:keyword><meta:keyword/>", "Keywords", "one; two, three")]
    [DataRow("<meta:initial-creator>Ada Example</meta:initial-creator>", "Creator", "Ada Example")]
    [DataRow("<dc:creator>Ben Sample</dc:creator>", "LastModifiedBy", "Ben Sample")]
    [DataRow("<meta:editing-cycles>7</meta:editing-cycles>", "Revision", "7")]
    [DataRow("<dc:language>de-CH</dc:language>", "Language", "de-CH")]
    [DataRow("<meta:creation-date>2026-03-14T10:30:05</meta:creation-date>", "Created", "2026-03-14T10:30:05.0000000+00:00")]
    [DataRow("<dc:date>2026-03-15T11:00:00.123456789</dc:date>", "Modified", "2026-03-15T11:00:00.1234567+00:00")]
    [DataRow("<meta:print-date>2026-03-16T12:00:00+05:30</meta:print-date>", "LastPrinted", "2026-03-16T12:00:00.0000000+05:30")]
    public void Read_CoreRows(string xml, string property, string expected)
    {
        using var run = new OdfReadRun();
        _ = run.ReadMeta(xml);
        CoreProperties core = run.Presentation.Properties.Core;
        string? actual = property switch
        {
            "Title" => core.Title,
            "Subject" => core.Subject,
            "Description" => core.Description,
            "Keywords" => core.Keywords,
            "Creator" => core.Creator,
            "LastModifiedBy" => core.LastModifiedBy,
            "Revision" => core.Revision,
            "Language" => core.Language,
            "Created" => core.Created?.ToString("O"),
            "Modified" => core.Modified?.ToString("O"),
            _ => core.LastPrinted?.ToString("O"),
        };
        Assert.AreEqual(expected, actual);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void Read_ExtendedRows()
    {
        using var run = new OdfReadRun();
        OdfMetaReader meta = run.ReadMeta(
            "<meta:generator>LibreOffice/26.8.3.1$Windows_X86_64 LibreOffice_project/abc</meta:generator><meta:editing-duration>P1DT2H3M4S</meta:editing-duration>"
            + "<meta:template xlink:type=\"simple\" xlink:href=\"../t.otp\" xlink:title=\"Blue\"/>");
        ExtendedProperties extended = run.Presentation.Properties.Extended;
        Assert.AreEqual("LibreOffice", extended.Application);
        Assert.AreEqual("26.0008", extended.AppVersion);
        Assert.AreEqual(new TimeSpan(1, 2, 3, 4), extended.TotalEditingTime);
        Assert.AreEqual("Blue", extended.Template);
        Assert.AreEqual(OdfProducer.LibreOffice, meta.Generator.Producer);
    }

    [TestMethod]
    [DataRow("xlink:href=\"t.otp\" xlink:title=\"\"", "t.otp")]
    [DataRow("xlink:href=\"\" xlink:title=\"Tpl\"", "Tpl")]
    [DataRow("xlink:href=\"\"", null)]
    public void Read_Template_IsTheTitleOrTheReference(string attributes, string? expected)
    {
        using var run = new OdfReadRun();
        _ = run.ReadMeta("<meta:template " + attributes + "/>");
        Assert.AreEqual(expected, run.Presentation.Properties.Extended.Template);
    }

    [TestMethod]
    public void Read_ElementsWithoutAProperty_ArePreservedForTheWriter()
    {
        const string Kept =
            "<meta:document-statistic meta:page-count=\"3\"/><meta:printed-by>Cy Test</meta:printed-by><meta:hyperlink-behaviour office:target-frame-name=\"_blank\"/><meta:auto-reload meta:delay=\"PT5S\"/>";
        using var run = new OdfReadRun();
        _ = run.ReadMeta(Kept);
        Assert.AreEqual("document-statistic|printed-by|hyperlink-behaviour|auto-reload", string.Join('|', run.Presentation.Properties.Core.Preserved.Select(static p => p.LocalName)));

        string written = Write(run);
        Assert.Contains("page-count=\"3\"", written);
        Assert.Contains("Cy Test", written);
        Assert.Contains("PT5S", written);
    }

    [TestMethod]
    public void Read_ValueTypes()
    {
        using var run = new OdfReadRun();
        _ = run.ReadMeta(
            Property("f", "float", "1.5") + Property("p", "percentage", "0.25") + Property("c", "currency", "-3") + Property("d", "date", "2026-05-06") + Property("dt", "date", "2026-05-06T07:08:09Z")
            + Property("t", "time", "P1DT2H3M") + Property("b", "boolean", "true") + Property("s", "string", " text ") + "<meta:user-defined meta:name=\"n\">plain</meta:user-defined>");
        CustomPropertyCollection custom = run.Presentation.Properties.Custom;
        Assert.AreEqual(PropertyValue.From(1.5), custom["f"].Value);
        Assert.AreEqual(PropertyValue.From(0.25), custom["p"].Value);
        Assert.AreEqual(PropertyValue.From(-3d), custom["c"].Value);
        Assert.AreEqual(PropertyValue.From(new DateTimeOffset(2026, 5, 6, 0, 0, 0, TimeSpan.Zero)), custom["d"].Value);
        Assert.AreEqual(PropertyValue.From(new DateTimeOffset(2026, 5, 6, 7, 8, 9, TimeSpan.Zero)), custom["dt"].Value);
        Assert.AreEqual(PropertyValue.From("P1DT2H3M"), custom["t"].Value);
        Assert.AreEqual(PropertyValue.From(true), custom["b"].Value);
        Assert.AreEqual(PropertyValue.From(" text "), custom["s"].Value);
        Assert.AreEqual(PropertyValue.From("plain"), custom["n"].Value);
        Assert.IsEmpty(run.Codes);

        string written = Write(run);
        foreach (string type in (string[])["percentage", "currency", "time"])
        {
            Assert.Contains("meta:value-type=\"" + type + "\"", written, "the writer keeps the type");
        }
    }

    [TestMethod]
    [DataRow("float", "one")]
    [DataRow("boolean", "yes")]
    [DataRow("date", "2026-13-01")]
    [DataRow("time", "2 hours")]
    [DataRow("void", "x")]
    public void Read_ValueThatDoesNotFitItsType_IsAStringWithPS2308(string type, string text)
    {
        using var run = new OdfReadRun();
        _ = run.ReadMeta(Property("x", type, text));
        Assert.AreEqual(PropertyValue.From(text), run.Presentation.Properties.Custom["x"].Value);
        Assert.AreEqual(1, run.Count("PS2308"));
        Assert.IsFalse(run.Presentation.Properties.Custom["x"].HasPreserved);
    }

    [TestMethod]
    public void Read_DuplicateAndUnusableNames_AreKept()
    {
        using var run = new OdfReadRun();
        _ = run.ReadMeta(Property("A", "string", "1") + Property("a", "string", "2") + Property(string.Empty, "string", "3") + Property(new string('n', 256), "string", "4"));
        Assert.AreEqual("A", run.Presentation.Properties.Custom.Single().Name);
        Assert.HasCount(1, run.Presentation.Properties.Preserved);
        Assert.HasCount(2, run.Presentation.Properties.Core.Preserved);
        Assert.AreEqual(1, run.Count("PS0714"));
    }

    [TestMethod]
    public void Read_SensitivityLabel_IsALabelOfTheDocument()
    {
        const string Label = "11111111-2222-3333-4444-555555555555";
        const string Site = "66666666-7777-8888-9999-aaaaaaaaaaaa";
        string prefix = "MSIP_Label_" + Label + "_";
        using var run = new OdfReadRun();
        _ = run.ReadMeta(Property(prefix + "Enabled", "string", "true") + Property(prefix + "SiteId", "string", Site) + Property(prefix + "Method", "string", "Standard"));
        Assert.AreEqual(Guid.Parse(Label), run.Presentation.Security.SensitivityLabels.Single().Id);
        Assert.HasCount(3, run.Presentation.Properties.Custom);
    }

    [TestMethod]
    public void Read_MorePropertiesThanTheLimit_Throws()
    {
        using var run = new OdfReadRun(limits: ResourceLimits.Server with { MaxCustomProperties = 1 });
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.ReadMeta(Property("a", "string", "1") + Property("b", "string", "2")));
    }

    [TestMethod]
    public void Read_WhatTheWriterWrote_GivesTheSameProperties()
    {
        using var source = new OdfReadRun();
        CoreProperties core = source.Presentation.Properties.Core;
        core.Title = "Plan";
        core.Keywords = "a; b";
        core.Creator = "Ada Example";
        core.Created = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(1));
        source.Presentation.Properties.Extended.TotalEditingTime = TimeSpan.FromMinutes(90);
        _ = source.Presentation.Properties.Custom.Set("count", PropertyValue.From(4d));

        using var run = new OdfReadRun();
        string written = Write(source);
        int start = written.IndexOf("<office:meta>", StringComparison.Ordinal) + "<office:meta>".Length;
        _ = run.ReadMeta(written[start..written.IndexOf("</office:meta>", StringComparison.Ordinal)]);
        CoreProperties read = run.Presentation.Properties.Core;
        Assert.AreEqual("Plan|a; b|Ada Example", read.Title + "|" + read.Keywords + "|" + read.Creator);
        Assert.AreEqual(core.Created, read.Created);
        Assert.AreEqual(TimeSpan.FromMinutes(90), run.Presentation.Properties.Extended.TotalEditingTime);
        Assert.AreEqual(PropertyValue.From(4d), run.Presentation.Properties.Custom["count"].Value);
        Assert.AreEqual("PowerSharp", run.Presentation.Properties.Extended.Application);
    }

    private static string Property(string name, string type, string text)
    {
        return "<meta:user-defined meta:name=\"" + name + "\" meta:value-type=\"" + type + "\">" + text + "</meta:user-defined>";
    }

    private static string Write(OdfReadRun run)
    {
        using var buffer = new MemoryStream();
        var profile = new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.LibreOffice);
        OdfXmlPartWriter.Write(buffer, OdfRootKind.Meta, OdfVersion.Odf13, xml => OdfMetaWriter.Write(xml, run.Presentation.Properties, profile, run.Scope), run.Scope);
        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The order, the spelling and the declarations of the extensions in a chart part (T16.11.02).</summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("SR-CHM-080")]
[Requirement("SR-CHM-085")]
public sealed class ChartExtensionRegistryTests
{
    internal const string Declarations = " xmlns:c14=\"" + ChartDeck.C14 + "\" xmlns:c15=\"" + ChartExNamespaces.C15 + "\" xmlns:c16=\"" + ChartExNamespaces.C16 + "\"";
    internal const string UniqueId = "<c:ext uri=\"" + ChartExtensionUris.UniqueId + "\"" + "><c16:uniqueId val=\"{00000001-1111-2222-3333-444444444444}\"/></c:ext>";
    private const string Unknown = "<c:ext uri=\"{1}\"><x:one/></c:ext>";
    private const string Other = "<c:ext uri=\"{2}\"><x:two a=\"b\"/></c:ext>";

    [TestMethod]
    [DataRow(Unknown + UniqueId + Other)]
    [DataRow(UniqueId + Unknown + Other)]
    [DataRow(Other + Unknown + UniqueId)]
    [DataRow(UniqueId + UniqueId)]
    [DataRow("<c:ext uri=\"" + ChartExtensionUris.UniqueId + "\"/>" + Unknown)]
    [DataRow("<c:ext uri=\"" + ChartExtensionUris.UniqueId + "\"><c16:uniqueId val=\"{00000001-1111-2222-3333-444444444444}\"/><x:more/></c:ext>")]
    [DataRow("<c:ext><x:none/></c:ext>")]
    public void Extensions_KeepTheirOrder(string extensions)
    {
        Assert.AreEqual("<c:extLst>" + extensions + "</c:extLst>", Write(extensions, out _));
    }

    [TestMethod]
    public void AKnownUri_IsWrittenInTheSpellingOfTheTable()
    {
        string expected = "<c:extLst>" + UniqueId + "</c:extLst>";
        Assert.AreEqual(expected, Write(UniqueId.Replace(ChartExtensionUris.UniqueId, "c3380cc4-5d6e-409c-be32-e72d297353cc", StringComparison.Ordinal), out _));
    }

    [TestMethod]
    public void EachExtension_DeclaresItsNamespace_AndTheRootDoesNot()
    {
        _ = Write(UniqueId, out string xml);
        var root = XElement.Parse(xml);
        Assert.IsFalse(root.Attributes().Any(static attribute => attribute.Value == ChartExNamespaces.C16));
        XElement extension = root.Descendants().Single(static element => element.Name.LocalName == "ext");
        Assert.AreEqual("uri xmlns:c16", string.Join(' ', extension.Attributes().Select(static attribute => attribute.IsNamespaceDeclaration ? "xmlns:" + attribute.Name.LocalName : attribute.Name.LocalName)));
    }

    [TestMethod]
    public void NewExtensions_FollowTheOthersInTheOrderOfTheTable()
    {
        Chart chart = Load(Unknown + UniqueId);
        ChartSeries series = chart.Series[0];
        series.InvertIfNegative = true;
        series.InvertedFillColor = Primitives.Colors.ColorSpec.FromSrgb(255, 0, 0);
        Assert.AreEqual(
            "<c:extLst>" + Unknown + UniqueId + "<c:ext uri=\"" + ChartExtensionUris.InvertedFill + "\"><c14:invertSolidFillFmt><c14:spPr><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill></c14:spPr></c14:invertSolidFillFmt></c:ext></c:extLst>",
            ChartWriting.Element(ChartWriting.Write(chart), "extLst"));
    }

    [TestMethod]
    public void EveryRow_HasItsPrefixAndHosts()
    {
        Assert.AreEqual(
            "c14 c15 c15 c15 c15 c16 c16r3",
            string.Join(' ', ChartExtensionRegistry.All.Select(static row => row.Prefix)));
        foreach (ChartExtension row in ChartExtensionRegistry.All)
        {
            foreach (string host in row.Hosts)
            {
                Assert.AreSame(row, ChartExtensionRegistry.Find(host, row.Uri), host);
            }
        }
    }

    [TestMethod]
    public void AClone_KeepsTheExtensions()
    {
        var deck = new ChartDeck { PlotArea = Group(Unknown + UniqueId + Other) };
        ChartFrame frame = ChartDeck.FrameOf(deck.Load());
        string expected = ChartWriting.Write(frame.Chart);
        Assert.AreEqual(expected, ChartWriting.Write(new ChartCloner().Clone(frame.Chart)));
    }

    private static string Group(string extensions)
    {
        return "<c:barChart><c:ser" + Declarations + "><c:idx val=\"0\"/><c:order val=\"0\"/><c:extLst>" + extensions + "</c:extLst></c:ser></c:barChart>";
    }

    private static Chart Load(string extensions)
    {
        return new ChartDeck { PlotArea = Group(extensions) }.LoadChart();
    }

    private static string Write(string extensions, out string xml)
    {
        xml = ChartWriting.Write(Load(extensions));
        return ChartWriting.Element(xml, "extLst");
    }
}

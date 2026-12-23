// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>Changed charts with kept content have the same bytes from the first save on: a namespace is declared at one place, and not again where the declaration is inherited (FR-CHM-413, FR-CHM-414).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-413")]
[Requirement("FR-CHM-414")]
public sealed class ChartBlockStabilityTests
{
    private const string Part = "ppt/charts/chart1.xml";
    private const string Head = "<c:pieChart><c:varyColors val=\"1\"/>";
    private const string Series = "<c:ser><c:idx val=\"0\"/><c:order val=\"0\"/>";
    private const string Declared = " xmlns:c=\"" + ChartDeck.C + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:mc=\"" + ChartDeck.Mc + "\"";
    private const string Fill = "<c:spPr><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill></c:spPr>";

    [TestMethod]
    [DataRow(Head + Series + "<mc:AlternateContent><mc:Choice Requires=\"x\"><x:a/></mc:Choice><mc:Fallback>" + Fill + "</mc:Fallback></mc:AlternateContent></c:ser></c:pieChart>", DisplayName = "declared on the root")]
    [DataRow(Head + Series + "<mc:AlternateContent" + Declared + "><mc:Choice Requires=\"x\"><x:a/></mc:Choice><mc:Fallback>" + Fill + "</mc:Fallback></mc:AlternateContent></c:ser></c:pieChart>", DisplayName = "declared again on the block")]
    [DataRow(Head + Series + "<mc:AlternateContent><mc:Choice Requires=\"y\" xmlns:y=\"urn:test:y\"><y:a><y:b xmlns:y=\"urn:test:y\"/></y:a><y:c/></mc:Choice><mc:Fallback" + Declared + ">" + Fill + "</mc:Fallback></mc:AlternateContent></c:ser></c:pieChart>", DisplayName = "declared again on the branches")]
    [DataRow(Head + Series + "<mc:AlternateContent><mc:Choice Requires=\"y z\" xmlns:y=\"urn:test:y\" xmlns:z=\"urn:test:z\"><y:a/></mc:Choice><mc:Fallback/></mc:AlternateContent></c:ser></c:pieChart>", DisplayName = "a prefix that only a value names")]
    [DataRow(Head + Series + "<mc:AlternateContent><mc:Choice Requires=\"y\" xmlns:y=\"urn:test:y\"><y:a/></mc:Choice><mc:Choice Requires=\"y\" xmlns:y=\"urn:test:other\"><y:a/></mc:Choice><mc:Fallback/></mc:AlternateContent></c:ser></c:pieChart>", DisplayName = "one prefix for two namespaces")]
    [DataRow(Head + Series + "<mc:AlternateContent><mc:Choice Requires=\"y\" xmlns:y=\"urn:test:y\"><a xmlns=\"urn:test:y\"><b xmlns=\"urn:test:y\"/><c xmlns=\"\"/></a></mc:Choice><mc:Fallback/></mc:AlternateContent></c:ser></c:pieChart>", DisplayName = "the default namespace")]
    [DataRow(Head + Series + "<x:a xmlns:x=\"urn:test:other\"><x:b xmlns:x=\"urn:test:other\"/></x:a></c:ser><x:c xmlns:x=\"urn:test:x\"/></c:pieChart>", DisplayName = "elements with a prefix of the root for another namespace")]
    [DataRow(Head + Series + "<c:extLst><c:ext uri=\"{A}\" xmlns:y=\"urn:test:y\"><y:a/><y:b xmlns:y=\"urn:test:y\"/></c:ext><c:ext uri=\"{B}\" xmlns:y=\"urn:test:other\"><y:a xmlns:c=\"" + ChartDeck.C + "\"><c:v/></y:a></c:ext></c:extLst></c:ser></c:pieChart>", DisplayName = "extensions")]
    [DataRow("<mc:AlternateContent xmlns:y=\"urn:test:y\"><mc:Choice Requires=\"y\"><y:a/></mc:Choice><mc:Fallback>" + Head + Series + "<mc:AlternateContent><mc:Choice Requires=\"y\"><y:b/></mc:Choice><mc:Fallback>" + Fill + "</mc:Fallback></mc:AlternateContent></c:ser></c:pieChart></mc:Fallback></mc:AlternateContent>", DisplayName = "a block in a block")]
    [DataRow("<c:pieChart><mc:AlternateContent xmlns:a=\"n\"><mc:Fallback><a:solidFill></a:solidFill></mc:Fallback></mc:AlternateContent></c:pieChart>", DisplayName = "a block with a prefix of the root for another namespace")]
    [DataRow(Head + Series + "<mc:AlternateContent xmlns:x=\"urn:test:x\"" + Declared + "><mc:Choice Requires=\"x\"><x:a/></mc:Choice><mc:Fallback><c:spPr><a:solidFill><a:srgbClr val=\"FF0000\"/>text</a:solidFill></c:spPr></mc:Fallback></mc:AlternateContent></c:ser></c:pieChart>", DisplayName = "text where none belongs")]
    public void ChangedCharts_HaveTheSameBytesInEverySave(string plotArea)
    {
        byte[] deck = new ChartDeck { PlotArea = plotArea }.Build();
        byte[][] saves = new byte[3][];
        for (int i = 0; i < saves.Length; i++)
        {
            using Presentation presentation = PageRoundTrip.Load(deck);
            Chart chart = ChartDeck.FrameOf(presentation).Chart;
            chart.RoundedCorners = !chart.RoundedCorners;
            chart.RoundedCorners = false;
            Assert.IsTrue(chart.IsChanged);
            deck = ChartDeck.Save(presentation);
            saves[i] = ChartDeck.Bytes(deck, Part);
        }

        string first = System.Text.Encoding.UTF8.GetString(saves[0]);
        Assert.AreEqual(first, System.Text.Encoding.UTF8.GetString(saves[1]));
        Assert.AreEqual(first, System.Text.Encoding.UTF8.GetString(saves[2]));
    }
}

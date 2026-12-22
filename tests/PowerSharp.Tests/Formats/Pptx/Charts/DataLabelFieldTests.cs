// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Charts;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Charts;

/// <summary>The fields in the text of data labels (SR-CHM-054, T16.10.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-CHM-054")]
[Requirement("FR-CHM-146")]
public sealed class DataLabelFieldTests
{
    private const string Id = "{3F2504E0-4F89-11D3-9A0C-0305E82C3301}";

    private static ChartDeck Deck(string runs)
    {
        return ChartDetails.Deck("barChart", "<c:dLbls><c:dLbl><c:idx val=\"4\"/><c:tx><c:rich><a:bodyPr/><a:p>" + runs + "</a:p></c:rich></c:tx>" + ChartDetails.Flags + "</c:dLbl>" + ChartDetails.Flags + "</c:dLbls>");
    }

    private static TextField[] Fields(Chart chart)
    {
        return [.. chart.Series[0].DataLabels!.Labels[0].Text!.Rich!.Paragraphs[0].Items.OfType<TextField>()];
    }

    [TestMethod]
    [DataRow("VALUE", DataLabelField.Value)]
    [DataRow("SERIESNAME", DataLabelField.SeriesName)]
    [DataRow("CATEGORYNAME", DataLabelField.CategoryName)]
    [DataRow("PERCENTAGE", DataLabelField.Percentage)]
    [DataRow("BUBBLESIZE", DataLabelField.BubbleSize)]
    [DataRow("CELLRANGE", DataLabelField.CellRange)]
    [DataRow("CELLREF", DataLabelField.CellReference)]
    [DataRow("TXLINK", null)]
    public void Types(string token, DataLabelField? field)
    {
        string run = "<a:fld id=\"" + Id + "\" type=\"" + token + "\"><a:rPr b=\"1\"/><a:t>[x]</a:t></a:fld>";
        Chart chart = Deck(run).LoadChart();
        FieldType type = Fields(chart)[0].Type;
        Assert.AreEqual(field, DataLabel.GetField(type));
        Assert.AreEqual(token, type.Token);
        if (field is { } known)
        {
            Assert.AreEqual(type, DataLabel.GetFieldType(known));
        }

        Assert.AreEqual(run, ChartDetails.Write(chart, "fld"));
    }

    [TestMethod]
    public void ANewField_GetsAnIdentifierOfItsPlace()
    {
        string first = Edit();
        Assert.AreEqual(first, Edit());
        System.Guid[] ids = [.. System.Xml.Linq.XElement.Parse(first).Descendants().Where(static element => element.Name.LocalName == "fld").Select(static element => System.Guid.Parse(element.Attribute("id")!.Value))];
        Assert.HasCount(3, ids.Distinct().ToArray());
        CollectionAssert.AreEqual(new[] { At(0), At(1), At(2) }, ids);

        static System.Guid At(int position)
        {
            return ChartGuidFactory.Create("/ppt/charts/chart1.xml", "c:ser[0]/c:dLbl[4]", position);
        }

        static string Edit()
        {
            Chart chart = Deck("<a:fld id=\"" + Id + "\" type=\"VALUE\"><a:t>1</a:t></a:fld>").LoadChart();
            DataLabel label = chart.Series[0].DataLabels!.Labels[0];

            // A body that is not in a presentation yet has fields without identifiers.
            TextBody text = label.Text!.Rich!.Clone();
            _ = text.Paragraphs[0].AppendField(DataLabel.GetFieldType(DataLabelField.SeriesName));
            _ = text.Paragraphs[0].AppendField(DataLabel.GetFieldType(DataLabelField.Percentage));
            label.SetText(text);
            return ChartWriting.Write(chart);
        }
    }
}

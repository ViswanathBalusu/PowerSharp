// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Tables;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.Tables.TableOps;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>The values <c>CellValue</c> and <c>CellFormatSpec</c> (spec 13 section 12.3, FR-TBL-401).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-401")]
public sealed class CellValueJsonTests
{
    [TestMethod]
    [DataRow("\"North\"")]
    [DataRow("""{"paragraphs":[{"text":"a"},{"text":"b","level":1}]}""")]
    [DataRow("""{"text":"a","format":{"fill":"accent1"}}""")]
    [DataRow("""{"format":{"fill":{"type":"solid","color":"#FF0000"},"borders":{"outer":{"width":"2pt"},"diagonalUp":"none"},"margins":{"left":91440},"anchor":"middle","anchorCenter":true,"vertical":"vert270","horizontalOverflow":"overflow"}}""")]
    public void EveryForm_IsReadAndWritten(string json)
    {
        CellValueJson value = JsonSerializer.Deserialize(json, TableOperationJsonContext.Default.CellValueJson)!;
        string written = JsonSerializer.Serialize(value, TableOperationJsonContext.Default.CellValueJson);

        using var expected = JsonDocument.Parse(json);
        using var actual = JsonDocument.Parse(written);
        Assert.IsTrue(JsonElement.DeepEquals(expected.RootElement, actual.RootElement), written);
    }

    [TestMethod]
    [DataRow("7")]
    [DataRow("{}")]
    [DataRow("""{"text":"a","paragraphs":[{"text":"b"}]}""")]
    [DataRow("""{"txt":"a"}""")]
    public void OtherForms_AreRefused(string json)
    {
        _ = Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize(json, TableOperationJsonContext.Default.CellValueJson));
    }

    [TestMethod]
    public void EveryMember_ReachesTheCell()
    {
        (Presentation deck, Table table) = Deck(1, 1);

        _ = Kit.ApplyJson(deck, "{ \"ops\": [ { \"op\": \"setCells\", \"target\": \"" + Ref(table) + """
            ", "values": [ [ { "text": "new", "format": {
                "fill": "#102030", "margins": { "left": "4pt", "top": "5pt", "right": "6pt", "bottom": "7pt" },
                "borders": { "diagonalDown": { "color": "#FF0000", "width": "1pt" } },
                "anchor": "middle", "anchorCenter": true, "vertical": "vert270", "horizontalOverflow": "overflow" } } ] ] } ] }
            """).Applied();

        CellFormat format = table[0, 0].Format;
        Assert.AreEqual("new", CellText(table[0, 0]));
        Assert.AreEqual(PowerSharp.Primitives.Colors.ColorSpec.FromHex("102030"), ((SolidFill)format.Fill!).Color);
        Assert.AreEqual("4 5 6 7", string.Join(' ', new[] { format.MarginLeft, format.MarginTop, format.MarginRight, format.MarginBottom }.Select(static margin => margin!.Value.ToPoints())));
        Assert.AreEqual(TextAnchor.Center, format.Anchor);
        Assert.IsTrue(format.AnchorCenter);
        Assert.AreEqual(VerticalTextKind.Vertical270, format.Vertical);
        Assert.AreEqual(TextHorizontalOverflow.Overflow, format.HorizontalOverflow);
        Assert.AreEqual(Length.FromPoints(1), format.BorderDiagonalDown!.Width);
        Assert.IsNull(format.BorderDiagonalUp);
        deck.Dispose();
    }

    [TestMethod]
    [DataRow("""{ "vertical": "sideways" }""", "/ops/0/values/0/0/format/vertical")]
    [DataRow("""{ "margins": { "top": "-1pt" } }""", "/ops/0/values/0/0/format/margins/top")]
    [DataRow("""{ "fill": { "type": "group" } }""", "/ops/0/values/0/0/format/fill/type")]
    [DataRow("""{ "borders": { "left": { "width": "9999pt" } } }""", "/ops/0/values/0/0/format/borders/left/width")]
    [DataRow("{ }", "/ops/0/values/0/0/format")]
    public void WrongMembers_AreReportedAtTheirPlace(string format, string place)
    {
        (Presentation deck, Table table) = Deck(1, 1);

        PowerSharp.Agent.TestKit.OperationOutcome outcome = Kit.ApplyJson(deck, "{ \"ops\": [ { \"op\": \"setCells\", \"target\": \"" + Ref(table) + "\", \"values\": [ [ { \"format\": " + format + " } ] ] } ] }");

        Assert.AreEqual(ApplyStatus.Rejected, outcome.Result.Status);
        Assert.AreEqual(place, outcome.Result.Errors.Single().JsonPointer);
        deck.Dispose();
    }
}

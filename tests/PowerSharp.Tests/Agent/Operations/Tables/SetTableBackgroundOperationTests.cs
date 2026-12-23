// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Tables;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.Tables.TableOps;

namespace PowerSharp.Tests.Agent.Operations.Tables;

/// <summary>The operation <c>setTableBackground</c> (spec 13 section 12.3, FR-TBL-419).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-419")]
public sealed class SetTableBackgroundOperationTests
{
    [TestMethod]
    public void FillAndEffects_AreSet()
    {
        (Presentation deck, Table table) = Run(t => new SetTableBackgroundOperation
        {
            Target = Ref(t),
            Fill = new FillSpecJson(JsonElement.Parse("\"accent2\"")),
            Effects = new EffectsSpecJson(JsonElement.Parse("""{"softEdge":{"radius":"2pt"}}""")),
        });

        Assert.AreEqual(Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent2)), table.Background);
        Assert.AreEqual(2 * 12700, ((EffectList)table.Effects!).SoftEdge!.Radius.Emu);
        deck.Dispose();
    }

    [TestMethod]
    public void NoneDeclares_InheritClears()
    {
        (Presentation deck, Table table) = Run(
            t => new SetTableBackgroundOperation { Target = Ref(t), Fill = new FillSpecJson(JsonElement.Parse("\"none\"")), Effects = new EffectsSpecJson(JsonElement.Parse("\"inherit\"")) },
            static t =>
            {
                t.Background = Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent1));
                t.Effects = EffectList.Empty;
            });

        Assert.AreEqual(Fill.None, table.Background);
        Assert.IsNull(table.Effects);
        _ = Kit.Apply(deck, new SetTableBackgroundOperation { Target = Ref(table), Fill = new FillSpecJson(JsonElement.Parse("\"inherit\"")) }).Applied();
        Assert.IsNull(table.Background);
        deck.Dispose();
    }

    [TestMethod]
    public void Wrong_IsReported_AndNothingChanges()
    {
        (Presentation deck, Table table) = Deck();

        _ = Fails(deck, new SetTableBackgroundOperation { Target = Ref(table) }, "PSA3805");
        _ = Fails(deck, new SetTableBackgroundOperation { Target = Ref(table[0, 0]), Fill = new FillSpecJson(JsonElement.Parse("\"none\"")) }, "PSA1307");
        _ = Fails(deck, new SetTableBackgroundOperation { Target = Ref(table), Fill = new FillSpecJson(JsonElement.Parse("\"nocolor\"")) }, "PSA0405");
        deck.Dispose();
    }
}

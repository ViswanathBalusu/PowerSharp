// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Tables;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.Tables.TableOps;

namespace PowerSharp.Tests.Agent.Operations.Tables;

/// <summary>The operation <c>setTableStyle</c> (spec 13 section 12.3, FR-TBL-416).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-416")]
public sealed class SetTableStyleOperationTests
{
    [TestMethod]
    [DataRow("Medium Style 2 - Accent 1")]
    [DataRow("MEDIUM STYLE 2 - ACCENT 1")]
    [DataRow("mediumStyle2Accent1")]
    [DataRow("{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}")]
    [DataRow("5c22544a-7ee6-4342-b048-85bdc9fd1c3a")]
    public void EveryFormOfAName_SetsTheStyle_AndKeepsTheOptions(string name)
    {
        (Presentation deck, Table table) = Run(t => new SetTableStyleOperation { Target = Ref(t), Style = name }, static t =>
        {
            t.Style = new NoTableStyle();
            t.Options = t.Options with { LastColumn = true };
        });

        Assert.AreEqual(new BuiltInTableStyleReference(BuiltInTableStyle.MediumStyle2Accent1), table.Style);
        Assert.IsTrue(table.Options.LastColumn);
        deck.Dispose();
    }

    [TestMethod]
    public void ASubsetOfTheOptions_ChangesOnlyThose()
    {
        (Presentation deck, Table table) = Run(
            t => new SetTableStyleOperation { Target = Ref(t), Options = new TableOptionsJson { FirstRow = false, LastRow = true } },
            static t => t.Options = new TableOptions(true, true, false, false, true, false, false));

        Assert.AreEqual(new TableOptions(false, true, true, false, true, false, false), table.Options);
        deck.Dispose();
    }

    [TestMethod]
    public void AStyleOfThePresentation_IsFoundByName()
    {
        (Presentation deck, Table table) = Deck();
        TableStyle own = deck.TableStyles.AddCustom("House style");

        _ = Kit.Apply(deck, new SetTableStyleOperation { Target = Ref(table), Style = "house style" }).Applied();

        Assert.AreEqual(new TableStyleIdReference(own.StyleId), table.Style);
        _ = Kit.Apply(deck, new SetTableStyleOperation { Target = Ref(table), Style = "none" }).Applied();
        Assert.IsInstanceOfType<NoTableStyle>(table.Style);
        deck.Dispose();
    }

    [TestMethod]
    public void Wrong_IsReported()
    {
        (Presentation deck, Table table) = Deck();

        OpError unknown = Fails(deck, new SetTableStyleOperation { Target = Ref(table), Style = "Dark Stile 1" }, "PSA1305");
        CollectionAssert.Contains(unknown.Expected.ToArray(), "Dark Style 1");
        _ = Fails(deck, new SetTableStyleOperation { Target = Ref(table), Style = "3" }, "PSA1305");
        _ = Fails(deck, new SetTableStyleOperation { Target = Ref(table[0, 0]), Style = "none" }, "PSA1307");
        _ = Fails(deck, new SetTableStyleOperation { Target = Ref(table) }, "PSA3805");
        deck.Dispose();
    }
}

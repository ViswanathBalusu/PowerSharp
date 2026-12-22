// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Tables;
using PowerSharp.Primitives;
using PowerSharp.Tables;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.Tables.TableOps;
using static PowerSharp.Tests.Tables.TableEditFixtures;

namespace PowerSharp.Tests.Agent.Operations.Tables;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-418")]
public sealed class SizeOperationTests
{
    [TestMethod]
    public void Widths_SetAndEqualize()
    {
        (_, Table set) = Run(t => new SetColumnWidthOperation { Target = Ref(t), Columns = new IndexSelectionJson { From = 0, To = 0 }, Width = LengthJson.FromEmu(1503), KeepTableWidth = true });
        (_, Table equal) = Run(t => new SetColumnWidthOperation { Target = Ref(t), Columns = new IndexSelectionJson(), Equal = true });

        CollectionAssert.AreEqual(new long[] { 1503, 749, 751 }, set.Columns.Select(static c => c.Width.Emu).ToArray());
        CollectionAssert.AreEqual(new long[] { 1001, 1001, 1001 }, equal.Columns.Select(static c => c.Width.Emu).ToArray());
    }

    [TestMethod]
    public void Heights_SetAndEqualize()
    {
        (_, Table set) = Run(t => new SetRowHeightOperation { Target = Ref(t), Rows = new IndexSelectionJson { From = 1, To = 2 }, Height = LengthJson.FromEmu(900) });
        (_, Table equal) = Run(t => new SetRowHeightOperation { Target = Ref(t), Rows = new IndexSelectionJson(), Equal = true });

        CollectionAssert.AreEqual(new long[] { 500, 900, 900 }, set.Rows.Select(static r => r.Height.Emu).ToArray());
        CollectionAssert.AreEqual(new long[] { 501, 501, 501 }, equal.Rows.Select(static r => r.Height.Emu).ToArray());
    }

    [TestMethod]
    public void Invalid_IsReported()
    {
        (Presentation deck, Table table) = Deck();
        string target = Ref(table);
        var all = new IndexSelectionJson();

        _ = Fails(deck, new SetColumnWidthOperation { Target = target, Columns = all, Width = LengthJson.FromEmu(0) }, "PSA1310");
        _ = Fails(deck, new SetColumnWidthOperation { Target = target, Columns = all }, "PSA1310");
        _ = Fails(deck, new SetColumnWidthOperation { Target = target, Columns = new IndexSelectionJson { From = 0, To = 0 }, Width = LengthJson.FromEmu(5000), KeepTableWidth = true }, "PSA1310");
        _ = Fails(deck, new SetRowHeightOperation { Target = target, Rows = new IndexSelectionJson { From = 3, To = 3 }, Equal = true }, "PSA1301");
        deck.Dispose();
    }

    [TestMethod]
    public void Json_Selections()
    {
        (Presentation deck, Table table) = Deck();

        _ = Kit.ApplyJson(deck, "{\"ops\":[{\"op\":\"setRowHeight\",\"target\":\"" + Ref(table) + "\",\"rows\":{\"from\":0,\"to\":1},\"height\":700},{\"op\":\"setColumnWidth\",\"target\":\"" + Ref(table) + "\",\"columns\":\"all\",\"equal\":true}]}").Applied();

        Assert.AreEqual(700, table.Rows[1].Height.Emu);
        deck.Dispose();
    }
}

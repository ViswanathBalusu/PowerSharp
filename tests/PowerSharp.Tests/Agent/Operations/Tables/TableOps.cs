// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Tables;
using PowerSharp.Tables;
using PowerSharp.Tests.Tables;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent.Operations.Tables;

/// <summary>A deck with one table, and the checks that the tests of the table operations share.</summary>
internal static class TableOps
{
    internal static OperationTestKit Kit { get; } = new(new OperationEngine(OperationRegistry.Core));

    internal static (Presentation Deck, Table Table) Deck(int rows = 3, int columns = 3)
    {
        Presentation deck = NewPresentation();
        Table table = TableEditFixtures.Add(deck, rows, columns);
        Touch(deck, table);
        _ = deck.EnableHistory(PowerSharp.AgentInterface.History.HistoryOptions.Default);
        return (deck, table);
    }

    // Makes the objects that the first read makes, so that the comparison of two states sees only changes of the content.
    internal static void Touch(Presentation deck, Table? table)
    {
        _ = deck.TableStyles;
        _ = deck.Images;
        foreach (TableCell cell in table?.Rows.SelectMany(static row => row.Cells) ?? [])
        {
            _ = cell.Format;
        }
    }

    internal static string Ref(object node)
    {
        return ElementRef.Of(node).ToString();
    }

    /// <summary>Applies one operation, checks dry run equal to the real run, and that one undo step gives the table back.</summary>
    internal static (Presentation Deck, Table Table) Run(Func<Table, DeckOperation> operation, Action<Table>? arrange = null, int rows = 3, int columns = 3)
    {
        (Presentation dry, Table dryTable) = Deck(rows, columns);
        (Presentation deck, Table table) = Deck(rows, columns);
        arrange?.Invoke(dryTable);
        arrange?.Invoke(table);
        _ = Kit.DryRunEqualsRealRun(dry, Deck2(rows, columns, arrange, out Table other), ApplyOptions.Default, operation(other));
        string before = TableEditFixtures.Describe(table);
        _ = Kit.Apply(deck, operation(table)).Applied();
        string after = TableEditFixtures.Describe(table);
        TableEditFixtures.AssertInvariants(table);
        Assert.IsNotNull(deck.History!.Undo());
        Assert.AreEqual(before, TableEditFixtures.Describe(table));
        Assert.IsNotNull(deck.History.Redo());
        Assert.AreEqual(after, TableEditFixtures.Describe(table));
        dry.Dispose();
        return (deck, table);
    }

    internal static OpError Fails(Presentation deck, DeckOperation operation, string code)
    {
        ApplyResult result = Kit.RollsBack(deck, operation).Result;
        Assert.AreEqual(1, result.Errors.Count, string.Join("; ", result.Errors));
        Assert.AreEqual(code, result.Errors[0].Code, result.Errors[0].Message);
        Assert.IsFalse(string.IsNullOrEmpty(result.Errors[0].Hint));
        return result.Errors[0];
    }

    private static Presentation Deck2(int rows, int columns, Action<Table>? arrange, out Table table)
    {
        (Presentation deck, table) = Deck(rows, columns);
        arrange?.Invoke(table);
        return deck;
    }
}

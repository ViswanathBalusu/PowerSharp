// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Charts;
using PowerSharp.Tests.Charts.Data;
using PowerSharp.Tests.Formats.Pptx.Charts;

namespace PowerSharp.Tests.Agent.Charts;

/// <summary>A deck with one chart, the chart operations on it and the typed calls that they stand for.</summary>
internal static class ChartOps
{
    public static readonly OperationEngine Engine = new(OperationRegistry.Core);

    /// <summary>Gets the bytes of a deck with a chart of a type: a, b; North 1, 2; South 3, 4.</summary>
    public static byte[] Package(ChartType type = ChartType.ClusteredColumn, Action<Chart>? prepare = null)
    {
        Chart chart = DataCharts.Small(type);
        prepare?.Invoke(chart);
        return ChartDeck.Save(chart.Presentation!);
    }

    /// <summary>Links the chart to a workbook that nothing resolves.</summary>
    public static void Link(Chart chart)
    {
        chart.Data.LinkExternalWorkbook(new Uri("data.xlsx", UriKind.Relative), new ExternalWorkbookLinkOptions { UpdateChartData = false });
    }

    /// <summary>Puts a workbook with other values under the chart without writing the caches.</summary>
    public static void MakeStale(Chart chart)
    {
        Chart other = DataCharts.Small(ChartType.ClusteredColumn);
        other.Series[0].SetValues([5, 6]);
        using var workbook = new System.IO.MemoryStream();
        other.Data.CopyWorkbookTo(workbook);
        workbook.Position = 0;
        chart.Data.ReplaceWorkbook(workbook, refreshCaches: false);
    }

    public static Presentation Load(byte[] package)
    {
        return Presentation.Load(new System.IO.MemoryStream(package));
    }

    public static Chart ChartOf(Presentation deck)
    {
        return ChartDeck.FrameOf(deck).Chart;
    }

    /// <summary>Applies operations; <c>@</c> stands for the ref of the chart.</summary>
    public static ApplyResult Apply(Presentation deck, string operations, ApplyOptions? options = null)
    {
        string json = operations.Replace("@", ElementRef.Of(ChartOf(deck)).ToString(), StringComparison.Ordinal);
        RequestReadResult read = RequestReader.Read("{ \"ops\": [ " + json + " ] }", OperationRegistry.Core, null);
        Assert.IsNotNull(read.Request, "The request cannot be read: " + string.Join("; ", read.Errors));
        return Engine.Apply(deck, read.Request.Operations, options ?? ApplyOptions.Default);
    }

    public static string Errors(ApplyResult result)
    {
        return string.Join("; ", result.Errors.Select(static error => error.Code + " " + error.JsonPointer + " " + error.Message));
    }

    /// <summary>
    /// The operations save the same file as the typed calls; a dry run changes nothing; undo gives the old file back and redo the new one.
    /// </summary>
    public static void Same(string operations, Action<Chart> typed, ChartType type = ChartType.ClusteredColumn, Action<Chart>? prepare = null, byte[]? deckBytes = null)
    {
        byte[] package = deckBytes ?? Package(type, prepare);
        byte[] untouched = ChartDeck.Save(Load(package));

        using Presentation dry = Load(package);
        ApplyResult tried = Apply(dry, operations, new ApplyOptions(DryRun: true));
        Assert.AreEqual(ApplyStatus.Applied, tried.Status, Errors(tried));
        CollectionAssert.AreEqual(untouched, ChartDeck.Save(dry), "A dry run changed the deck.");

        using Presentation deck = Load(package);
        ApplyResult result = Apply(deck, operations);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, Errors(result));
        using Presentation other = Load(package);
        typed(ChartOf(other));
        byte[] expected = ChartDeck.Save(other);
        CollectionAssert.AreEqual(expected, ChartDeck.Save(deck), "The operation and the typed calls save different files.");
        CollectionAssert.AreNotEqual(untouched, expected, "The operation changes nothing, so it proves nothing.");

        using Presentation undone = Load(package);
        _ = undone.EnableHistory(HistoryOptions.Default);
        _ = Apply(undone, operations);
        Assert.IsNotNull(undone.History!.Undo());
        Assert.AreEqual("", Difference(untouched, ChartDeck.Save(undone)), "Undo does not give the old file back.");
        Assert.IsNotNull(undone.History.Redo());
        CollectionAssert.AreEqual(expected, ChartDeck.Save(undone), "Redo does not give the new file back.");
    }

    /// <summary>Applies an operation that must be refused with one error, and checks that the deck stays as it is.</summary>
    public static OpError Refused(string operation, string code, string pointer, ChartType type = ChartType.ClusteredColumn, Action<Chart>? prepare = null, byte[]? deckBytes = null)
    {
        byte[] package = deckBytes ?? Package(type, prepare);
        using Presentation deck = Load(package);
        ApplyResult result = Apply(deck, operation);
        Assert.AreEqual(ApplyStatus.Rejected, result.Status, Errors(result));
        Assert.HasCount(1, result.Errors, Errors(result));
        OpError error = result.Errors[0];
        Assert.AreEqual(code, error.Code, Errors(result));
        StringAssert.EndsWith(error.JsonPointer, pointer, StringComparison.Ordinal);
        Assert.IsFalse(string.IsNullOrEmpty(error.Hint), "The error has no hint.");
        CollectionAssert.AreEqual(ChartDeck.Save(Load(package)), ChartDeck.Save(deck));
        return error;
    }

    private static string Difference(byte[] expected, byte[] actual)
    {
        using var first = new System.IO.Compression.ZipArchive(new System.IO.MemoryStream(expected));
        using var second = new System.IO.Compression.ZipArchive(new System.IO.MemoryStream(actual));
        return string.Join(' ', first.Entries.Where(entry => second.GetEntry(entry.FullName) is not { } other || !Same(entry.FullName, Bytes(entry), Bytes(other))).Select(static entry => entry.FullName));

        // A part that was written anew may differ from the copied one in its XML form only.
        static bool Same(string name, byte[] first, byte[] second)
        {
            return first.SequenceEqual(second)
                || (name.EndsWith(".xml", StringComparison.Ordinal)
                    && System.Xml.Linq.XNode.DeepEquals(Plain(first), Plain(second)));
        }

        // Namespace declarations are a matter of the writer, not of the content.
        static System.Xml.Linq.XElement Plain(byte[] part)
        {
            System.Xml.Linq.XElement root = System.Xml.Linq.XDocument.Load(new System.IO.MemoryStream(part)).Root!;
            foreach (System.Xml.Linq.XElement element in root.DescendantsAndSelf())
            {
                element.ReplaceAttributes(element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration).ToArray());
            }

            return root;
        }

        static byte[] Bytes(System.IO.Compression.ZipArchiveEntry entry)
        {
            using var copy = new System.IO.MemoryStream();
            using System.IO.Stream open = entry.Open();
            open.CopyTo(copy);
            return copy.ToArray();
        }
    }

    public static IReadOnlyList<LintFinding> Lint(Presentation deck, string code)
    {
        return [.. new DeckLinter(LintRuleRegistry.Core).Lint(deck).Findings.Where(finding => finding.RuleId == code)];
    }
}

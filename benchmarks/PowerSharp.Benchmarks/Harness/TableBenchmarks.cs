// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Tables;
using PowerSharp.Primitives;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Tables;
using PowerSharp.Tables;

namespace PowerSharp.Benchmarks.Harness;

/// <summary>The table benchmarks of story S13.17 on the harness: mapping, edits, effective formats, layout and scene (TR-TBL-013, NFR-TBL-001 to 005).</summary>
/// <remarks>The budgets of NFR-TBL-001 and NFR-TBL-005 are for the difference between a benchmark and the one that ends in <c>.without</c>.</remarks>
internal static class TableBenchmarks
{
    public static IEnumerable<IBenchmark> Create()
    {
        foreach (bool table in (bool[])[false, true])
        {
            string size = table ? "100x20" : "without";
            yield return Micro.Of("table.load." + size, "table", () => new Tuple<byte[]>(TableMappingBenchmarks.CreateDeck(table)), static deck => TableMappingBenchmarks.Load(deck.Item1), Budget("NFR-TBL-001"));
            yield return new Case<Saved>(
                () => Micro.Describe("table.save." + size, "table", Budget("NFR-TBL-001")),
                () => new Saved(table),
                static deck => deck.Save(),
                before: static deck => deck.Touch());
            yield return Micro.Of("table.scene." + (table ? "20x10" : "without"), "table", () => TableSceneBenchmarks.CreateDeck(table), static deck => _ = deck.Slides[0].BuildDisplayList(), Budget("NFR-TBL-005"));

            string[] Budget(string requirement)
            {
                return table ? [requirement] : [];
            }
        }

        yield return Edit("table.edit.insert", static table => table.InsertRows(50, 1), static table => table.DeleteRows(50, 1));
        yield return Edit("table.edit.delete", static table => table.DeleteRows(50, 1), static table => table.InsertRows(50, 1));
        yield return Edit("table.edit.merge", static table => _ = table.MergeCells(new TableRange(10, 10, 2, 2)), static table => table.UnmergeCells(10, 10));
        yield return Edit(
            "table.edit.split",
            static table => table.SplitCell(20, 10, 2, 1),
            static table =>
            {
                table.DeleteColumns(11, 1);
                table.Columns[10].Width = table.Columns[9].Width;
            });

        yield return new Case<Deck>(
            static () => Micro.Describe("table.formats.100x20", "table", "NFR-TBL-002"),
            static () => new Deck(),
            static deck => TableLayoutBenchmarks.ResolveAll(deck.Table),
            before: static deck => TableLayoutBenchmarks.Touch(deck.Table));
        yield return Micro.Of("table.layout.100x20", "table", static () => new Deck(), static deck => _ = TableLayoutEngine.Layout(deck.Table), "NFR-TBL-003");
    }

    private static Case<Deck> Edit(string id, Action<Table> edit, Action<Table> restore)
    {
        return new Case<Deck>(() => Micro.Describe(id, "table", "NFR-TBL-004"), static () => new Deck(), deck => edit(deck.Table), after: deck => restore(deck.Table));
    }

    private sealed class Deck : IDisposable
    {
        private readonly Presentation _presentation;

        public Deck()
        {
            _presentation = TableLayoutBenchmarks.CreateDeck(out Table table);
            Table = table;
        }

        public Table Table { get; }

        public void Dispose()
        {
            _presentation.Dispose();
        }
    }

    private sealed class Saved(bool table) : IDisposable
    {
        private readonly Presentation _presentation = Presentation.Load(TableMappingBenchmarks.CreateDeck(table));
        private readonly MemoryStream _target = new();
        private int _edit;

        // A new name marks the slide as changed, so that the save writes its part again.
        public void Touch()
        {
            _presentation.Slides[0].Name = (++_edit % 2) == 0 ? "a" : "b";
            _target.SetLength(0);
        }

        public void Save()
        {
            _presentation.Save(_target, DocumentFormat.Pptx);
        }

        public void Dispose()
        {
            _presentation.Dispose();
            _target.Dispose();
        }
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Calculation;
using PowerSharp.Spreadsheet.Package;
using PowerSharp.Testing;
using PowerSharp.Tests.Spreadsheet.Package;

namespace PowerSharp.Tests.Spreadsheet.Calculation;

/// <summary>
/// Tests of the volatile functions (T16.22.05, spec 16 FR-CHM-324, section 6.12.6): by default no clock is read and volatile cells and their
/// dependants keep their cached values; <c>TODAY</c> and <c>NOW</c> read <c>RecalculationOptions.Time</c>, else the clock of the load or create
/// options, in its local time zone; <c>RAND</c> and <c>RANDBETWEEN</c> draw from the counter-based SplitMix64 generator. The expected numbers were
/// computed outside PowerSharp from the formulas of section 6.12.6 (an independent script), and SplitMix64 is checked against its published test
/// vectors.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-324")]
public sealed class VolatileTests
{
    private const double Delta = 1e-9;

    // 2024-01-15 is serial 45306 in the 1900 date system.
    private const double January15 = 45306;

    private static ChartWorkbook NewBook(CalculationMode mode = CalculationMode.Manual, bool recalculateVolatile = false, params string[] sheets)
    {
        var book = new ChartWorkbook(ChartWorkbookOptions.Default with { Calculation = mode, RecalculateVolatileFunctions = recalculateVolatile });
        foreach (string name in sheets.Length == 0 ? ["Sheet1"] : sheets)
        {
            book.AddWorksheet(name);
        }

        return book;
    }

    private static void Formula(ChartWorkbook book, string cell, string formula)
    {
        book.GetCell(cell).SetFormula(formula);
    }

    // A formula with a cached value: the value is set first, and setting the formula keeps it.
    private static void Cached(ChartWorkbook book, string cell, double cached, string formula)
    {
        book.GetCell(cell).SetValue(cached);
        book.GetCell(cell).SetFormula(formula);
    }

    // The stored value, read without the first-read evaluation.
    private static CellValue Stored(ChartWorkbook book, string cell)
    {
        Cell at = book.GetCell(cell);
        return at.Worksheet.Store.TryGet(at.Row, at.Column, out CellRecord record) ? record.Value : default;
    }

    private static double StoredNumber(ChartWorkbook book, string cell)
    {
        CellValue value = Stored(book, cell);
        Assert.AreEqual(CellValueKind.Number, value.Kind, cell);
        return value.Number;
    }

    private static CellValue Number(double value)
    {
        return CellValue.FromNumber(value);
    }

    // ------------------------------------------------------------------ by default no clock is read

    [TestMethod]
    public void Default_VolatileCellsAndTheirDependantsKeepTheirCachedValues_AndNoClockIsRead()
    {
        ChartWorkbook book = NewBook(CalculationMode.OnEdit);
        book.TimeProvider = new FailingClock();
        Cached(book, "A1", 1, "TODAY()");
        Cached(book, "B1", 2, "NOW()");
        Cached(book, "C1", 3, "RAND()");
        Cached(book, "D1", 4, "RANDBETWEEN(1,6)");
        Cached(book, "E1", 5, "A1+B1+C1+D1");         // a dependant of volatile cells
        Formula(book, "F1", "2*3");

        RecalculationResult full = book.Recalculate(new RecalculationOptions { Full = true, Time = new FailingClock() });
        RecalculationResult incremental = book.Recalculate();
        book.GetCell("G1").SetValue(1d);                // an edit in OnEdit mode recalculates
        CellValue calculated = book.GetCell("E1").Calculate();

        Assert.AreEqual(1, full.EvaluatedCells, "Only F1.");
        Assert.AreEqual(0, incremental.EvaluatedCells);
        Assert.AreEqual(Number(5), calculated);
        Assert.AreEqual(Number(1), Stored(book, "A1"));
        Assert.AreEqual(Number(2), Stored(book, "B1"));
        Assert.AreEqual(Number(3), Stored(book, "C1"));
        Assert.AreEqual(Number(4), Stored(book, "D1"));
        Assert.AreEqual(Number(5), Stored(book, "E1"));
        Assert.AreEqual(Number(6), Stored(book, "F1"));
    }

    [TestMethod]
    public void Default_EvaluatedNonVolatileCells_NeverReadTheClock()
    {
        // The clock is read lazily: a run that includes volatile functions but evaluates no TODAY or NOW reads nothing.
        ChartWorkbook book = NewBook();
        book.TimeProvider = new FailingClock();
        Formula(book, "A1", "RAND()");
        Formula(book, "B1", "DATE(2024,1,15)+1");

        _ = book.Recalculate(new RecalculationOptions { Full = true, IncludeVolatile = true });

        Assert.AreEqual(Number(January15 + 1), Stored(book, "B1"));
    }

    // ------------------------------------------------------------------ TODAY and NOW

    [TestMethod]
    public void TodayAndNow_ReadTheOptionsClockInItsLocalTimeZone()
    {
        // 2024-01-15 20:00 UTC is 2024-01-16 01:30 at +05:30: TODAY is 45307 and NOW 45307 + 1.5/24.
        ChartWorkbook book = NewBook();
        book.TimeProvider = new FailingClock();
        Cached(book, "A1", 1, "TODAY()");
        Cached(book, "B1", 2, "NOW()");
        Cached(book, "C1", 3, "A1+1");
        var clock = new FixedClock(new DateTimeOffset(2024, 1, 15, 20, 0, 0, TimeSpan.Zero), TimeSpan.FromMinutes(330));

        _ = book.Recalculate(new RecalculationOptions { IncludeVolatile = true, Time = clock });

        Assert.AreEqual(Number(January15 + 1), Stored(book, "A1"));
        Assert.AreEqual(January15 + 1 + (1.5 / 24), StoredNumber(book, "B1"), Delta);
        Assert.AreEqual(Number(January15 + 2), Stored(book, "C1"));
    }

    [TestMethod]
    public void TodayAndNow_WithoutTheOptionsClock_ReadTheWorkbooksClock()
    {
        ChartWorkbook book = NewBook(recalculateVolatile: true);
        book.TimeProvider = new FixedClock(new DateTimeOffset(2024, 1, 15, 6, 0, 0, TimeSpan.Zero), TimeSpan.Zero);
        Cached(book, "A1", 1, "NOW()");

        _ = book.Recalculate();

        Assert.AreEqual(January15 + 0.25, StoredNumber(book, "A1"), Delta);
    }

    [TestMethod]
    public void TodayAndNow_OfALoadedWorkbook_ReadTheClockOfTheLoad()
    {
        string sheet =
            "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData><row r=\"1\">"
            + "<c r=\"A1\"><f>TODAY()</f><v>1</v></c></row></sheetData></worksheet>";
        byte[] bytes = WorkbookTestPackages.Package(worksheetBytes: WorkbookTestPackages.Utf8(sheet));
        var clock = new FixedClock(new DateTimeOffset(2024, 1, 15, 12, 0, 0, TimeSpan.Zero), TimeSpan.Zero);
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()), timeProvider: clock);
        ChartWorkbook book = WorkbookPackageReader.Read(new MemorySource(bytes), ChartWorkbookOptions.Default, scope).Workbook!;

        Assert.AreSame(clock, book.TimeProvider);
        Assert.AreEqual(Number(1), Stored(book, "A1"), "Loading reads no clock and keeps the cached value.");
        _ = book.Recalculate(new RecalculationOptions { IncludeVolatile = true });
        Assert.AreEqual(Number(January15), Stored(book, "A1"));
    }

    [TestMethod]
    public void TodayAndNow_OfACreatedWorkbook_ReadTheClockOfTheCreate()
    {
        var clock = new FixedClock(new DateTimeOffset(2024, 1, 15, 12, 0, 0, TimeSpan.Zero), TimeSpan.Zero);
        ChartWorkbook book = NewWorkbookTemplate.Create(ChartWorkbookOptions.Default with { Calculation = CalculationMode.Manual }, timeProvider: clock);
        Formula(book, "A1", "TODAY()");

        Assert.AreSame(clock, book.TimeProvider);
        Assert.AreSame(TimeProvider.System, NewWorkbookTemplate.Create(ChartWorkbookOptions.Default).TimeProvider);
        _ = book.Recalculate();                         // no cached value: evaluated even though volatile recalculation is off
        Assert.AreEqual(Number(January15), Stored(book, "A1"));
    }

    [TestMethod]
    public void TodayAndNow_ReadTheClockOncePerRecalculation()
    {
        ChartWorkbook book = NewBook();
        var clock = new CountingClock(new DateTimeOffset(2024, 1, 15, 0, 0, 0, TimeSpan.Zero));
        Formula(book, "A1", "NOW()");
        Formula(book, "B1", "NOW()+TODAY()");
        Formula(book, "Sheet1!C5", "TODAY()");

        _ = book.Recalculate(new RecalculationOptions { IncludeVolatile = true, Time = clock });

        Assert.AreEqual(1, clock.Reads);
        Assert.AreEqual(Number(January15), Stored(book, "A1"), "Every call of the run sees the first reading, although the clock advances.");
        Assert.AreEqual(Number(2 * January15), Stored(book, "B1"));
        Assert.AreEqual(Number(January15), Stored(book, "C5"));
    }

    // ------------------------------------------------------------------ the generator

    [TestMethod]
    public void SplitMix64_MatchesThePublishedTestVectors()
    {
        // The first outputs of the reference SplitMix64 with states 0 and 1234567.
        Assert.AreEqual(0xE220A8397B1DCDAFUL, CounterRandom.SplitMix64(0));
        Assert.AreEqual(6457827717110365317UL, CounterRandom.SplitMix64(1234567));
        Assert.AreEqual(3203168211198807973UL, CounterRandom.SplitMix64(unchecked(1234567UL + 0x9E3779B97F4A7C15UL)));
    }

    [TestMethod]
    public void CounterRandom_GivesTheNumbersOfItsKeys()
    {
        var generator = new CounterRandom(0, 0, 0, 0);

        Assert.AreEqual(0.1296456182997474, generator.Next());
        Assert.AreEqual(0.16526896395580137, generator.Next());
        Assert.AreEqual(2UL, generator.Position);
        Assert.AreEqual(0.8745171310578492, CounterRandom.Draw(42, 0, 1, 1, 0));
        Assert.AreEqual(0.23011702022018832, CounterRandom.Draw(2024, 0, 0, 0, 0));
        Assert.AreEqual(0.48470893416670224, CounterRandom.Draw(42, 1, 0, 0, 0));
        Assert.AreEqual(0.17173719855229574, CounterRandom.Draw(7, 0, 0, 0, 0));
    }

    [TestMethod]
    public void RandAndRandBetween_WithAFixedSeed_GiveKnownValues()
    {
        // w, r and c are zero-based: Sheet1!B2 is (0, 1, 1) and Sheet2!A1 is (1, 0, 0).
        ChartWorkbook book = NewBook(CalculationMode.Manual, false, "Sheet1", "Sheet2");
        Formula(book, "Sheet1!B2", "RANDBETWEEN(1,6)");         // 1 + floor(0.8745171310578492 * 6) = 6
        Formula(book, "Sheet1!C2", "RANDBETWEEN(1.2,6.8)");     // b 2, t 6: 2 + floor(0.47714968611405595 * 5) = 4
        Formula(book, "Sheet1!D2", "RANDBETWEEN(5,1)");         // b > t
        Formula(book, "Sheet2!A1", "RAND()");

        _ = book.Recalculate(new RecalculationOptions { RandomSeed = 42 });

        Assert.AreEqual(Number(6), Stored(book, "Sheet1!B2"));
        Assert.AreEqual(Number(4), Stored(book, "Sheet1!C2"));
        Assert.AreEqual(CellValue.FromError(CellError.Num), Stored(book, "Sheet1!D2"));
        Assert.AreEqual(Number(0.48470893416670224), Stored(book, "Sheet2!A1"));
    }

    [TestMethod]
    public void Rand_CallPositionCountsTheCallsBeforeItInTheFormula()
    {
        // Seed 0, Sheet1!B1 (0, 0, 1): k = 0 gives 0.8513026201288322 and k = 1 gives 0.1345321208590312; Sheet1!C1 (0, 0, 2), k = 0, gives
        // 0.8905966070102489.
        ChartWorkbook book = NewBook();
        Formula(book, "B1", "RAND()*0+RAND()");
        Formula(book, "C1", "RAND()");                           // a cell of its own starts at k = 0 again

        _ = book.Recalculate();

        Assert.AreEqual(Number(0.1345321208590312), Stored(book, "B1"));
        Assert.AreEqual(Number(0.8905966070102489), Stored(book, "C1"));
    }

    [TestMethod]
    public void Rand_WithoutCachedValueOnFirstRead_UsesSeedZero()
    {
        ChartWorkbook book = NewBook(CalculationMode.OnRefresh);
        Formula(book, "A1", "RAND()");

        Assert.AreEqual(Number(0.1296456182997474), book.GetCell("A1").Value);
    }

    [TestMethod]
    public void Rand_FullAndIncrementalRecalculation_GiveEqualValues()
    {
        // No cached values, so the incremental recalculations evaluate them although volatile recalculation is off.
        static ChartWorkbook Build(bool reversed)
        {
            ChartWorkbook book = NewBook(CalculationMode.Manual, false, "Data", "Sums");
            (string Cell, string Formula)[] formulas =
            [
                ("Data!A1", "RAND()"),
                ("Data!A2", "RANDBETWEEN(1,1000)+RAND()"),
                ("Data!B7", "Data!A1+Data!A2"),
                ("Sums!C3", "SUM(Data!A1:B7)*RAND()"),
                ("Sums!D4", "Sums!C3+RANDBETWEEN(-50,50)"),
            ];
            foreach ((string cell, string formula) in reversed ? formulas.Reverse() : formulas)
            {
                Formula(book, cell, formula);
            }

            return book;
        }

        string[] cells = ["Data!A1", "Data!A2", "Data!B7", "Sums!C3", "Sums!D4"];
        ChartWorkbook full = Build(reversed: false);
        _ = full.Recalculate(new RecalculationOptions { Full = true, RandomSeed = 2024 });

        // Incremental, with the formulas set in the other order.
        ChartWorkbook incremental = Build(reversed: true);
        _ = incremental.Recalculate(new RecalculationOptions { RandomSeed = 2024 });

        foreach (string cell in cells)
        {
            Assert.AreEqual(CellValueKind.Number, Stored(full, cell).Kind, cell);
            Assert.AreEqual(Stored(full, cell), Stored(incremental, cell), cell);
        }

        // Data!A1 is (0, 0, 0) with seed 2024: 0.23011702022018832.
        Assert.AreEqual(Number(0.23011702022018832), Stored(full, "Data!A1"));

        // Cell.Calculate (seed 0) in yet another order evaluates each cell and its precedents only: the values are those of a full run with seed 0.
        ChartWorkbook byCell = Build(reversed: true);
        foreach (string cell in (string[])["Sums!C3", "Data!A2", "Sums!D4", "Data!A1", "Data!B7"])
        {
            _ = byCell.GetCell(cell).Calculate();
        }

        _ = full.Recalculate(new RecalculationOptions { Full = true, IncludeVolatile = true });
        foreach (string cell in cells)
        {
            Assert.AreEqual(Stored(full, cell), Stored(byCell, cell), cell);
            Assert.AreNotEqual(Stored(incremental, cell), Stored(byCell, cell), cell + ": another seed gives other numbers.");
        }
    }
    [TestMethod]
    public void RecalculateVolatileFunctions_EvaluatesVolatileCellsUnlessTheCallSaysOtherwise()
    {
        ChartWorkbook book = NewBook(recalculateVolatile: true);
        Cached(book, "A1", 5, "RAND()");
        Cached(book, "B1", 6, "A1*0+7");

        _ = book.Recalculate(new RecalculationOptions { IncludeVolatile = false });
        Assert.AreEqual(Number(5), Stored(book, "A1"));
        Assert.AreEqual(Number(6), Stored(book, "B1"));

        _ = book.Recalculate();
        Assert.AreEqual(Number(0.1296456182997474), Stored(book, "A1"));
        Assert.AreEqual(Number(7), Stored(book, "B1"));
    }

    /// <summary>A clock that fails the test when it is read.</summary>
    private sealed class FailingClock : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => throw new AssertFailedException("The time zone was read.");

        public override DateTimeOffset GetUtcNow()
        {
            throw new AssertFailedException("The clock was read.");
        }

        public override long GetTimestamp()
        {
            throw new AssertFailedException("The timestamp was read.");
        }
    }

    /// <summary>A clock that always gives the same instant, in a time zone of a fixed offset.</summary>
    private sealed class FixedClock(DateTimeOffset now, TimeSpan offset) : TimeProvider
    {
        private readonly TimeZoneInfo _zone = TimeZoneInfo.CreateCustomTimeZone("Fixed", offset, "Fixed", "Fixed");

        public override TimeZoneInfo LocalTimeZone => _zone;

        public override DateTimeOffset GetUtcNow()
        {
            return now;
        }
    }

    /// <summary>A UTC clock that advances by a day at every reading and counts the readings.</summary>
    private sealed class CountingClock(DateTimeOffset start) : TimeProvider
    {
        public int Reads { get; private set; }

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow()
        {
            return start.AddDays(Reads++);
        }
    }

    /// <summary>A blob source over bytes, which the workbook reopens when it loads a worksheet.</summary>
    private sealed class MemorySource(byte[] bytes) : IBlobSource
    {
        public long Length => bytes.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(bytes, writable: false);
        }
    }
}

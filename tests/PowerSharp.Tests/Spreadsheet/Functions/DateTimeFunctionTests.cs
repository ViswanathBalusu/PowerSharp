// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Spreadsheet;
using PowerSharp.Spreadsheet.Formulas;
using PowerSharp.Spreadsheet.Functions;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Spreadsheet.Functions;

/// <summary>
/// Tests of the 13 P1 date and time functions (T16.21.06, spec 16 FR-CHM-309, sections 6.11.8 and 6.14). Expected serials are worked out by hand
/// from the calendar: 2024-01-01 is serial 45,292 in the 1900 system and 43,830 in the 1904 system (the two differ by 1,462), 2000-01-01 is
/// 36,526, and 9999-12-31 is 2,958,465 and 2,957,003. 2024-01-01 was a Monday and 2024-01-07 a Sunday.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-309")]
public sealed class DateTimeFunctionTests
{
    private const double Tolerance = 1e-12;

    // Sheet1: A1 45292 (2024-01-01), A2 "x", A3 empty, A4 45292.75, B1 #DIV/0!.
    private static ChartWorkbook NewBook(DateSystem system)
    {
        var book = new ChartWorkbook(ChartWorkbookOptions.Default);
        Worksheet sheet = book.AddWorksheet("Sheet1");
        book.DateSystem = system;
        sheet.Store.SetValue(0, 0, CellValue.FromNumber(45292));
        sheet.Store.SetValue(1, 0, CellValue.FromText("x"));
        sheet.Store.SetValue(3, 0, CellValue.FromNumber(45292.75));
        sheet.Store.SetValue(0, 1, CellValue.FromError(CellError.Div0));
        return book;
    }

    // The formula cell is J20, which lines up with none of the cells of the layout.
    private static CellValue Eval(string formula, DateSystem system = DateSystem.Excel1900, TimeProvider? time = null, UnsupportedFunctionLog? log = null)
    {
        ChartWorkbook book = NewBook(system);
        FunctionContext context = time is null ? new FunctionContext(log) : new FunctionContext(log) { Time = time };
        var evaluator = new FormulaEvaluator(new ReferenceResolver(book, book.Worksheets[0]), (19, 9), new FunctionDispatcher(context));
        return evaluator.EvaluateResult(FormulaParser.Parse(formula, FormulaParseContext.CellFormula, book.Options));
    }

    private static void AssertNumber(double expected, string formula, DateSystem system = DateSystem.Excel1900, double tolerance = 0d)
    {
        CellValue value = Eval(formula, system);
        Assert.AreEqual(CellValueKind.Number, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Number, tolerance, formula);
    }

    private static void AssertError(CellError expected, string formula, DateSystem system = DateSystem.Excel1900)
    {
        CellValue value = Eval(formula, system);
        Assert.AreEqual(CellValueKind.Error, value.Kind, formula + " gave " + value);
        Assert.AreEqual(expected, value.Error, formula);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Registration, volatility and the time source.

    [TestMethod]
    public void Register_BindsTheThirteenDateAndTimeFunctions()
    {
        for (FormulaFunctionId id = FormulaFunctionId.Date; id <= FormulaFunctionId.Now; id++)
        {
            Assert.IsNotNull(FunctionBindings.Default.Get(id), id.ToString());
        }

        var bindings = new FunctionBindings();
        DateTimeFunctions.Register(bindings);
        Assert.IsNotNull(bindings.Get(FormulaFunctionId.Weekday));
        Assert.IsNull(bindings.Get(FormulaFunctionId.Sum), "only the date and time functions are bound by Register");
        Assert.Throws<ArgumentNullException>(() => DateTimeFunctions.Register(null!));
    }

    [TestMethod]
    public void TheDateAndTimeFunctions_AreNotReportedAsUnsupported()
    {
        var log = new UnsupportedFunctionLog(null);

        CellValue value = Eval("YEAR(DATE(2024,1,1))+WEEKDAY(45292)", log: log);

        Assert.AreEqual(2026d, value.Number);
        Assert.IsEmpty(log.Met);
    }

    [TestMethod]
    public void OnlyTodayAndNow_AreVolatile()
    {
        for (FormulaFunctionId id = FormulaFunctionId.Date; id <= FormulaFunctionId.Now; id++)
        {
            bool expected = id == FormulaFunctionId.Today || id == FormulaFunctionId.Now;
            Assert.AreEqual(expected, FunctionTable.Describe(id).IsVolatile, id.ToString());
        }
    }

    [TestMethod]
    public void TheContextTimeSource_DefaultsToTheSystemClockAndRefusesNull()
    {
        Assert.AreSame(TimeProvider.System, new FunctionContext().Time);
        Assert.Throws<ArgumentNullException>(() => _ = new FunctionContext { Time = null! });
    }

    [TestMethod]
    public void Today_IsTheIntegerLocalDateOfTheTimeSource()
    {
        // 2026-03-14 22:30 UTC is 2026-03-15 03:30 at +05:00. 2026-01-01 is 46,023, and 31 + 28 + 14 days later is 46,096.
        var clock = new TestClock(new DateTimeOffset(2026, 3, 14, 22, 30, 0, TimeSpan.Zero));
        Assert.AreEqual(46095d, Eval("TODAY()", time: clock).Number, "in UTC the date is 2026-03-14");
        clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("plus5", TimeSpan.FromHours(5), "plus5", "plus5"));

        CellValue value = Eval("TODAY()", time: clock);

        Assert.AreEqual(CellValueKind.Number, value.Kind);
        Assert.AreEqual(46096d, value.Number);
        Assert.AreEqual(44634d, Eval("TODAY()", DateSystem.Excel1904, clock).Number, "1904 system: 1,462 fewer");
    }

    [TestMethod]
    public void Now_IsTheSerialOfTheLocalDateAndTime()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 3, 14, 22, 30, 0, TimeSpan.Zero));
        clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("plus5", TimeSpan.FromHours(5), "plus5", "plus5"));

        CellValue value = Eval("NOW()", time: clock);

        // 03:30 is 3.5 / 24 of a day.
        Assert.AreEqual(CellValueKind.Number, value.Kind);
        Assert.AreEqual(46096d + (3.5d / 24d), value.Number, Tolerance);
        Assert.AreEqual(44634d + (3.5d / 24d), Eval("NOW()", DateSystem.Excel1904, clock).Number, Tolerance);
        clock.Advance(TimeSpan.FromHours(1));
        Assert.AreEqual(46096d + (4.5d / 24d), Eval("NOW()", time: clock).Number, Tolerance, "NOW follows the time source");
    }

    [TestMethod]
    public void TodayAndNow_BeforeTheStartOfTheDateSystemAreNum()
    {
        var early = new TestClock(new DateTimeOffset(1899, 12, 30, 12, 0, 0, TimeSpan.Zero));
        var between = new TestClock(new DateTimeOffset(1903, 12, 31, 12, 0, 0, TimeSpan.Zero));

        Assert.AreEqual(CellError.Num, Eval("TODAY()", time: early).Error);
        Assert.AreEqual(CellError.Num, Eval("NOW()", time: early).Error);
        Assert.AreEqual(CellError.Num, Eval("TODAY()", DateSystem.Excel1904, between).Error);
        Assert.AreEqual(1461d, Eval("TODAY()", DateSystem.Excel1900, between).Number, "1903-12-31 is 1,461 in the 1900 system");
    }

    [TestMethod]
    public void TodayAndNow_TakeNoArguments()
    {
        AssertError(CellError.Value, "TODAY(1)");
        AssertError(CellError.Value, "NOW(1)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // DATE.

    [TestMethod]
    [DataRow("DATE(2024,1,1)", 45292d)]
    [DataRow("DATE(2000,1,1)", 36526d)]
    [DataRow("DATE(1900,1,1)", 1d)]
    [DataRow("DATE(9999,12,31)", 2958465d)]
    [DataRow("DATE(2024.9,1.9,1.9)", 45292d)]
    [DataRow("DATE(\"2024\",\"1\",TRUE)", 45292d)]
    public void Date_BuildsTheSerialOfACalendarDate(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("DATE(124,1,1)", 45292d)]
    [DataRow("DATE(0,1,1)", 1d)]
    [DataRow("DATE(0,3,1)", 61d)]
    [DataRow("DATE(100,1,1)", 36526d)]
    public void Date_AddsNineteenHundredToYearsBelow1900(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    public void Date_TakesYear1899AsYear3799()
    {
        CellValue value = Eval("DATE(1899,12,31)");

        Assert.AreEqual(CellValueKind.Number, value.Kind);
        Assert.AreEqual(Eval("DATE(3799,12,31)").Number, value.Number);
        Assert.AreEqual(CellError.Num, Eval("DATE(-1899,12,31)").Error);
    }

    [TestMethod]
    [DataRow("DATE(2024,13,1)", 45658d)]
    [DataRow("DATE(2024,3,0)", 45351d)]
    [DataRow("DATE(2024,-1,1)", 45231d)]
    [DataRow("DATE(2024,1,-30)", 45261d)]
    [DataRow("DATE(2024,25,1)", 46023d)]
    [DataRow("DATE(2024,1,32)", 45323d)]
    [DataRow("DATE(2023,14,1)", 45323d)]
    [DataRow("DATE(2024,0,1)", 45261d)]
    public void Date_RollsMonthsAndDaysOver(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("DATE(1900,2,29)", 60d)]
    [DataRow("DATE(1900,3,0)", 60d)]
    [DataRow("DATE(1900,2,30)", 61d)]
    [DataRow("DATE(1900,3,1)", 61d)]
    [DataRow("DATE(1900,1,60)", 60d)]
    [DataRow("DATE(1900,1,0)", 0d)]
    [DataRow("DATE(1900,0,31)", 0d)]
    [DataRow("DATE(1900,1,1)", 1d)]
    public void Date_CountsFebruary1900AsTwentyNineDays(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("DATE(-1,1,1)")]
    [DataRow("DATE(10000,1,1)")]
    [DataRow("DATE(9999,12,32)")]
    [DataRow("DATE(9999,13,1)")]
    [DataRow("DATE(1900,1,-1)")]
    [DataRow("DATE(1900,0,1)")]
    [DataRow("DATE(2024,1,1000000000000000)")]
    [DataRow("DATE(2024,1000000000000,1)")]
    public void Date_IsNumOutsideTheDateSystem(string formula)
    {
        AssertError(CellError.Num, formula);
    }

    [TestMethod]
    public void Date_UsesTheSerialsOfThe1904System()
    {
        AssertNumber(43830d, "DATE(2024,1,1)", DateSystem.Excel1904);
        AssertNumber(0d, "DATE(1904,1,1)", DateSystem.Excel1904);
        AssertNumber(59d, "DATE(1904,2,29)", DateSystem.Excel1904);
        AssertNumber(60d, "DATE(1904,3,1)", DateSystem.Excel1904);
        AssertNumber(2957003d, "DATE(9999,12,31)", DateSystem.Excel1904);
        AssertNumber(1461d, "DATE(1908,1,1)", DateSystem.Excel1904);
        AssertError(CellError.Num, "DATE(1904,1,0)", DateSystem.Excel1904);
        AssertError(CellError.Num, "DATE(1900,1,1)", DateSystem.Excel1904);
        AssertError(CellError.Num, "DATE(9999,12,32)", DateSystem.Excel1904);
    }

    [TestMethod]
    public void Date_PropagatesTheFirstErrorAndRefusesText()
    {
        AssertError(CellError.Div0, "DATE(B1,A2,1)");
        AssertError(CellError.Value, "DATE(2024,A2,1)");
        AssertError(CellError.Div0, "DATE(2024,1,B1)");
        AssertError(CellError.Value, "DATE(2024,\"x\",B1)");
        AssertError(CellError.Value, "DATE(2024,1)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // TIME.

    [TestMethod]
    [DataRow("TIME(12,0,0)", 0.5d)]
    [DataRow("TIME(6,0,0)", 0.25d)]
    [DataRow("TIME(0,0,0)", 0d)]
    [DataRow("TIME(18,0,0)", 0.75d)]
    [DataRow("TIME(1,0,0)", 3600d / 86400d)]
    [DataRow("TIME(13,45,30)", 49530d / 86400d)]
    [DataRow("TIME(1.9,2.9,3.9)", 3723d / 86400d)]
    [DataRow("TIME(0,0,86399)", 86399d / 86400d)]
    public void Time_IsTheFractionOfADay(string formula, double expected)
    {
        AssertNumber(expected, formula, tolerance: Tolerance);
    }

    [TestMethod]
    [DataRow("TIME(24,0,0)", 0d)]
    [DataRow("TIME(27,30,15)", 12615d / 86400d)]
    [DataRow("TIME(0,0,86400)", 0d)]
    [DataRow("TIME(0,1440,0)", 0d)]
    [DataRow("TIME(1,-30,0)", 1800d / 86400d)]
    [DataRow("TIME(0,90,-30)", 5370d / 86400d)]
    public void Time_TakesTheTotalOfSecondsModuloOneDay(string formula, double expected)
    {
        AssertNumber(expected, formula, tolerance: Tolerance);
    }

    [TestMethod]
    [DataRow("TIME(0,0,-1)")]
    [DataRow("TIME(-1,0,0)")]
    [DataRow("TIME(1,-61,0)")]
    public void Time_IsNumWhenTheTotalIsNegative(string formula)
    {
        AssertError(CellError.Num, formula);
    }

    [TestMethod]
    public void Time_PropagatesErrors()
    {
        AssertError(CellError.Value, "TIME(1,2,A2)");
        AssertError(CellError.Div0, "TIME(B1,2,\"x\")");
        AssertError(CellError.Value, "TIME(1,2)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // YEAR, MONTH and DAY.

    [TestMethod]
    [DataRow("YEAR(45292)", 2024d)]
    [DataRow("MONTH(45292)", 1d)]
    [DataRow("DAY(45292)", 1d)]
    [DataRow("YEAR(45351)", 2024d)]
    [DataRow("MONTH(45351)", 2d)]
    [DataRow("DAY(45351)", 29d)]
    [DataRow("YEAR(45658)", 2025d)]
    [DataRow("DAY(45291.9999999999)", 31d)]
    [DataRow("DAY(45292.75)", 1d)]
    [DataRow("YEAR(2958465)", 9999d)]
    [DataRow("YEAR(2958465.99999)", 9999d)]
    [DataRow("MONTH(2958465)", 12d)]
    [DataRow("DAY(2958465)", 31d)]
    public void DateParts_ReadTheCalendarDateOfTheSerial(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("YEAR(0)", 1900d)]
    [DataRow("MONTH(0)", 1d)]
    [DataRow("DAY(0)", 0d)]
    [DataRow("YEAR(1)", 1900d)]
    [DataRow("DAY(1)", 1d)]
    [DataRow("YEAR(59)", 1900d)]
    [DataRow("MONTH(59)", 2d)]
    [DataRow("DAY(59)", 28d)]
    [DataRow("MONTH(60)", 2d)]
    [DataRow("DAY(60)", 29d)]
    [DataRow("MONTH(61)", 3d)]
    [DataRow("DAY(61)", 1d)]
    public void DateParts_CountTheFictitious29thOfFebruary1900(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("YEAR(0)", 1904d)]
    [DataRow("MONTH(0)", 1d)]
    [DataRow("DAY(0)", 1d)]
    [DataRow("DAY(59)", 29d)]
    [DataRow("MONTH(60)", 3d)]
    [DataRow("DAY(60)", 1d)]
    [DataRow("YEAR(43830)", 2024d)]
    [DataRow("YEAR(2957003)", 9999d)]
    public void DateParts_UseThe1904System(string formula, double expected)
    {
        AssertNumber(expected, formula, DateSystem.Excel1904);
    }

    [TestMethod]
    [DataRow("YEAR(-1)")]
    [DataRow("MONTH(-0.5)")]
    [DataRow("DAY(-1)")]
    [DataRow("YEAR(2958466)")]
    [DataRow("DAY(3000000)")]
    public void DateParts_AreNumOutsideTheDateSystem(string formula)
    {
        AssertError(CellError.Num, formula);
    }

    [TestMethod]
    public void DateParts_AreNumAtTheLimitOfThe1904System()
    {
        AssertError(CellError.Num, "YEAR(2957004)", DateSystem.Excel1904);
        AssertError(CellError.Num, "DAY(-1)", DateSystem.Excel1904);
        AssertNumber(9999d, "YEAR(2957003.5)", DateSystem.Excel1904);
    }

    [TestMethod]
    public void DateParts_ReadReferencesTextAndErrors()
    {
        AssertNumber(2024d, "YEAR(A1)");
        AssertNumber(1900d, "YEAR(A3)");
        AssertNumber(0d, "DAY(A3)");
        AssertNumber(1d, "DAY(A4)");
        AssertNumber(2024d, "YEAR(\"2024-03-15\")");
        AssertNumber(3d, "MONTH(\"2024-03-15\")");
        AssertNumber(15d, "DAY(\"2024-03-15\")");
        AssertNumber(1d, "MONTH(TRUE)");
        AssertError(CellError.Value, "YEAR(A2)");
        AssertError(CellError.Value, "MONTH(\"not a date\")");
        AssertError(CellError.Div0, "DAY(B1)");
        AssertError(CellError.Value, "YEAR()");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // HOUR, MINUTE and SECOND.

    [TestMethod]
    [DataRow("HOUR(0.75)", 18d)]
    [DataRow("MINUTE(0.75)", 0d)]
    [DataRow("SECOND(0.75)", 0d)]
    [DataRow("HOUR(45000+49530/86400)", 13d)]
    [DataRow("MINUTE(45000+49530/86400)", 45d)]
    [DataRow("SECOND(45000+49530/86400)", 30d)]
    [DataRow("HOUR(0)", 0d)]
    [DataRow("HOUR(1)", 0d)]
    [DataRow("HOUR(0.5)", 12d)]
    [DataRow("MINUTE(0.5+90/1440)", 30d)]
    [DataRow("HOUR(0.5+90/1440)", 13d)]
    public void TimeParts_ReadTheDayFraction(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("SECOND(0.5+0.4/86400)", 0d)]
    [DataRow("SECOND(0.5+0.6/86400)", 1d)]
    [DataRow("SECOND(0.99999)", 59d)]
    [DataRow("MINUTE(0.99999)", 59d)]
    [DataRow("HOUR(0.99999)", 23d)]
    [DataRow("SECOND(0.9999999)", 0d)]
    [DataRow("MINUTE(0.9999999)", 0d)]
    [DataRow("HOUR(0.9999999)", 0d)]
    [DataRow("SECOND(45292.999999)", 0d)]
    public void TimeParts_RoundToTheNearestSecond(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    public void TimeParts_UseBothDateSystemsAndTheirLimits()
    {
        AssertNumber(6d, "HOUR(43830.25)", DateSystem.Excel1904);
        AssertNumber(6d, "HOUR(2957003.25)", DateSystem.Excel1904);
        AssertError(CellError.Num, "HOUR(2957004)", DateSystem.Excel1904);
        AssertNumber(6d, "HOUR(2957004.25)");
        AssertError(CellError.Num, "HOUR(2958466)");
        AssertError(CellError.Num, "MINUTE(-0.5)");
        AssertError(CellError.Num, "SECOND(-1)");
    }

    [TestMethod]
    public void TimeParts_ReadReferencesTextAndErrors()
    {
        AssertNumber(18d, "HOUR(A4)");
        AssertNumber(0d, "HOUR(A3)");
        AssertNumber(12d, "HOUR(\"12:30\")");
        AssertNumber(30d, "MINUTE(\"12:30\")");
        AssertNumber(0d, "SECOND(\"12:30\")");
        AssertError(CellError.Value, "HOUR(A2)");
        AssertError(CellError.Div0, "SECOND(B1)");
        AssertError(CellError.Value, "MINUTE(1,2)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // EDATE and EOMONTH.

    [TestMethod]
    [DataRow("EDATE(45292,1)", 45323d)]
    [DataRow("EDATE(45292,0)", 45292d)]
    [DataRow("EDATE(45292,-1)", 45261d)]
    [DataRow("EDATE(45292,12)", 45658d)]
    [DataRow("EDATE(45292.75,0)", 45292d)]
    [DataRow("EDATE(45292,1.9)", 45323d)]
    [DataRow("EDATE(45292,-1.9)", 45261d)]
    [DataRow("EDATE(DATE(2024,1,31),1)", 45351d)]
    [DataRow("EDATE(DATE(2024,1,31),13)", 45716d)]
    [DataRow("EDATE(DATE(2024,3,31),-1)", 45351d)]
    [DataRow("EDATE(DATE(2024,2,29),12)", 45716d)]
    [DataRow("EDATE(DATE(2024,2,29),48)", 46812d)]
    [DataRow("EDATE(\"2024-01-15\",2)", 45366d)]
    public void EDate_MovesTheMonthAndClipsTheDay(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("EDATE(DATE(1900,1,31),1)", 60d)]
    [DataRow("EDATE(60,1)", 89d)]
    [DataRow("EDATE(60,12)", 425d)]
    [DataRow("EDATE(DATE(1900,3,31),-1)", 60d)]
    [DataRow("EDATE(DATE(1900,3,29),-1)", 60d)]
    [DataRow("EDATE(DATE(1900,3,28),-1)", 59d)]
    [DataRow("EDATE(0,1)", 31d)]
    public void EDate_CountsFebruary1900AsTwentyNineDays(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    public void EDate_UsesThe1904System()
    {
        AssertNumber(43861d, "EDATE(43830,1)", DateSystem.Excel1904);
        AssertNumber(43889d, "EDATE(DATE(2024,1,31),1)", DateSystem.Excel1904);
        AssertNumber(31d, "EDATE(0,1)", DateSystem.Excel1904);
        AssertError(CellError.Num, "EDATE(0,-1)", DateSystem.Excel1904);
        AssertError(CellError.Num, "EDATE(2957003,1)", DateSystem.Excel1904);
    }

    [TestMethod]
    [DataRow("EDATE(-1,1)")]
    [DataRow("EDATE(2958466,0)")]
    [DataRow("EDATE(1,-1)")]
    [DataRow("EDATE(2958465,1)")]
    [DataRow("EDATE(45292,1000000000000)")]
    [DataRow("EDATE(45292,-130000)")]
    public void EDate_IsNumOutsideTheDateSystem(string formula)
    {
        AssertError(CellError.Num, formula);
    }

    [TestMethod]
    [DataRow("EOMONTH(45292,0)", 45322d)]
    [DataRow("EOMONTH(45292,1)", 45351d)]
    [DataRow("EOMONTH(45292,-1)", 45291d)]
    [DataRow("EOMONTH(45292,2)", 45382d)]
    [DataRow("EOMONTH(45292.5,0.9)", 45322d)]
    [DataRow("EOMONTH(DATE(2023,2,10),12)", 45351d)]
    [DataRow("EOMONTH(DATE(2023,2,10),0)", 44985d)]
    [DataRow("EOMONTH(DATE(2024,12,31),-12)", 45291d)]
    [DataRow("EOMONTH(DATE(9999,11,5),1)", 2958465d)]
    public void EoMonth_IsTheLastDayOfTheTargetMonth(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    [DataRow("EOMONTH(DATE(1900,1,15),1)", 60d)]
    [DataRow("EOMONTH(DATE(1900,2,1),0)", 60d)]
    [DataRow("EOMONTH(60,0)", 60d)]
    [DataRow("EOMONTH(60,1)", 91d)]
    [DataRow("EOMONTH(0,0)", 31d)]
    [DataRow("EOMONTH(DATE(1900,3,15),-1)", 60d)]
    [DataRow("EOMONTH(DATE(1900,3,15),-2)", 31d)]
    public void EoMonth_CountsFebruary1900AsTwentyNineDays(string formula, double expected)
    {
        AssertNumber(expected, formula);
    }

    [TestMethod]
    public void EoMonth_UsesThe1904SystemAndRefusesWhatIsOutside()
    {
        AssertNumber(43860d, "EOMONTH(43830,0)", DateSystem.Excel1904);
        AssertNumber(2957003d, "EOMONTH(2957003,0)", DateSystem.Excel1904);
        AssertNumber(30d, "EOMONTH(0,0)", DateSystem.Excel1904);
        AssertError(CellError.Num, "EOMONTH(-1,0)");
        AssertError(CellError.Num, "EOMONTH(2958465,1)");
        AssertError(CellError.Num, "EOMONTH(1,-2)");
        AssertError(CellError.Value, "EOMONTH(45292,A2)");
        AssertError(CellError.Div0, "EOMONTH(B1,1)");
        AssertError(CellError.Value, "EDATE(45292)");
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // WEEKDAY.

    [TestMethod]
    [DataRow(45292, 1, 2d)]
    [DataRow(45292, 2, 1d)]
    [DataRow(45292, 3, 0d)]
    [DataRow(45292, 11, 1d)]
    [DataRow(45292, 12, 7d)]
    [DataRow(45292, 13, 6d)]
    [DataRow(45292, 14, 5d)]
    [DataRow(45292, 15, 4d)]
    [DataRow(45292, 16, 3d)]
    [DataRow(45292, 17, 2d)]
    [DataRow(45298, 1, 1d)]
    [DataRow(45298, 2, 7d)]
    [DataRow(45298, 3, 6d)]
    [DataRow(45298, 11, 7d)]
    [DataRow(45298, 12, 6d)]
    [DataRow(45298, 13, 5d)]
    [DataRow(45298, 14, 4d)]
    [DataRow(45298, 15, 3d)]
    [DataRow(45298, 16, 2d)]
    [DataRow(45298, 17, 1d)]
    [DataRow(45299, 1, 2d)]
    [DataRow(45299, 16, 3d)]
    [DataRow(45296, 1, 6d)]
    [DataRow(45296, 3, 4d)]
    [DataRow(45296, 12, 4d)]
    public void Weekday_NumbersTheDayByEveryReturnType(int serial, int returnType, double expected)
    {
        AssertNumber(expected, "WEEKDAY(" + serial + "," + returnType + ")");
    }

    [TestMethod]
    public void Weekday_DefaultsToTypeOneAndTruncatesTheArguments()
    {
        AssertNumber(2d, "WEEKDAY(45292)");
        AssertNumber(2d, "WEEKDAY(45292.99)");
        AssertNumber(1d, "WEEKDAY(45292,2.9)");
        AssertNumber(7d, "WEEKDAY(45298.5,2)");
        AssertNumber(2d, "WEEKDAY(A1)");
        AssertNumber(1d, "WEEKDAY(\"2024-01-01\",2)");
    }

    [TestMethod]
    [DataRow("WEEKDAY(45292,0)")]
    [DataRow("WEEKDAY(45292,4)")]
    [DataRow("WEEKDAY(45292,10)")]
    [DataRow("WEEKDAY(45292,18)")]
    [DataRow("WEEKDAY(45292,-1)")]
    [DataRow("WEEKDAY(-1)")]
    [DataRow("WEEKDAY(2958466)")]
    [DataRow("WEEKDAY(45292,)")]
    public void Weekday_IsNumForOtherReturnTypesAndSerials(string formula)
    {
        AssertError(CellError.Num, formula);
    }

    [TestMethod]
    public void Weekday_ReproducesTheCalendarOfTheDateSystem()
    {
        // 1900-01-01 shows as a Sunday, one weekday off from the real calendar; from 1900-03-01 the weekdays are real.
        AssertNumber(7d, "WEEKDAY(0)");
        AssertNumber(1d, "WEEKDAY(1)");
        AssertNumber(3d, "WEEKDAY(59)");
        AssertNumber(4d, "WEEKDAY(60)");
        AssertNumber(5d, "WEEKDAY(61)");
        AssertNumber(6d, "WEEKDAY(0)", DateSystem.Excel1904);
        AssertNumber(2d, "WEEKDAY(43830)", DateSystem.Excel1904);
        AssertNumber(1d, "WEEKDAY(43830,2)", DateSystem.Excel1904);
        AssertError(CellError.Num, "WEEKDAY(2957004)", DateSystem.Excel1904);
        AssertError(CellError.Value, "WEEKDAY(A2)");
        AssertError(CellError.Value, "WEEKDAY(45292,A2)");
        AssertError(CellError.Div0, "WEEKDAY(B1)");
        AssertError(CellError.Value, "WEEKDAY(1,2,3)");
    }

    [TestMethod]
    public void TheFunctions_ComposeOnWorkbookSerials()
    {
        AssertNumber(2024d, "YEAR(EDATE(DATE(2023,12,31),1))");
        AssertNumber(29d, "DAY(EOMONTH(DATE(2024,2,1),0))");
        AssertNumber(1d, "WEEKDAY(DATE(2024,1,7))");
        AssertNumber(0.5d, "TIME(HOUR(0.5),MINUTE(0.5),SECOND(0.5))", tolerance: Tolerance);
        AssertNumber(45292.5d, "DATE(2024,1,1)+TIME(12,0,0)", tolerance: Tolerance);
    }
}

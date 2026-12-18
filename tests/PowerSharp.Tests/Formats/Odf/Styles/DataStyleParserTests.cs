// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Styles;

/// <summary>
/// Tests of <see cref="DataStyleReader"/> (T23.03.05, FR-ODP-059, FR-ODP-206): date and time data styles read into the parts they are made of. The six
/// date styles and the two time styles are the forms that LibreOffice writes for its built-in date and time formats, written by hand; the expected parts
/// are the ones the format names, not what the reader produced.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-059")]
public sealed class DataStyleParserTests
{
    private static OdfDataStyleDescription Read(StyleEmissionRun run, string name, OdfStyleSource source = OdfStyleSource.Styles)
    {
        Assert.IsTrue(DataStyleReader.TryReadReferenced(run.Index, name, source, run.Scope, null, out OdfDataStyleDescription? description), "data style " + name);
        return description;
    }

    private static string Parts(OdfDataStyleDescription description)
    {
        return string.Join(
            " ",
            description.Components.Select(static c => c.Kind switch
            {
                OdfDateTimeComponentKind.Text => "'" + c.Text + "'",
                OdfDateTimeComponentKind.Month => (c.IsTextual ? "month-name" : "month") + (c.IsLong ? "-long" : "-short"),
                _ => c.Kind.ToString().ToLowerInvariant() + (c.IsLong ? "-long" : "-short"),
            }));
    }

    private static StyleEmissionRun CreateRun(string styles)
    {
        var run = new StyleEmissionRun();
        run.ReadStylesPart("<office:styles>" + styles + "</office:styles>");
        return run;
    }

    // ---- Six date styles ----

    [TestMethod]
    public void IsoDate_YearMonthDayWithHyphens()
    {
        using StyleEmissionRun run = CreateRun(
            "<number:date-style style:name=\"N84\" number:automatic-order=\"false\">"
            + "<number:year number:style=\"long\"/><number:text>-</number:text><number:month number:style=\"long\"/><number:text>-</number:text><number:day number:style=\"long\"/>"
            + "</number:date-style>");

        OdfDataStyleDescription style = Read(run, "N84");

        Assert.AreEqual(OdfDataStyleKind.Date, style.Kind);
        Assert.AreEqual("year-long '-' month-long '-' day-long", Parts(style));
        Assert.AreEqual((OdfYearForm.FourDigits, OdfMonthForm.PaddedNumber, OdfDayForm.PaddedNumber, OdfWeekdayForm.None), (style.Year, style.Month, style.Day, style.Weekday));
        Assert.AreEqual(false, style.AutomaticOrder);
        Assert.IsTrue(style.HasDate);
        Assert.IsFalse(style.HasTime);
    }

    [TestMethod]
    public void ShortUsDate_MonthDayTwoDigitYear()
    {
        using StyleEmissionRun run = CreateRun(
            "<number:date-style style:name=\"N30\">"
            + "<number:month/><number:text>/</number:text><number:day/><number:text>/</number:text><number:year/>"
            + "</number:date-style>");

        OdfDataStyleDescription style = Read(run, "N30");

        Assert.AreEqual("month-short '/' day-short '/' year-short", Parts(style));
        Assert.AreEqual((OdfYearForm.TwoDigits, OdfMonthForm.Number, OdfDayForm.Number), (style.Year, style.Month, style.Day));
        Assert.IsNull(style.AutomaticOrder);
        Assert.IsFalse(style.FormatSourceIsLanguage);
    }

    [TestMethod]
    public void LongDateWithWeekdayAndMonthName()
    {
        using StyleEmissionRun run = CreateRun(
            "<number:date-style style:name=\"N36\" number:language=\"en\" number:country=\"US\" number:format-source=\"language\" number:automatic-order=\"true\">"
            + "<number:day-of-week number:style=\"long\"/><number:text>, </number:text>"
            + "<number:month number:textual=\"true\" number:style=\"long\"/><number:text> </number:text>"
            + "<number:day/><number:text>, </number:text><number:year number:style=\"long\"/>"
            + "</number:date-style>");

        OdfDataStyleDescription style = Read(run, "N36");

        Assert.AreEqual("dayofweek-long ', ' month-name-long ' ' day-short ', ' year-long", Parts(style));
        Assert.AreEqual((OdfWeekdayForm.LongName, OdfMonthForm.LongName, OdfDayForm.Number, OdfYearForm.FourDigits), (style.Weekday, style.Month, style.Day, style.Year));
        Assert.IsTrue(style.FormatSourceIsLanguage);
        Assert.AreEqual(("en", "US", true), (style.Language, style.Country, style.AutomaticOrder));
    }

    [TestMethod]
    public void AbbreviatedMonthDate_DayMonthNameYear()
    {
        using StyleEmissionRun run = CreateRun(
            "<number:date-style style:name=\"N79\">"
            + "<number:day/><number:text> </number:text><number:month number:textual=\"true\"/><number:text> </number:text><number:year number:style=\"long\"/>"
            + "</number:date-style>");

        OdfDataStyleDescription style = Read(run, "N79");

        Assert.AreEqual("day-short ' ' month-name-short ' ' year-long", Parts(style));
        Assert.AreEqual(OdfMonthForm.ShortName, style.Month);
        Assert.AreEqual(" ", style.Components[1].Text, "a separator of one space is kept");
    }

    [TestMethod]
    public void DateWithTime_HasBothAndTheMinutesAreOfTheClock()
    {
        using StyleEmissionRun run = CreateRun(
            "<number:date-style style:name=\"N50\">"
            + "<number:month number:style=\"long\"/><number:text>/</number:text><number:day number:style=\"long\"/><number:text>/</number:text><number:year number:style=\"long\"/>"
            + "<number:text> </number:text><number:hours number:style=\"long\"/><number:text>:</number:text><number:minutes number:style=\"long\"/>"
            + "</number:date-style>");

        OdfDataStyleDescription style = Read(run, "N50");

        Assert.AreEqual(OdfDataStyleKind.Date, style.Kind, "the element name decides the kind, the parts decide what it has");
        Assert.IsTrue(style.HasDate);
        Assert.IsTrue(style.HasTime);
        Assert.AreEqual((true, true, false, false, true), (style.HasHours, style.HasMinutes, style.HasSeconds, style.IsTwelveHour, style.HasLongHours));
    }

    [TestMethod]
    public void DateWithEraQuarterAndWeek_IsMarkedAsHavingPartsTheModelFormatsLack()
    {
        using StyleEmissionRun run = CreateRun(
            "<number:date-style style:name=\"N90\">"
            + "<number:era/><number:text> </number:text><number:year number:calendar=\"gregorian\"/><number:text> Q</number:text><number:quarter/>"
            + "<number:text> W</number:text><number:week-of-year/>"
            + "</number:date-style>");

        OdfDataStyleDescription style = Read(run, "N90");

        Assert.AreEqual("era-short ' ' year-short ' Q' quarter-short ' W' weekofyear-short", Parts(style));
        Assert.IsTrue(style.HasEraQuarterOrWeek);
        Assert.AreEqual("gregorian", style.Components[2].Calendar);
        Assert.AreEqual(OdfMonthForm.None, style.Month);
    }

    // ---- Two time styles ----

    [TestMethod]
    public void TwentyFourHourTime_WithSeconds()
    {
        using StyleEmissionRun run = CreateRun(
            "<number:time-style style:name=\"N43\">"
            + "<number:hours number:style=\"long\"/><number:text>:</number:text><number:minutes number:style=\"long\"/><number:text>:</number:text><number:seconds number:style=\"long\"/>"
            + "</number:time-style>");

        OdfDataStyleDescription style = Read(run, "N43");

        Assert.AreEqual(OdfDataStyleKind.Time, style.Kind);
        Assert.AreEqual("hours-long ':' minutes-long ':' seconds-long", Parts(style));
        Assert.AreEqual((true, true, true, false, true), (style.HasHours, style.HasMinutes, style.HasSeconds, style.IsTwelveHour, style.HasLongHours));
        Assert.AreEqual(0, style.SecondFractionDigits);
        Assert.IsTrue(style.TruncateOnOverflow);
        Assert.IsFalse(style.HasDate);
    }

    [TestMethod]
    public void TwelveHourTime_WithFractionOfSecondsAndAmPm()
    {
        using StyleEmissionRun run = CreateRun(
            "<number:time-style style:name=\"N46\" number:truncate-on-overflow=\"false\">"
            + "<number:hours/><number:text>:</number:text><number:minutes number:style=\"long\"/><number:text>:</number:text>"
            + "<number:seconds number:style=\"long\" number:decimal-places=\"2\"/><number:text> </number:text><number:am-pm/>"
            + "</number:time-style>");

        OdfDataStyleDescription style = Read(run, "N46");

        Assert.AreEqual("hours-short ':' minutes-long ':' seconds-long ' ' ampm-short", Parts(style));
        Assert.IsTrue(style.IsTwelveHour);
        Assert.IsFalse(style.HasLongHours);
        Assert.AreEqual(2, style.SecondFractionDigits);
        Assert.IsFalse(style.TruncateOnOverflow);
    }

    // ---- Lookup ----

    [TestMethod]
    public void TryReadReferenced_FindsAnAutomaticStyleOfTheFileBeforeACommonStyle()
    {
        using StyleEmissionRun run = CreateRun("<number:date-style style:name=\"N1\"><number:year/></number:date-style>");
        run.ReadContentPart("<office:automatic-styles><number:date-style style:name=\"N1\"><number:day/></number:date-style></office:automatic-styles>");

        Assert.AreEqual("year-short", Parts(Read(run, "N1", OdfStyleSource.Styles)));
        Assert.AreEqual("day-short", Parts(Read(run, "N1", OdfStyleSource.Content)));
    }

    [TestMethod]
    public void TryReadReferenced_AMissingName_IsReported_AndANumberStyleIsNotADateStyle()
    {
        using StyleEmissionRun run = CreateRun("<number:number-style style:name=\"N2\"><number:number number:decimal-places=\"2\"/></number:number-style>");

        Assert.IsFalse(DataStyleReader.TryReadReferenced(run.Index, "missing", OdfStyleSource.Content, run.Scope, null, out _));
        Assert.IsFalse(DataStyleReader.TryReadReferenced(run.Index, "N2", OdfStyleSource.Content, run.Scope, null, out _));
        Assert.IsFalse(DataStyleReader.TryReadReferenced(run.Index, null, OdfStyleSource.Content, run.Scope, null, out _));
        Assert.IsFalse(DataStyleReader.TryReadReferenced(run.Index, string.Empty, OdfStyleSource.Content, run.Scope, null, out _));

        StyleEmissionRun.AssertItems(run.Codes, "PS2306");
    }

    // ---- Damaged and foreign content ----

    [TestMethod]
    public void TryRead_InvalidValues_ReportAndReadAsTheDefault_AndOtherChildrenAreNotParts()
    {
        using StyleEmissionRun run = CreateRun(
            "<number:time-style style:name=\"N3\" number:automatic-order=\"maybe\">"
            + "<style:text-properties fo:color=\"#ff0000\"/>"
            + "<number:hours number:style=\"huge\"/><number:text>:</number:text>"
            + "<number:seconds number:decimal-places=\"-1\"/><number:fraction number:min-denominator-digits=\"2\"/>"
            + "<style:map style:condition=\"value()&gt;0\" style:apply-style-name=\"N4\"/>"
            + "<number:seconds number:decimal-places=\"40\"/>"
            + "</number:time-style>");

        OdfDataStyleDescription style = Read(run, "N3");

        Assert.AreEqual("hours-short ':' seconds-short seconds-short", Parts(style));
        Assert.AreEqual(0, style.Components[2].DecimalPlaces);
        Assert.AreEqual(9, style.Components[3].DecimalPlaces, "above nine digits reads as nine");
        Assert.IsNull(style.AutomaticOrder);
        Assert.AreEqual(9, style.SecondFractionDigits, "the last seconds part is the one summarized");
        StyleEmissionRun.AssertItems(run.Codes.Distinct(), "PS2308");
    }

    [TestMethod]
    public void TryRead_AnElementThatIsNotADateOrTimeStyle_IsNotRead()
    {
        using StyleEmissionRun run = CreateRun("<number:percentage-style style:name=\"N5\"/>");
        Assert.IsTrue(run.Index.TryFindResource(PowerSharp.Formats.Odf.Xml.OdfNamespace.Number, "percentage-style", "N5", OdfStyleSource.Styles, out OdfStyleResource? resource));

        Assert.IsFalse(DataStyleReader.TryRead(resource.Element, run.Scope, null, out OdfDataStyleDescription? description));
        Assert.IsNull(description);
    }

    [TestMethod]
    public void TryRead_AStyleWithoutParts_IsAnEmptyDescription()
    {
        using StyleEmissionRun run = CreateRun("<number:date-style style:name=\"N6\"/>");

        OdfDataStyleDescription style = Read(run, "N6");

        Assert.IsEmpty(style.Components);
        Assert.IsFalse(style.HasDate);
        Assert.IsFalse(style.HasTime);
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        using StyleEmissionRun run = CreateRun(string.Empty);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => DataStyleReader.TryRead(null!, run.Scope, null, out _));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => DataStyleReader.TryReadReferenced(null!, "N1", OdfStyleSource.Styles, run.Scope, null, out _));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => DataStyleReader.TryReadReferenced(run.Index, "N1", OdfStyleSource.Styles, null!, null, out _));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new OdfDataStyleDescription(null!, OdfDataStyleKind.Date, [], null, false, null, null, true));
    }
}

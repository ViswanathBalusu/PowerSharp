// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.RichText;
using PowerSharp.Spreadsheet;
using PowerSharp.Testing;
using PowerSharp.Tests.Slides;

namespace PowerSharp.Tests.RichText.Fields;

/// <summary>T11.05.02: date and time fields. The expected texts are the examples of ECMA-376-1:2016 for a:fld, in spec 11 section 6.4.2.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-163")]
[Requirement("FR-TXT-164")]
[Requirement("FR-TXT-165")]
public sealed class DateTimeFieldTests
{
    [TestMethod]
    [DataRow("datetime", "10/12/2006")]
    [DataRow("datetimeFigureOut", "10/12/2006")]
    [DataRow("datetime1", "10/12/2006")]
    [DataRow("datetime2", "Thursday, October 12, 2006")]
    [DataRow("datetime3", "12 October 2006")]
    [DataRow("datetime4", "October 12, 2006")]
    [DataRow("datetime5", "12-Oct-06")]
    [DataRow("datetime6", "October 06")]
    [DataRow("datetime7", "Oct-06")]
    [DataRow("datetime8", "10/12/2006 4:28 PM")]
    [DataRow("datetime9", "10/12/2006 4:28:34 PM")]
    [DataRow("datetime10", "16:28")]
    [DataRow("datetime11", "16:28:34")]
    [DataRow("datetime12", "4:28 PM")]
    [DataRow("datetime13", "4:28:34 PM")]
    public void EnglishFormats_FollowTheStandard_WhateverTheCultureOfTheThread(string token, string expected)
    {
        var field = new TextField(new FieldType(token));
        var context = new FieldContext { TimeProvider = new SlideEditDeck.FixedTime() };
        CultureInfo before = CultureInfo.CurrentCulture;

        // The tests run with invariant globalization, so a culture that writes everything differently is made by hand.
        var other = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        other.DateTimeFormat.DateSeparator = ".";
        other.DateTimeFormat.TimeSeparator = "h";
        other.DateTimeFormat.AMDesignator = "vorm.";
        other.DateTimeFormat.PMDesignator = "nachm.";
        other.DateTimeFormat.MonthNames = [.. Enumerable.Repeat("Monat", 13)];
        other.DateTimeFormat.AbbreviatedMonthNames = [.. Enumerable.Repeat("Mon", 13)];
        other.DateTimeFormat.DayNames = [.. Enumerable.Repeat("Tag", 7)];
        try
        {
            CultureInfo.CurrentCulture = other;
            Assert.AreEqual(expected, field.Evaluate(context));
            Assert.AreEqual(expected, field.Evaluate(context with { Language = "en-NZ" }), "en-NZ falls back to en-US.");
            Assert.AreEqual(expected, field.Evaluate(context with { Language = "xx" }));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [TestMethod]
    [DataRow(0, "12:05 AM")]
    [DataRow(9, "9:05 AM")]
    [DataRow(12, "12:05 PM")]
    public void TwelveHourClock_HasNoHourZero(int hour, string expected)
    {
        Assert.AreEqual(expected, DateTimeFieldFormatter.Format(FieldType.DateTimeFormat(12), new DateTime(2026, 1, 2, hour, 5, 0), null));
    }

    // The table of the library has en-US only until S11.07; the lookup is checked with a table that has German.
    [TestMethod]
    [DataRow("de-AT", "02.März 26 'x'")]
    [DataRow("DE", "02.März 26 'x'")]
    [DataRow("fr-FR", "3/2/2026")]
    [DataRow(null, "3/2/2026")]
    public void Lookup_GoesFromTheTagToTheLanguageToEnglish(string? tag, string expected)
    {
        NumberFormatCulture names = NumberFormatCulture.Invariant with { MonthNames = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"] };
        var german = new FieldDateTimeLanguage([.. Enumerable.Repeat("dd'.'MMMM yy \\'x\\'", 13)], names);
        var table = new FieldDateTimePatterns([new("en-US", FieldDateTimePatterns.EnglishUnitedStates), new("de-DE", german)]);

        Assert.AreEqual(expected, DateTimeFieldFormatter.Format(FieldType.DateTime, new DateTime(2026, 3, 2), tag, table));
    }

    [TestMethod]
    public void LocalTimeZone_OfTheClockIsUsed()
    {
        var context = new FieldContext { TimeProvider = new Ahead() };

        Assert.AreEqual("1:28", new TextField(FieldType.DateTimeFormat(10)).Evaluate(context));
        Assert.AreEqual("10/13/2006", new TextField(FieldType.DateTime).Evaluate(context));
    }

    private sealed class Ahead : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone { get; } = TimeZoneInfo.CreateCustomTimeZone("ahead", TimeSpan.FromHours(9), null, null);

        public override DateTimeOffset GetUtcNow()
        {
            return SlideEditDeck.Now;
        }
    }
}

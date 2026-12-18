// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Styles;

/// <summary>What a date or time data style is called in ODF.</summary>
internal enum OdfDataStyleKind
{
    /// <summary><c>number:date-style</c>.</summary>
    Date = 0,

    /// <summary><c>number:time-style</c>.</summary>
    Time,
}

/// <summary>The parts a date or time data style is made of (ODF 1.4 Part 3 section 16.27, the children of <c>number:date-style</c> and <c>number:time-style</c>).</summary>
internal enum OdfDateTimeComponentKind
{
    /// <summary><c>number:era</c>.</summary>
    Era = 0,

    /// <summary><c>number:year</c>.</summary>
    Year,

    /// <summary><c>number:quarter</c>.</summary>
    Quarter,

    /// <summary><c>number:month</c>, as a number or as a name (<see cref="OdfDataStyleComponent.IsTextual"/>).</summary>
    Month,

    /// <summary><c>number:week-of-year</c>.</summary>
    WeekOfYear,

    /// <summary><c>number:day-of-week</c>, the name of the weekday.</summary>
    DayOfWeek,

    /// <summary><c>number:day</c>, the day of the month.</summary>
    Day,

    /// <summary><c>number:hours</c>.</summary>
    Hours,

    /// <summary><c>number:minutes</c>.</summary>
    Minutes,

    /// <summary><c>number:seconds</c>.</summary>
    Seconds,

    /// <summary><c>number:am-pm</c>: the hours before it are on the 12-hour clock.</summary>
    AmPm,

    /// <summary><c>number:text</c>: a separator or other literal text.</summary>
    Text,
}

/// <summary>One part of a date or time data style, in the order the style writes them.</summary>
/// <param name="Kind">The part.</param>
/// <param name="IsLong">Whether <c>number:style</c> is <c>long</c> (two digits, or the full name); <see langword="false"/> for <c>short</c>, which is the default.</param>
/// <param name="IsTextual">Whether a month is written as a name (<c>number:textual</c>); <see langword="false"/> for every other part.</param>
/// <param name="Text">The literal text of <see cref="OdfDateTimeComponentKind.Text"/>; empty for every other part.</param>
/// <param name="DecimalPlaces">The digits after the decimal point of <see cref="OdfDateTimeComponentKind.Seconds"/> (<c>number:decimal-places</c>); 0 for every other part.</param>
/// <param name="Calendar"><c>number:calendar</c> of the part, or <see langword="null"/> when it names none.</param>
internal readonly record struct OdfDataStyleComponent(
    OdfDateTimeComponentKind Kind,
    bool IsLong = false,
    bool IsTextual = false,
    string Text = "",
    int DecimalPlaces = 0,
    string? Calendar = null);

/// <summary>How a data style writes the year.</summary>
internal enum OdfYearForm
{
    /// <summary>The style has no year.</summary>
    None = 0,

    /// <summary>Two digits (<c>number:style</c> <c>short</c>).</summary>
    TwoDigits,

    /// <summary>Four digits (<c>long</c>).</summary>
    FourDigits,
}

/// <summary>How a data style writes the month.</summary>
internal enum OdfMonthForm
{
    /// <summary>The style has no month.</summary>
    None = 0,

    /// <summary>The number without a leading zero (<c>3</c>).</summary>
    Number,

    /// <summary>The number with a leading zero (<c>03</c>).</summary>
    PaddedNumber,

    /// <summary>The abbreviated name (<c>Mar</c>).</summary>
    ShortName,

    /// <summary>The full name (<c>March</c>).</summary>
    LongName,
}

/// <summary>How a data style writes the day of the month.</summary>
internal enum OdfDayForm
{
    /// <summary>The style has no day.</summary>
    None = 0,

    /// <summary>The number without a leading zero.</summary>
    Number,

    /// <summary>The number with a leading zero.</summary>
    PaddedNumber,
}

/// <summary>How a data style writes the day of the week.</summary>
internal enum OdfWeekdayForm
{
    /// <summary>The style has no weekday.</summary>
    None = 0,

    /// <summary>The abbreviated name.</summary>
    ShortName,

    /// <summary>The full name.</summary>
    LongName,
}

/// <summary>
/// A date or time data style read into the parts it is made of (FR-ODP-059): what the mapping of date and time fields needs to select the nearest
/// model date format (FR-ODP-206) without looking at the XML again.
/// </summary>
internal sealed class OdfDataStyleDescription
{
    /// <summary>Initializes a description.</summary>
    /// <param name="name">The <c>style:name</c> of the data style.</param>
    /// <param name="kind">Whether the style is a date style or a time style.</param>
    /// <param name="components">The parts in the order the style writes them.</param>
    /// <param name="automaticOrder">The value of <c>number:automatic-order</c>, or <see langword="null"/> when the attribute is absent.</param>
    /// <param name="formatSourceIsLanguage">Whether <c>number:format-source</c> is <c>language</c> (the locale decides the format) rather than <c>fixed</c>, the default.</param>
    /// <param name="language"><c>number:language</c>, or <see langword="null"/>.</param>
    /// <param name="country"><c>number:country</c>, or <see langword="null"/>.</param>
    /// <param name="truncateOnOverflow">The value of <c>number:truncate-on-overflow</c> of a time style (true when absent); true for a date style.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> or <paramref name="components"/> is <see langword="null"/>.</exception>
    public OdfDataStyleDescription(
        string name,
        OdfDataStyleKind kind,
        IReadOnlyList<OdfDataStyleComponent> components,
        bool? automaticOrder,
        bool formatSourceIsLanguage,
        string? language,
        string? country,
        bool truncateOnOverflow)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(components);
        Name = name;
        Kind = kind;
        Components = components;
        AutomaticOrder = automaticOrder;
        FormatSourceIsLanguage = formatSourceIsLanguage;
        Language = language;
        Country = country;
        TruncateOnOverflow = truncateOnOverflow;
        Summarize(components);
    }

    /// <summary>Gets the <c>style:name</c> of the data style.</summary>
    public string Name { get; }

    /// <summary>Gets whether the style is a date style or a time style.</summary>
    public OdfDataStyleKind Kind { get; }

    /// <summary>Gets the parts in the order the style writes them, including the literal texts between them.</summary>
    public IReadOnlyList<OdfDataStyleComponent> Components { get; }

    /// <summary>Gets <c>number:automatic-order</c>: whether the locale may reorder the parts; <see langword="null"/> when the attribute is absent.</summary>
    public bool? AutomaticOrder { get; }

    /// <summary>Gets a value that tells whether <c>number:format-source</c> is <c>language</c>: the format follows the locale, and the parts are the fixed ones the style also lists.</summary>
    public bool FormatSourceIsLanguage { get; }

    /// <summary>Gets <c>number:language</c>, or <see langword="null"/>.</summary>
    public string? Language { get; }

    /// <summary>Gets <c>number:country</c>, or <see langword="null"/>.</summary>
    public string? Country { get; }

    /// <summary>Gets <c>number:truncate-on-overflow</c> (a time style whose hours may exceed 24 sets it to false); true for a date style.</summary>
    public bool TruncateOnOverflow { get; }

    /// <summary>Gets how the year is written.</summary>
    public OdfYearForm Year { get; private set; }

    /// <summary>Gets how the month is written.</summary>
    public OdfMonthForm Month { get; private set; }

    /// <summary>Gets how the day of the month is written.</summary>
    public OdfDayForm Day { get; private set; }

    /// <summary>Gets how the day of the week is written.</summary>
    public OdfWeekdayForm Weekday { get; private set; }

    /// <summary>Gets a value that tells whether the style has an era, a quarter or a week of the year, which the model date formats have no counterpart of.</summary>
    public bool HasEraQuarterOrWeek { get; private set; }

    /// <summary>Gets a value that tells whether the style has hours.</summary>
    public bool HasHours { get; private set; }

    /// <summary>Gets a value that tells whether the style has minutes.</summary>
    public bool HasMinutes { get; private set; }

    /// <summary>Gets a value that tells whether the style has seconds.</summary>
    public bool HasSeconds { get; private set; }

    /// <summary>Gets a value that tells whether the hours are on the 12-hour clock (the style has <c>number:am-pm</c>).</summary>
    public bool IsTwelveHour { get; private set; }

    /// <summary>Gets a value that tells whether the hours are written with two digits.</summary>
    public bool HasLongHours { get; private set; }

    /// <summary>Gets the digits after the decimal point of the seconds; 0 when the style has no seconds or no fraction.</summary>
    public int SecondFractionDigits { get; private set; }

    /// <summary>Gets a value that tells whether the style has any part of a date (a year, a month, a day, a weekday, an era, a quarter or a week).</summary>
    public bool HasDate => Year != OdfYearForm.None || Month != OdfMonthForm.None || Day != OdfDayForm.None || Weekday != OdfWeekdayForm.None || HasEraQuarterOrWeek;

    /// <summary>Gets a value that tells whether the style has any part of a time of day.</summary>
    public bool HasTime => HasHours || HasMinutes || HasSeconds;

    private void Summarize(IReadOnlyList<OdfDataStyleComponent> components)
    {
        foreach (OdfDataStyleComponent component in components)
        {
            switch (component.Kind)
            {
                case OdfDateTimeComponentKind.Year:
                    Year = component.IsLong ? OdfYearForm.FourDigits : OdfYearForm.TwoDigits;
                    break;
                case OdfDateTimeComponentKind.Month:
                    Month = (component.IsTextual, component.IsLong) switch
                    {
                        (true, true) => OdfMonthForm.LongName,
                        (true, false) => OdfMonthForm.ShortName,
                        (false, true) => OdfMonthForm.PaddedNumber,
                        _ => OdfMonthForm.Number,
                    };
                    break;
                case OdfDateTimeComponentKind.Day:
                    Day = component.IsLong ? OdfDayForm.PaddedNumber : OdfDayForm.Number;
                    break;
                case OdfDateTimeComponentKind.DayOfWeek:
                    Weekday = component.IsLong ? OdfWeekdayForm.LongName : OdfWeekdayForm.ShortName;
                    break;
                case OdfDateTimeComponentKind.Era:
                case OdfDateTimeComponentKind.Quarter:
                case OdfDateTimeComponentKind.WeekOfYear:
                    HasEraQuarterOrWeek = true;
                    break;
                case OdfDateTimeComponentKind.Hours:
                    HasHours = true;
                    HasLongHours = component.IsLong;
                    break;
                case OdfDateTimeComponentKind.Minutes:
                    HasMinutes = true;
                    break;
                case OdfDateTimeComponentKind.Seconds:
                    HasSeconds = true;
                    SecondFractionDigits = component.DecimalPlaces;
                    break;
                case OdfDateTimeComponentKind.AmPm:
                    IsTwelveHour = true;
                    break;
                default:
                    break;
            }
        }
    }
}

/// <summary>
/// Reads <c>number:date-style</c> and <c>number:time-style</c> elements into <see cref="OdfDataStyleDescription"/>s (FR-ODP-059, spec 23 section 4.4):
/// the data styles that date and time fields (<c>text:date</c>, <c>text:time</c>, <c>presentation:date-time</c>, FR-ODP-206) and styles
/// (<c>style:data-style-name</c>) refer to.
/// </summary>
/// <remarks>
/// <para>
/// <b>Input.</b> The elements are the ones the style index keeps whole (<see cref="OdfStyleIndex.TryFindResource(OdfNamespace, string?, OdfStyleSource, out OdfStyleResource)"/>),
/// which the XML limits of the operation have already bounded; reading is one pass over the children without recursion, and the cancellation of the
/// operation is looked at for every part.
/// </para>
/// <para>
/// <b>Parts.</b> The children <c>era</c>, <c>year</c>, <c>quarter</c>, <c>month</c>, <c>week-of-year</c>, <c>day-of-week</c>, <c>day</c>, <c>hours</c>,
/// <c>minutes</c>, <c>seconds</c>, <c>am-pm</c> and <c>text</c> of the number namespace are the parts. Any other child (<c>style:text-properties</c>,
/// <c>style:map</c>, an element of another namespace, a part that the format adds later) is not a part of the description. A <c>number:style</c> that
/// is neither <c>short</c> nor <c>long</c>, a boolean that is not a boolean and a negative <c>number:decimal-places</c> report PS2308 and read as the
/// default (<c>short</c>, false, 0); decimal places above 9 read as 9, because no clock has finer parts that a model date format keeps.
/// </para>
/// </remarks>
internal static class DataStyleReader
{
    private const int MaxDecimalPlaces = 9;

    /// <summary>Reads a date or time data style element.</summary>
    /// <param name="element">A <c>number:date-style</c> or <c>number:time-style</c> element.</param>
    /// <param name="scope">The operation scope: diagnostics and cancellation.</param>
    /// <param name="location">Where the element is, for the reports, or <see langword="null"/>.</param>
    /// <param name="description">The description, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the element is a date style or a time style.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static bool TryRead(OdfStyleElement element, OperationScope scope, DiagnosticLocation? location, out OdfDataStyleDescription description)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(scope);
        description = null!;
        OdfDataStyleKind kind;
        if (element.Is(OdfNamespace.Number, "date-style"))
        {
            kind = OdfDataStyleKind.Date;
        }
        else if (element.Is(OdfNamespace.Number, "time-style"))
        {
            kind = OdfDataStyleKind.Time;
        }
        else
        {
            return false;
        }

        var components = new List<OdfDataStyleComponent>(element.Children.Count);
        foreach (OdfStyleElement child in element.Children)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            if (child.Namespace == OdfNamespace.Number && ReadComponent(child, scope, location) is { } component)
            {
                components.Add(component);
            }
        }

        bool? automaticOrder = null;
        if (OdfBoolean.TryRead(element.GetAttribute(OdfNamespace.Number, "automatic-order"), scope, "number:automatic-order", location, out bool order))
        {
            automaticOrder = order;
        }

        bool truncate = true;
        if (kind == OdfDataStyleKind.Time
            && OdfBoolean.TryRead(element.GetAttribute(OdfNamespace.Number, "truncate-on-overflow"), scope, "number:truncate-on-overflow", location, out bool truncated))
        {
            truncate = truncated;
        }

        description = new OdfDataStyleDescription(
            element.GetAttribute(OdfNamespace.Style, "name") ?? string.Empty,
            kind,
            components,
            automaticOrder,
            string.Equals(element.GetAttribute(OdfNamespace.Number, "format-source"), "language", StringComparison.Ordinal),
            element.GetAttribute(OdfNamespace.Number, "language"),
            element.GetAttribute(OdfNamespace.Number, "country"),
            truncate);
        return true;
    }

    /// <summary>
    /// Finds a data style by the name a field or a style gives it (<c>style:data-style-name</c>) and reads it. A name that no data style has is
    /// reported (PS2306); a data style that is not a date or time style (a number or currency style) is not read and not reported.
    /// </summary>
    /// <param name="index">The style index.</param>
    /// <param name="name">The data style name, or <see langword="null"/> for none (nothing is reported).</param>
    /// <param name="source">The file that contains the reference: the automatic data styles of that file are looked at before the common ones.</param>
    /// <param name="scope">The operation scope: diagnostics and cancellation.</param>
    /// <param name="location">Where the reference is, or <see langword="null"/>.</param>
    /// <param name="description">The description, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the name is a date style or a time style.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="index"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static bool TryReadReferenced(
        OdfStyleIndex index,
        string? name,
        OdfStyleSource source,
        OperationScope scope,
        DiagnosticLocation? location,
        out OdfDataStyleDescription description)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(scope);
        description = null!;
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        if (!index.TryFindResource(OdfNamespace.Number, name, source, out OdfStyleResource resource))
        {
            string key = "missing-data-style:" + source.ToString() + ":" + name;
            scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, location, deduplicationKey: key);
            return false;
        }

        return TryRead(resource.Element, scope, resource.Location ?? location, out description);
    }

    private static OdfDataStyleComponent? ReadComponent(OdfStyleElement element, OperationScope scope, DiagnosticLocation? location)
    {
        string? calendar = element.GetAttribute(OdfNamespace.Number, "calendar");
        switch (element.LocalName)
        {
            case "era":
                return new(OdfDateTimeComponentKind.Era, IsLong(element, scope, location), Calendar: calendar);
            case "year":
                return new(OdfDateTimeComponentKind.Year, IsLong(element, scope, location), Calendar: calendar);
            case "quarter":
                return new(OdfDateTimeComponentKind.Quarter, IsLong(element, scope, location), Calendar: calendar);
            case "month":
                _ = OdfBoolean.TryRead(element.GetAttribute(OdfNamespace.Number, "textual"), scope, "number:textual", location, out bool textual);
                return new(OdfDateTimeComponentKind.Month, IsLong(element, scope, location), textual, Calendar: calendar);
            case "week-of-year":
                return new(OdfDateTimeComponentKind.WeekOfYear, Calendar: calendar);
            case "day-of-week":
                return new(OdfDateTimeComponentKind.DayOfWeek, IsLong(element, scope, location), Calendar: calendar);
            case "day":
                return new(OdfDateTimeComponentKind.Day, IsLong(element, scope, location), Calendar: calendar);
            case "hours":
                return new(OdfDateTimeComponentKind.Hours, IsLong(element, scope, location));
            case "minutes":
                return new(OdfDateTimeComponentKind.Minutes, IsLong(element, scope, location));
            case "seconds":
                return new(OdfDateTimeComponentKind.Seconds, IsLong(element, scope, location), DecimalPlaces: DecimalPlaces(element, scope, location));
            case "am-pm":
                return new(OdfDateTimeComponentKind.AmPm);
            case "text":
                return new(OdfDateTimeComponentKind.Text, Text: element.Text);
            default:
                return null;
        }
    }

    private static bool IsLong(OdfStyleElement element, OperationScope scope, DiagnosticLocation? location)
    {
        string? style = element.GetAttribute(OdfNamespace.Number, "style");
        if (style is null || string.Equals(style, "short", StringComparison.Ordinal))
        {
            return false;
        }

        if (string.Equals(style, "long", StringComparison.Ordinal))
        {
            return true;
        }

        OdfValueSupport.ReportInvalid(scope, "number:style", location);
        return false;
    }

    private static int DecimalPlaces(OdfStyleElement element, OperationScope scope, DiagnosticLocation? location)
    {
        if (!OdfNumber.TryReadInt32(element.GetAttribute(OdfNamespace.Number, "decimal-places"), scope, "number:decimal-places", location, out int places))
        {
            return 0;
        }

        if (places < 0)
        {
            OdfValueSupport.ReportInvalid(scope, "number:decimal-places", location);
            return 0;
        }

        return Math.Min(places, MaxDecimalPlaces);
    }
}

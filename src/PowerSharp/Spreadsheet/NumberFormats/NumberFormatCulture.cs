// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Threading;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// The conventions of the output of the number-format engine (spec 16 sections 3.17 and 6.13.12): the separators of numeric
/// sections, the month and day names and the 12-hour designators of date and time sections, the currency symbol, the date and
/// time patterns, and the codes of the culture-defined built-in IDs. The type has no dependency on the host culture or on ICU data;
/// <see cref="FromCultureInfo"/> is the only member that reads a <see cref="CultureInfo"/> (FR-CHM-369).
/// </summary>
/// <remarks>
/// Two values are equal when all their members are equal; names and codes are compared by value, not by list identity.
/// </remarks>
public sealed record NumberFormatCulture
{
    // These tables precede Invariant, because its initializer reads them.
    private static readonly IReadOnlyList<string> s_monthNames = Array.AsReadOnly(
        ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"]);

    private static readonly IReadOnlyList<string> s_abbreviatedMonthNames = Array.AsReadOnly(
        ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"]);

    private static readonly IReadOnlyList<string> s_dayNames = Array.AsReadOnly(
        ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"]);

    private static readonly IReadOnlyList<string> s_abbreviatedDayNames = Array.AsReadOnly(
        ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"]);

    private static readonly ReadOnlyDictionary<int, string> s_noCodes = new(new Dictionary<int, string>());

    private string _decimalSeparator = ".";
    private string _groupSeparator = ",";
    private IReadOnlyList<string> _monthNames = s_monthNames;
    private IReadOnlyList<string> _abbreviatedMonthNames = s_abbreviatedMonthNames;
    private IReadOnlyList<string>? _genitiveMonthNames;
    private IReadOnlyList<string> _dayNames = s_dayNames;
    private IReadOnlyList<string> _abbreviatedDayNames = s_abbreviatedDayNames;
    private string _amDesignator = "AM";
    private string _pmDesignator = "PM";
    private string _currencySymbol = "$";
    private string _shortDatePattern = "m/d/yyyy";
    private string _longDatePattern = "dddd, mmmm d, yyyy";
    private string _longTimePattern = "h:mm:ss AM/PM";
    private ReadOnlyDictionary<int, string> _codeOverrides = s_noCodes;

    // The merged view of BuiltInCodes. It depends on the symbol and the short date pattern, so a copy made by a with expression starts without it.
    private ReadOnlyDictionary<int, string>? _builtInCodes;

    // The first section of the long date and long time patterns, parsed on first use for the system tags [$-F800] and [$-F400]. A copy starts without them.
    private NumberFormatSection? _longDateSection;
    private NumberFormatSection? _longTimeSection;

    /// <summary>Initializes a new instance of the <see cref="NumberFormatCulture"/> class with the en-US conventions of <see cref="Invariant"/>.</summary>
    public NumberFormatCulture()
    {
    }

    private NumberFormatCulture(NumberFormatCulture original)
    {
        ArgumentNullException.ThrowIfNull(original);
        _decimalSeparator = original._decimalSeparator;
        _groupSeparator = original._groupSeparator;
        _monthNames = original._monthNames;
        _abbreviatedMonthNames = original._abbreviatedMonthNames;
        _genitiveMonthNames = original._genitiveMonthNames;
        _dayNames = original._dayNames;
        _abbreviatedDayNames = original._abbreviatedDayNames;
        _amDesignator = original._amDesignator;
        _pmDesignator = original._pmDesignator;
        _currencySymbol = original._currencySymbol;
        _shortDatePattern = original._shortDatePattern;
        _longDatePattern = original._longDatePattern;
        _longTimePattern = original._longTimePattern;
        _codeOverrides = original._codeOverrides;
    }

    /// <summary>Gets the culture of the en-US conventions: decimal point <c>.</c>, group separator <c>,</c>, the English month and day names, <c>AM</c> and <c>PM</c>, the symbol <c>$</c> and the short date <c>m/d/yyyy</c>. It is the default of every option that holds a culture (FR-CHM-369).</summary>
    public static NumberFormatCulture Invariant { get; } = new();

    /// <summary>Gets the text that separates the integer part from the fraction part. The default is <c>.</c>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string DecimalSeparator
    {
        get => _decimalSeparator;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _decimalSeparator = value;
        }
    }

    /// <summary>Gets the text that separates groups of three integer digits. The default is <c>,</c>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string GroupSeparator
    {
        get => _groupSeparator;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _groupSeparator = value;
        }
    }

    /// <summary>Gets the 12 full month names, January first, for <c>mmmm</c>. The default is the English names. A value is copied.</summary>
    /// <exception cref="ArgumentNullException">The value or one of its names is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value does not have 12 names.</exception>
    public IReadOnlyList<string> MonthNames
    {
        get => _monthNames;
        init => _monthNames = Copy(value, 12);
    }

    /// <summary>
    /// Gets the 12 full month names that <c>mmmm</c> shows in a section with a numeric day (<c>d</c> or <c>dd</c>), or <see langword="null"/> when the language has no such
    /// forms and <see cref="MonthNames"/> serves all sections. The tables of cs, fi, pl, ru and uk have them (<c>15 марта 2023</c>, but <c>март</c> alone), as .NET and
    /// Windows long dates do. The default is <see langword="null"/>. A value is copied.
    /// </summary>
    /// <exception cref="ArgumentException">The value does not have 12 names.</exception>
    internal IReadOnlyList<string>? GenitiveMonthNames
    {
        get => _genitiveMonthNames;
        init => _genitiveMonthNames = value is null ? null : Copy(value, 12);
    }

    /// <summary>Gets the 12 abbreviated month names, January first, for <c>mmm</c>. The default is <c>Jan</c> to <c>Dec</c>. A value is copied.</summary>
    /// <exception cref="ArgumentNullException">The value or one of its names is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value does not have 12 names.</exception>
    public IReadOnlyList<string> AbbreviatedMonthNames
    {
        get => _abbreviatedMonthNames;
        init => _abbreviatedMonthNames = Copy(value, 12);
    }

    /// <summary>Gets the 7 full day names, Sunday first, for <c>dddd</c>. The default is the English names. A value is copied.</summary>
    /// <exception cref="ArgumentNullException">The value or one of its names is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value does not have 7 names.</exception>
    public IReadOnlyList<string> DayNames
    {
        get => _dayNames;
        init => _dayNames = Copy(value, 7);
    }

    /// <summary>Gets the 7 abbreviated day names, Sunday first, for <c>ddd</c>. The default is <c>Sun</c> to <c>Sat</c>. A value is copied.</summary>
    /// <exception cref="ArgumentNullException">The value or one of its names is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value does not have 7 names.</exception>
    public IReadOnlyList<string> AbbreviatedDayNames
    {
        get => _abbreviatedDayNames;
        init => _abbreviatedDayNames = Copy(value, 7);
    }

    /// <summary>Gets the designator of the hours before noon, shown for <c>AM/PM</c>. The default is <c>AM</c>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string AMDesignator
    {
        get => _amDesignator;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _amDesignator = value;
        }
    }

    /// <summary>Gets the designator of the hours from noon, shown for <c>AM/PM</c>. The default is <c>PM</c>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string PMDesignator
    {
        get => _pmDesignator;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _pmDesignator = value;
        }
    }

    /// <summary>Gets the currency symbol that <c>$</c> stands for in the built-in codes 5 to 8, 42 and 44 when <see cref="BuiltInCodes"/> does not define them. The default is <c>$</c>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string CurrencySymbol
    {
        get => _currencySymbol;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _currencySymbol = value;
            _builtInCodes = null;
        }
    }

    /// <summary>Gets the format code of the built-in ID 14, and the date part of ID 22: the short date as format tokens. The default is <c>m/d/yyyy</c>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string ShortDatePattern
    {
        get => _shortDatePattern;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _shortDatePattern = value;
            _builtInCodes = null;
        }
    }

    /// <summary>Gets the format code that the system tags <c>[$-F800]</c> and <c>[$-x-sysdate]</c> expand to (section 6.13.12). The default is <c>dddd, mmmm d, yyyy</c>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string LongDatePattern
    {
        get => _longDatePattern;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _longDatePattern = value;
        }
    }

    /// <summary>Gets the format code that the system tags <c>[$-F400]</c> and <c>[$-x-systime]</c> expand to (section 6.13.12). The default is <c>h:mm:ss AM/PM</c>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public string LongTimePattern
    {
        get => _longTimePattern;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _longTimePattern = value;
        }
    }

    /// <summary>
    /// Gets the codes of the culture-defined built-in IDs: 5 to 8, 14, 22, 27 to 36, 41 to 44 and 50 to 81 (spec 16 section 6.13.11).
    /// The value of a getter holds the codes of IDs 5 to 8, 14, 22 and 41 to 44 that the culture derives from <see cref="CurrencySymbol"/> and
    /// <see cref="ShortDatePattern"/>, and the codes that were set; a code that was set replaces the derived one. The value of an initializer
    /// holds only the codes that replace derived ones or define IDs 27 to 36 and 50 to 81. The getter returns a read-only dictionary in ascending ID order.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value, or one of its codes, is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An ID of the value is not a culture-defined ID.</exception>
    public IReadOnlyDictionary<int, string> BuiltInCodes
    {
        get => _builtInCodes ??= BuildCodes();
        init
        {
            _codeOverrides = CopyCodes(value);
            _builtInCodes = null;
        }
    }

    /// <summary>
    /// Creates a culture from the separators, names, designators, currency and date patterns of a <see cref="CultureInfo"/>. The method is the only
    /// member of the type that reads a <see cref="CultureInfo"/> (FR-CHM-369). It converts .NET date patterns to format tokens (<c>MM</c> to <c>mm</c>,
    /// <c>HH</c> to <c>hh</c>, <c>tt</c> to <c>AM/PM</c>, quoted literals) and derives the codes of IDs 5 to 8 and 41 to 44 from the currency patterns and of IDs 14 and 22 from
    /// the short date pattern. It copies the 12-month names of the culture's calendar and does not read the host culture or time zone.
    /// </summary>
    /// <param name="culture">The culture to read.</param>
    /// <returns>The culture of the output.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="culture"/> is <see langword="null"/>.</exception>
    public static NumberFormatCulture FromCultureInfo(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        NumberFormatInfo numbers = culture.NumberFormat;
        DateTimeFormatInfo dates = culture.DateTimeFormat;
        return FromData(new DotNetCultureData(
            numbers.NumberDecimalSeparator,
            numbers.NumberGroupSeparator,
            FirstTwelve(dates.MonthNames),
            FirstTwelve(dates.AbbreviatedMonthNames),
            dates.DayNames,
            dates.AbbreviatedDayNames,
            dates.AMDesignator,
            dates.PMDesignator,
            numbers.CurrencySymbol,
            numbers.CurrencyPositivePattern,
            numbers.CurrencyNegativePattern,
            dates.ShortDatePattern,
            dates.LongDatePattern,
            dates.LongTimePattern,
            dates.DateSeparator,
            dates.TimeSeparator));
    }

    /// <summary>
    /// Gets the culture table of a language tag: the separators, month and day names, AM and PM designators, currency symbol, short and long date patterns and
    /// culture codes of built-in formats of the language, compiled into the assembly from Unicode CLDR data (spec 16 section 6.13.12, FR-CHM-372). The tables do not
    /// read ICU, NLS or the host culture, so they also work with <c>InvariantGlobalization</c>. The languages are those of the LCID table: en-US, en-GB, de-DE, fr-FR,
    /// es-ES, it-IT, pt-BR, pt-PT, nl-NL, sv-SE, fi-FI, pl-PL, cs-CZ, ru-RU, uk-UA, tr-TR, ja-JP, zh-CN, zh-TW, ko-KR, da-DK and nb-NO. The result is shared and immutable.
    /// </summary>
    /// <param name="languageTag">
    /// A tag of the table, compared without regard to case. A bare language subtag stands for its listed region (<c>de</c> is <c>de-DE</c>, <c>en</c> is <c>en-US</c>,
    /// <c>pt</c> is <c>pt-BR</c>, <c>zh</c> is <c>zh-CN</c>, <c>no</c> is <c>nb-NO</c>), and <c>zh-Hans</c> and <c>zh-Hant</c> stand for <c>zh-CN</c> and <c>zh-TW</c>.
    /// </param>
    /// <returns>The table of the language, or <see cref="Invariant"/> for any other tag.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="languageTag"/> is <see langword="null"/>.</exception>
    public static NumberFormatCulture FromLanguageTag(string languageTag)
    {
        return LocaleTags.FromLanguageTag(languageTag);
    }

    /// <summary>
    /// Gets the culture table of a Windows language code identifier ([MS-LCID]), as <see cref="FromLanguageTag"/> does for a tag (spec 16 section 6.13.12, FR-CHM-372).
    /// The bits above the low 16 select calendars, number systems and sort orders and are ignored.
    /// </summary>
    /// <param name="lcid">The LCID, for example <c>0x0407</c> for de-DE.</param>
    /// <returns>The table of the language, or <see cref="Invariant"/> when the LCID is not in the table.</returns>
    public static NumberFormatCulture FromLcid(int lcid)
    {
        return LocaleTags.FromLcid(lcid);
    }
    /// <summary>Determines whether another culture has the same conventions. Names and codes are compared by value.</summary>
    /// <param name="other">The other culture.</param>
    /// <returns><see langword="true"/> when all members are equal.</returns>
    public bool Equals(NumberFormatCulture? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return string.Equals(_decimalSeparator, other._decimalSeparator, StringComparison.Ordinal)
            && string.Equals(_groupSeparator, other._groupSeparator, StringComparison.Ordinal)
            && string.Equals(_amDesignator, other._amDesignator, StringComparison.Ordinal)
            && string.Equals(_pmDesignator, other._pmDesignator, StringComparison.Ordinal)
            && string.Equals(_currencySymbol, other._currencySymbol, StringComparison.Ordinal)
            && string.Equals(_shortDatePattern, other._shortDatePattern, StringComparison.Ordinal)
            && string.Equals(_longDatePattern, other._longDatePattern, StringComparison.Ordinal)
            && string.Equals(_longTimePattern, other._longTimePattern, StringComparison.Ordinal)
            && ListEquals(_monthNames, other._monthNames)
            && (_genitiveMonthNames is null ? other._genitiveMonthNames is null : other._genitiveMonthNames is not null && ListEquals(_genitiveMonthNames, other._genitiveMonthNames))
            && ListEquals(_abbreviatedMonthNames, other._abbreviatedMonthNames)
            && ListEquals(_dayNames, other._dayNames)
            && ListEquals(_abbreviatedDayNames, other._abbreviatedDayNames)
            && CodesEqual(_codeOverrides, other._codeOverrides);
    }

    /// <summary>Gets a hash code that agrees with <see cref="Equals(NumberFormatCulture?)"/>. It is not stable between processes.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(_decimalSeparator, StringComparer.Ordinal);
        hash.Add(_groupSeparator, StringComparer.Ordinal);
        hash.Add(_amDesignator, StringComparer.Ordinal);
        hash.Add(_pmDesignator, StringComparer.Ordinal);
        hash.Add(_currencySymbol, StringComparer.Ordinal);
        hash.Add(_shortDatePattern, StringComparer.Ordinal);
        hash.Add(_longDatePattern, StringComparer.Ordinal);
        hash.Add(_longTimePattern, StringComparer.Ordinal);
        AddList(ref hash, _monthNames);
        if (_genitiveMonthNames is not null)
        {
            AddList(ref hash, _genitiveMonthNames);
        }
        AddList(ref hash, _abbreviatedMonthNames);
        AddList(ref hash, _dayNames);
        AddList(ref hash, _abbreviatedDayNames);
        foreach (KeyValuePair<int, string> pair in _codeOverrides)
        {
            hash.Add(pair.Key);
            hash.Add(pair.Value, StringComparer.Ordinal);
        }

        return hash.ToHashCode();
    }

    /// <summary>Returns a short description of the separators, the currency symbol and the short date pattern.</summary>
    /// <returns>The description.</returns>
    public override string ToString()
    {
        return "NumberFormatCulture { DecimalSeparator = " + _decimalSeparator + ", GroupSeparator = " + _groupSeparator
            + ", CurrencySymbol = " + _currencySymbol + ", ShortDatePattern = " + _shortDatePattern + " }";
    }

    /// <summary>Gets the code of a culture-defined ID, or <see langword="null"/> when the culture does not define it. The ID must satisfy <see cref="CulturePatternConverter.IsCultureCodeId"/>.</summary>
    internal string? GetCultureCode(int id)
    {
        if (_codeOverrides.TryGetValue(id, out string? code))
        {
            return code;
        }

        if (id == 14)
        {
            return _shortDatePattern;
        }

        if (id == 22)
        {
            return _shortDatePattern + " h:mm";
        }

        return CulturePatternConverter.IsCurrencyId(id) ? CulturePatternConverter.DefaultCurrencyCode(id, _currencySymbol) : null;
    }

    /// <summary>Gets the section that the system date tags <c>[$-F800]</c> and <c>[$-x-sysdate]</c> stand for: the first section of <see cref="LongDatePattern"/> (a pattern that is not a plain date and time section gives the default long date).</summary>
    internal NumberFormatSection GetLongDateSection()
    {
        return _longDateSection ?? Interlocked.CompareExchange(ref _longDateSection, ParseSystemSection(_longDatePattern, "dddd, mmmm d, yyyy"), null) ?? _longDateSection!;
    }

    /// <summary>Gets the section that the system time tags <c>[$-F400]</c> and <c>[$-x-systime]</c> stand for: the first section of <see cref="LongTimePattern"/> (a pattern that is not a plain date and time section gives the default long time).</summary>
    internal NumberFormatSection GetLongTimeSection()
    {
        return _longTimeSection ?? Interlocked.CompareExchange(ref _longTimeSection, ParseSystemSection(_longTimePattern, "h:mm:ss AM/PM"), null) ?? _longTimeSection!;
    }
    /// <summary>Creates a culture from the plain data of a .NET culture. It is <see cref="FromCultureInfo"/> without the read of a <see cref="CultureInfo"/>.</summary>
    internal static NumberFormatCulture FromData(DotNetCultureData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        var overrides = new Dictionary<int, string>();
        for (int id = 5; id <= 44; id++)
        {
            if (!CulturePatternConverter.IsCurrencyId(id))
            {
                continue;
            }

            string code = CulturePatternConverter.CurrencyCode(id, data.CurrencySymbol, data.CurrencyPositivePattern, data.CurrencyNegativePattern);
            if (!string.Equals(code, CulturePatternConverter.DefaultCurrencyCode(id, data.CurrencySymbol), StringComparison.Ordinal))
            {
                overrides.Add(id, code);
            }
        }

        return new NumberFormatCulture
        {
            DecimalSeparator = data.DecimalSeparator,
            GroupSeparator = data.GroupSeparator,
            MonthNames = FirstTwelve(data.MonthNames),
            AbbreviatedMonthNames = FirstTwelve(data.AbbreviatedMonthNames),
            DayNames = data.DayNames,
            AbbreviatedDayNames = data.AbbreviatedDayNames,
            AMDesignator = data.AMDesignator,
            PMDesignator = data.PMDesignator,
            CurrencySymbol = data.CurrencySymbol,
            ShortDatePattern = CulturePatternConverter.ConvertDatePattern(data.ShortDatePattern, data.DateSeparator, data.TimeSeparator),
            LongDatePattern = CulturePatternConverter.ConvertDatePattern(data.LongDatePattern, data.DateSeparator, data.TimeSeparator),
            LongTimePattern = CulturePatternConverter.ConvertDatePattern(data.LongTimePattern, data.DateSeparator, data.TimeSeparator),
            BuiltInCodes = overrides,
        };
    }

    private static NumberFormatSection ParseSystemSection(string pattern, string fallback)
    {
        var code = NumberFormatCode.Parse(pattern);
        NumberFormatSection section = code.Sections[0];
        if (code.Errors.Count == 0 && section.Kind == NumberFormatSectionKind.DateTime && !DateTimeSectionFormatter.UsesSystemTag(section))
        {
            return section;
        }

        return NumberFormatCode.Parse(fallback).Sections[0];
    }
    private static string[] FirstTwelve(IReadOnlyList<string> names)
    {
        // The 13th entry of a .NET month-name array is empty, and calendars of 13 months are not supported.
        string[] twelve = new string[Math.Min(12, names.Count)];
        for (int i = 0; i < twelve.Length; i++)
        {
            twelve[i] = names[i];
        }

        return twelve;
    }

    private static ReadOnlyCollection<string> Copy(IReadOnlyList<string> names, int count)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (names.Count != count)
        {
            throw new ArgumentException("The list must have 12 month names or 7 day names.", nameof(names));
        }

        string[] copy = new string[count];
        for (int i = 0; i < count; i++)
        {
            copy[i] = names[i] ?? throw new ArgumentNullException(nameof(names), "A name must not be null.");
        }

        return Array.AsReadOnly(copy);
    }

    private static ReadOnlyDictionary<int, string> CopyCodes(IReadOnlyDictionary<int, string> codes)
    {
        ArgumentNullException.ThrowIfNull(codes);
        var sorted = new SortedDictionary<int, string>();
        foreach (KeyValuePair<int, string> pair in codes)
        {
            if (!CulturePatternConverter.IsCultureCodeId(pair.Key))
            {
                throw new ArgumentException("The ID " + pair.Key.ToString(CultureInfo.InvariantCulture) + " is not a culture-defined built-in ID (5 to 8, 14, 22, 27 to 36, 41 to 44, 50 to 81).", nameof(codes));
            }

            sorted.Add(pair.Key, pair.Value ?? throw new ArgumentNullException(nameof(codes), "A code must not be null."));
        }

        return new ReadOnlyDictionary<int, string>(new Dictionary<int, string>(sorted));
    }

    private static bool ListEquals(IReadOnlyList<string> left, IReadOnlyList<string> right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left.Count != right.Count)
        {
            return false;
        }

        for (int i = 0; i < left.Count; i++)
        {
            if (!string.Equals(left[i], right[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool CodesEqual(ReadOnlyDictionary<int, string> left, ReadOnlyDictionary<int, string> right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left.Count != right.Count)
        {
            return false;
        }

        foreach (KeyValuePair<int, string> pair in left)
        {
            if (!right.TryGetValue(pair.Key, out string? other) || !string.Equals(pair.Value, other, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static void AddList(ref HashCode hash, IReadOnlyList<string> names)
    {
        foreach (string name in names)
        {
            hash.Add(name, StringComparer.Ordinal);
        }
    }

    private ReadOnlyDictionary<int, string> BuildCodes()
    {
        var merged = new Dictionary<int, string>();
        for (int id = 5; id <= 81; id++)
        {
            if (CulturePatternConverter.IsCultureCodeId(id) && GetCultureCode(id) is { } code)
            {
                merged.Add(id, code);
            }
        }

        return new ReadOnlyDictionary<int, string>(merged);
    }
}

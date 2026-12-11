// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Threading;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// The culture tables of spec 16 section 6.13.12 and FR-CHM-372: one <see cref="NumberFormatCulture"/> for each language of the LCID table,
/// built from the rows of <c>CultureTables.Data.cs</c> (compiled from Unicode CLDR by <c>tools/CldrGen</c>). The tables are embedded data:
/// nothing here reads a <see cref="CultureInfo"/>, ICU, NLS or the host culture, so an application that runs with
/// <c>InvariantGlobalization</c> formats the names of every listed language correctly. A culture is built on first use and then shared;
/// the instances are immutable.
/// </summary>
internal static partial class CultureTables
{
    // A row has this many fields (see the layout comment in CultureTables.Data.cs).
    private const int FieldCount = 2 + 2 + 12 + 12 + 7 + 7 + 2 + 1 + 1 + 2 + 3;

    private static NumberFormatCulture?[]? s_cultures;
    private static RowKey[]? s_keys;

    /// <summary>Gets the number of languages in the table.</summary>
    public static int Count => s_rows.Length;

    /// <summary>Gets the language tag of a row, for example <c>de-DE</c>.</summary>
    /// <param name="index">The row, from 0 to <see cref="Count"/> - 1.</param>
    /// <returns>The tag.</returns>
    public static string GetTag(int index)
    {
        return Keys()[index].Tag;
    }

    /// <summary>Gets the LCID of a row, for example <c>0x0407</c>.</summary>
    /// <param name="index">The row.</param>
    /// <returns>The LCID.</returns>
    public static int GetLcid(int index)
    {
        return Keys()[index].Lcid;
    }

    /// <summary>Finds the row of a language tag.</summary>
    /// <param name="tag">The full tag, such as <c>de-DE</c>; the case is ignored.</param>
    /// <returns>The row, or -1 when the table does not list the tag.</returns>
    public static int IndexOfTag(ReadOnlySpan<char> tag)
    {
        RowKey[] keys = Keys();
        for (int i = 0; i < keys.Length; i++)
        {
            if (tag.Equals(keys[i].Tag, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Finds the row of an LCID. The bits above the low 16 select calendars, number systems and sort orders ([MS-LCID]) and are ignored.</summary>
    /// <param name="lcid">The LCID.</param>
    /// <returns>The row, or -1 when the table does not list the LCID.</returns>
    public static int IndexOfLcid(int lcid)
    {
        int language = lcid & 0xFFFF;
        RowKey[] keys = Keys();
        for (int i = 0; i < keys.Length; i++)
        {
            if (keys[i].Lcid == language)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Gets the culture of a row, built on first use.</summary>
    /// <param name="index">The row.</param>
    /// <returns>The shared culture.</returns>
    public static NumberFormatCulture Get(int index)
    {
        NumberFormatCulture?[] cultures = s_cultures ?? Interlocked.CompareExchange(ref s_cultures, new NumberFormatCulture?[s_rows.Length], null) ?? s_cultures!;
        NumberFormatCulture? culture = Volatile.Read(ref cultures[index]);
        if (culture is not null)
        {
            return culture;
        }

        NumberFormatCulture built = Build(s_rows[index]);
        return Interlocked.CompareExchange(ref cultures[index], built, null) ?? built;
    }

    private static RowKey[] Keys()
    {
        RowKey[]? keys = Volatile.Read(ref s_keys);
        if (keys is not null)
        {
            return keys;
        }

        keys = new RowKey[s_rows.Length];
        for (int i = 0; i < keys.Length; i++)
        {
            ReadOnlySpan<char> row = s_rows[i];
            int first = row.IndexOf('|');
            ReadOnlySpan<char> afterTag = row[(first + 1)..];
            int second = afterTag.IndexOf('|');
            keys[i] = new RowKey(row[..first].ToString(), int.Parse(afterTag[..second], NumberStyles.None, CultureInfo.InvariantCulture));
        }

        Interlocked.CompareExchange(ref s_keys, keys, null);
        return s_keys!;
    }

    private static NumberFormatCulture Build(string row)
    {
        string[] fields = row.Split('|');
        if (fields.Length != FieldCount)
        {
            throw new InvalidOperationException("A row of the culture tables has " + fields.Length.ToString(CultureInfo.InvariantCulture) + " fields; " + FieldCount.ToString(CultureInfo.InvariantCulture) + " are expected.");
        }

        // The patterns of the data are .NET patterns that use the plain slash and colon as their separators.
        var culture = NumberFormatCulture.FromData(new DotNetCultureData(
            DecimalSeparator: fields[2],
            GroupSeparator: fields[3],
            MonthNames: fields[4..16],
            AbbreviatedMonthNames: fields[16..28],
            DayNames: fields[28..35],
            AbbreviatedDayNames: fields[35..42],
            AMDesignator: fields[42],
            PMDesignator: fields[43],
            CurrencySymbol: fields[45],
            CurrencyPositivePattern: int.Parse(fields[46], NumberStyles.None, CultureInfo.InvariantCulture),
            CurrencyNegativePattern: int.Parse(fields[47], NumberStyles.None, CultureInfo.InvariantCulture),
            ShortDatePattern: fields[48],
            LongDatePattern: fields[49],
            LongTimePattern: fields[50],
            DateSeparator: "/",
            TimeSeparator: ":"));

        // The full month names of a date with a numeric day, for the languages whose names change then (field 44).
        return fields[44].Length == 0 ? culture : culture with { GenitiveMonthNames = fields[44].Split(';') };
    }

    private readonly record struct RowKey(string Tag, int Lcid);
}

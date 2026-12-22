#!/usr/bin/env dotnet
// CldrGen: generates the culture tables of the number-format engine (T16.24.08, FR-CHM-372) and the month and day names of date fields
// (T11.07.01, FR-TXT-164).
//
//   dotnet run tools/CldrGen/CldrGen.cs -- verify
//   dotnet run tools/CldrGen/CldrGen.cs -- generate [--check]
//   dotnet run tools/CldrGen/CldrGen.cs -- fetch [--pin] [--refresh]
//   dotnet run tools/CldrGen/CldrGen.cs -- calendar [--check] [--pin]
//
// Reads the pinned Unicode CLDR JSON files under eng/cldr/<version>/ (month and day names, AM/PM designators, short date,
// full date and medium time patterns, number symbols, currency patterns and symbols for the 22 languages of spec 16 section
// 6.13.12) and writes src/PowerSharp/Spreadsheet/NumberFormats/CultureTables.Data.cs. The output depends only on the pinned
// files and on the rules below, so a regeneration is byte-identical.
//
// Rules that map CLDR to the conventions of the number-format engine (the data of CLDR is not changed, only selected):
//   - Month and day names are the stand-alone forms, because the engine has no genitive or essive names: a locale such as
//     ru, pl, cs, uk or fi shows the nominative (January: "январь"), which is what Excel shows for a code with only "mmmm".
//     The full format (genitive) month names of the languages that have them (ru, pl, cs, uk, fi and others) are written as well: a
//     section with a numeric day, such as `d mmmm yyyy`, shows them for `mmmm`, as Windows long dates do. Abbreviations stay stand-alone. AM and PM are the abbreviated format day periods.
//   - ShortDatePattern is the CLDR short date with "yy" widened to "yyyy" (Windows and Excel show four-digit years in
//     the built-in short date). LongDatePattern is the CLDR full date. LongTimePattern is the CLDR medium time. U+202F and
//     U+00A0 in patterns are written as a plain space (Windows patterns use one). Patterns are written in .NET syntax, which
//     NumberFormatCulture.FromData converts to format tokens like it does for a CultureInfo.
//   - The currency is the current currency of the region (supplemental currencyData); its symbol is the locale's symbol.
//     The positive and negative pattern are those of the CLDR "standard" currency format, as .NET CurrencyPositivePattern
//     and CurrencyNegativePattern. The one deviation: en-US keeps the negative pattern "($n)" of Windows and of the built-in
//     formats of spec 16 section 6.13.11 (CLDR writes "-$n"), so that en-US equals Invariant.
//
//   verify    checks the SHA-256 of every pinned file against eng/cldr/versions.json
//   generate  verifies, then writes the C# source (--check writes nothing and exits 1 when the committed file differs)
//   fetch     downloads missing files from https://raw.githubusercontent.com/unicode-org/cldr-json/<version>/ (the official
//             CLDR JSON distribution) and verifies them; --pin records the SHA-256 of files the manifest does not list yet
//   calendar  writes src/PowerSharp/Resources/Fields/CalendarNames.g.cs: the names of the months and days and AM/PM of the 44 languages of
//             spec 11 section 6.4.3. A file that is not under eng/cldr is downloaded into artifacts/cldr (ignored by git, never committed) and
//             must have the SHA-256 that "calendarFiles" of eng/cldr/versions.json pins (--pin records it); --check as for generate
//
// Exit codes: 0 success, 1 check mismatch or verification failure, 2 usage or input error. The tool uses the network only
// for fetch and calendar, only for raw.githubusercontent.com/unicode-org/cldr-json. It is a repository tool, never library code.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages. This repository
// allows no packages beyond the .NET shared framework for tools (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

return CldrGenerator.Run(args, Console.Out, Console.Error);

/// <summary>One language of the table: tag, LCID of [MS-LCID], CLDR locale directory and region of the currency.</summary>
internal sealed record Locale(string Tag, int Lcid, string Dir, string Region);

/// <summary>Reads the pinned CLDR files and writes the C# source.</summary>
internal static class CldrGenerator
{
    private const string Version = "49.0.0";
    private const string OutputPath = "src/PowerSharp/Spreadsheet/NumberFormats/CultureTables.Data.cs";
    private const string DataDirectory = "eng/cldr";
    private const string BaseUrl = "https://raw.githubusercontent.com/unicode-org/cldr-json/" + Version + "/cldr-json/";

    // The table of spec 16 section 6.13.12, in the order of the spec.
    private static readonly Locale[] s_locales =
    [
        new("en-US", 0x0409, "en", "US"),
        new("en-GB", 0x0809, "en-GB", "GB"),
        new("de-DE", 0x0407, "de", "DE"),
        new("fr-FR", 0x040C, "fr", "FR"),
        new("es-ES", 0x0C0A, "es", "ES"),
        new("it-IT", 0x0410, "it", "IT"),
        new("pt-BR", 0x0416, "pt", "BR"),
        new("pt-PT", 0x0816, "pt-PT", "PT"),
        new("nl-NL", 0x0413, "nl", "NL"),
        new("sv-SE", 0x041D, "sv", "SE"),
        new("fi-FI", 0x040B, "fi", "FI"),
        new("pl-PL", 0x0415, "pl", "PL"),
        new("cs-CZ", 0x0405, "cs", "CZ"),
        new("ru-RU", 0x0419, "ru", "RU"),
        new("uk-UA", 0x0422, "uk", "UA"),
        new("tr-TR", 0x041F, "tr", "TR"),
        new("ja-JP", 0x0411, "ja", "JP"),
        new("zh-CN", 0x0804, "zh-Hans", "CN"),
        new("zh-TW", 0x0404, "zh-Hant", "TW"),
        new("ko-KR", 0x0412, "ko", "KR"),
        new("da-DK", 0x0406, "da", "DK"),
        new("nb-NO", 0x0414, "nb", "NO"),
    ];

    private const string CalendarOutputPath = "src/PowerSharp/Resources/Fields/CalendarNames.g.cs";
    private const string CacheDirectory = "artifacts/cldr";

    // The languages of spec 11 section 6.4.3, in its order, with their CLDR locale directories.
    private static readonly (string Tag, string Dir)[] s_calendarLocales =
    [
        ("en-US", "en"), ("en-GB", "en-GB"), ("en-AU", "en-AU"), ("en-CA", "en-CA"), ("de-DE", "de"), ("de-CH", "de-CH"), ("fr-FR", "fr"), ("fr-CA", "fr-CA"),
        ("es-ES", "es"), ("es-MX", "es-MX"), ("it-IT", "it"), ("pt-BR", "pt"), ("pt-PT", "pt-PT"), ("nl-NL", "nl"), ("sv-SE", "sv"), ("da-DK", "da"),
        ("nb-NO", "nb"), ("fi-FI", "fi"), ("pl-PL", "pl"), ("cs-CZ", "cs"), ("sk-SK", "sk"), ("hu-HU", "hu"), ("ro-RO", "ro"), ("bg-BG", "bg"),
        ("el-GR", "el"), ("tr-TR", "tr"), ("ru-RU", "ru"), ("uk-UA", "uk"), ("he-IL", "he"), ("ar-SA", "ar-SA"), ("hi-IN", "hi"), ("th-TH", "th"),
        ("vi-VN", "vi"), ("id-ID", "id"), ("ja-JP", "ja"), ("zh-CN", "zh-Hans"), ("zh-TW", "zh-Hant"), ("ko-KR", "ko"), ("hr-HR", "hr"), ("sl-SI", "sl"),
        ("et-EE", "et"), ("lv-LV", "lv"), ("lt-LT", "lt"), ("ca-ES", "ca"),
    ];

    private static readonly string[] s_positivePatterns = ["$n", "n$", "$ n", "n $"];

    private static readonly string[] s_negativePatterns =
    [
        "($n)", "-$n", "$-n", "$n-", "(n$)", "-n$", "n-$", "n$-", "-n $", "-$ n", "n $-", "$ n-", "$ -n", "n- $", "($ n)", "(n $)",
    ];

    private static readonly string[] s_dayKeys = ["sun", "mon", "tue", "wed", "thu", "fri", "sat"];

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        if (args.Length == 0)
        {
            error.WriteLine("Usage: CldrGen verify | generate [--check] | fetch [--pin] [--refresh] | calendar [--check] [--pin] [--root <dir>]");
            return 2;
        }

        string command = args[0];
        bool check = false;
        bool pin = false;
        bool refresh = false;
        string? root = null;
        for (int i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--check":
                    check = true;
                    break;
                case "--pin":
                    pin = true;
                    break;
                case "--refresh":
                    refresh = true;
                    break;
                case "--root" when i + 1 < args.Length:
                    root = args[++i];
                    break;
                default:
                    error.WriteLine($"Unknown or incomplete argument: {args[i]}");
                    return 2;
            }
        }

        root ??= FindRoot(Directory.GetCurrentDirectory());
        if (root is null)
        {
            error.WriteLine("Cannot find the repository root (a directory that holds PowerSharp.slnx); pass --root.");
            return 2;
        }

        try
        {
            switch (command)
            {
                case "fetch":
                    return Fetch(root, pin, refresh, output, error);
                case "verify":
                    return Verify(root, output, error);
                case "generate":
                    return Generate(root, check, output, error);
                case "calendar":
                    return Calendar(root, check, pin, output, error);
                default:
                    error.WriteLine($"Unknown command: {command}");
                    return 2;
            }
        }
        catch (Exception e) when (e is IOException or InvalidDataException or JsonException or HttpRequestException or KeyNotFoundException or InvalidOperationException)
        {
            error.WriteLine(e.Message);
            return 2;
        }
    }

    private static IEnumerable<string> RequiredFiles()
    {
        yield return "LICENSE";
        yield return "currencyData.json";
        foreach (Locale locale in s_locales.DistinctBy(l => l.Dir))
        {
            yield return locale.Dir + "/ca-gregorian.json";
            yield return locale.Dir + "/numbers.json";
            yield return locale.Dir + "/currencies.json";
        }
    }

    private static string SourceUrl(string name)
    {
        if (name == "LICENSE")
        {
            return BaseUrl + "cldr-core/LICENSE";
        }

        if (name == "currencyData.json")
        {
            return BaseUrl + "cldr-core/supplemental/currencyData.json";
        }

        int slash = name.IndexOf('/', StringComparison.Ordinal);
        string dir = name[..slash];
        string file = name[(slash + 1)..];
        string package = file == "ca-gregorian.json" ? "cldr-dates-full" : "cldr-numbers-full";
        return BaseUrl + package + "/main/" + dir + "/" + file;
    }

    private static string Sha256(string path)
    {
        return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
    }

    private static string ManifestPath(string root)
    {
        return Path.Combine(root, DataDirectory, "versions.json");
    }

    private static SortedDictionary<string, string> ReadManifest(string root, string section = "files")
    {
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        string path = ManifestPath(root);
        if (!File.Exists(path))
        {
            return files;
        }

        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (!document.RootElement.TryGetProperty(section, out JsonElement list))
        {
            return files;
        }

        foreach (JsonElement file in list.EnumerateArray())
        {
            files.Add(file.GetProperty("name").GetString()!, file.GetProperty("sha256").GetString()!);
        }

        return files;
    }

    private static void WriteManifest(string root, SortedDictionary<string, string> files, SortedDictionary<string, string> calendarFiles)
    {
        var builder = new StringBuilder();
        builder.Append("{\n  \"schemaVersion\": 1,\n  \"version\": \"").Append(Version).Append("\",\n");
        builder.Append("  \"source\": \"https://github.com/unicode-org/cldr-json/tree/").Append(Version).Append("\",\n");
        builder.Append("  \"license\": \"Unicode-3.0\",\n");
        AppendFiles(builder, "files", files);
        builder.Append(",\n");
        AppendFiles(builder, "calendarFiles", calendarFiles);
        builder.Append("\n}\n");
        File.WriteAllText(ManifestPath(root), builder.ToString(), new UTF8Encoding(false));
    }

    private static void AppendFiles(StringBuilder builder, string section, SortedDictionary<string, string> files)
    {
        builder.Append("  \"").Append(section).Append("\": [\n");
        int index = 0;
        foreach ((string name, string hash) in files)
        {
            builder.Append("    { \"name\": \"").Append(name).Append("\", \"url\": \"").Append(SourceUrl(name)).Append("\", \"sha256\": \"").Append(hash).Append("\" }");
            builder.Append(++index < files.Count ? ",\n" : "\n");
        }

        builder.Append("  ]");
    }

    private static int Calendar(string root, bool check, bool pin, TextWriter output, TextWriter error)
    {
        SortedDictionary<string, string> committed = ReadManifest(root);
        SortedDictionary<string, string> cached = ReadManifest(root, "calendarFiles");
        using var client = new HttpClient();
        var paths = new Dictionary<string, string>(StringComparer.Ordinal);
        bool changed = false;
        foreach ((_, string dir) in s_calendarLocales)
        {
            string name = dir + "/ca-gregorian.json";
            string? pinned = committed.GetValueOrDefault(name) ?? cached.GetValueOrDefault(name);
            string path = File.Exists(FilePath(root, name)) ? FilePath(root, name) : Path.Combine(root, CacheDirectory, Version, name);
            byte[] bytes = File.Exists(path) ? File.ReadAllBytes(path) : client.GetByteArrayAsync(SourceUrl(name)).GetAwaiter().GetResult();
            string hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            if (pinned is null && pin)
            {
                cached[name] = hash;
                changed = true;
            }
            else if (hash != pinned)
            {
                error.WriteLine(pinned is null ? $"{name}: not pinned in eng/cldr/versions.json." : $"{name}: SHA-256 differs from the manifest.");
                return 1;
            }

            if (!File.Exists(path))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, bytes);
            }

            paths[dir] = path;
        }

        if (changed)
        {
            WriteManifest(root, committed, cached);
        }

        return WriteOrCheck(root, CalendarOutputPath, EmitCalendar(paths), check, $"calendar: {s_calendarLocales.Length} languages", output, error);
    }

    private static string EmitCalendar(Dictionary<string, string> paths)
    {
        var builder = new StringBuilder();
        builder.Append("// <auto-generated>\n");
        builder.Append("// Generated by tools/CldrGen/CldrGen.cs from the Unicode CLDR ").Append(Version).Append(" JSON files pinned in eng/cldr/versions.json. Do not edit.\n");
        builder.Append("// Source: https://github.com/unicode-org/cldr-json/tree/").Append(Version).Append(" (cldr-dates-full).\n");
        builder.Append("// Copyright © 2001–2026 Unicode, Inc. Unicode Data Files and Software: Unicode License v3 (SPDX Unicode-3.0), see THIRD-PARTY-NOTICES.md.\n");
        builder.Append("// </auto-generated>\n\n");
        builder.Append("using System.Collections.Generic;\n\n");
        builder.Append("namespace PowerSharp.RichText;\n\n");
        builder.Append("/// <summary>The names of one language in the Gregorian calendar. Month names start with January and day names with Sunday.</summary>\n");
        builder.Append("/// <param name=\"Tag\">The BCP 47 tag.</param>\n");
        builder.Append("/// <param name=\"Months\">The wide month names as used in a date with a day.</param>\n");
        builder.Append("/// <param name=\"AbbreviatedMonths\">The abbreviated month names as used in a date with a day.</param>\n");
        builder.Append("/// <param name=\"StandAloneMonths\">The wide month names used on their own.</param>\n");
        builder.Append("/// <param name=\"AbbreviatedStandAloneMonths\">The abbreviated month names used on their own.</param>\n");
        builder.Append("/// <param name=\"Days\">The wide day names.</param>\n");
        builder.Append("/// <param name=\"AbbreviatedDays\">The abbreviated day names.</param>\n");
        builder.Append("/// <param name=\"Am\">The designator of the hours before noon.</param>\n");
        builder.Append("/// <param name=\"Pm\">The designator of the hours after noon.</param>\n");
        builder.Append("internal sealed record CalendarNameSet(\n");
        builder.Append("    string Tag,\n    IReadOnlyList<string> Months,\n    IReadOnlyList<string> AbbreviatedMonths,\n    IReadOnlyList<string> StandAloneMonths,\n");
        builder.Append("    IReadOnlyList<string> AbbreviatedStandAloneMonths,\n    IReadOnlyList<string> Days,\n    IReadOnlyList<string> AbbreviatedDays,\n    string Am,\n    string Pm);\n\n");
        builder.Append("/// <summary>The month and day names of the languages of spec 11 section 6.4.3, compiled from Unicode CLDR ").Append(Version).Append(".</summary>\n");
        builder.Append("internal static class CalendarNames\n{\n");
        builder.Append("    /// <summary>The version of the Unicode CLDR data.</summary>\n");
        builder.Append("    internal const string CldrVersion = \"").Append(Version).Append("\";\n\n");
        builder.Append("    /// <summary>Gets the names by language, in the order of the spec.</summary>\n");
        builder.Append("    internal static IReadOnlyList<CalendarNameSet> All { get; } =\n    [\n");
        foreach ((string tag, string dir) in s_calendarLocales)
        {
            using var dates = JsonDocument.Parse(File.ReadAllText(paths[dir]));
            JsonElement gregorian = dates.RootElement.GetProperty("main").GetProperty(dir).GetProperty("dates").GetProperty("calendars").GetProperty("gregorian");
            JsonElement months = gregorian.GetProperty("months");
            JsonElement days = gregorian.GetProperty("days").GetProperty("format");
            JsonElement periods = gregorian.GetProperty("dayPeriods").GetProperty("format").GetProperty("abbreviated");
            builder.Append("        new(\n            \"").Append(tag).Append("\",\n");
            AppendNames(builder, Months(months.GetProperty("format").GetProperty("wide")));
            AppendNames(builder, Months(months.GetProperty("format").GetProperty("abbreviated")));
            AppendNames(builder, Months(months.GetProperty("stand-alone").GetProperty("wide")));
            AppendNames(builder, Months(months.GetProperty("stand-alone").GetProperty("abbreviated")));
            AppendNames(builder, s_dayKeys.Select(k => days.GetProperty("wide").GetProperty(k).GetString()!));
            AppendNames(builder, s_dayKeys.Select(k => days.GetProperty("abbreviated").GetProperty(k).GetString()!));
            builder.Append("            \"").Append(Escape(periods.GetProperty("am").GetString()!)).Append("\",\n");
            builder.Append("            \"").Append(Escape(periods.GetProperty("pm").GetString()!)).Append("\"),\n");
        }

        builder.Append("    ];\n}\n");
        return builder.ToString();
    }

    private static void AppendNames(StringBuilder builder, IEnumerable<string> names)
    {
        builder.Append("            [").AppendJoin(", ", names.Select(n => "\"" + Escape(n) + "\"")).Append("],\n");
    }

    private static string FilePath(string root, string name)
    {
        return Path.Combine(root, DataDirectory, Version, name);
    }

    private static int Fetch(string root, bool pin, bool refresh, TextWriter output, TextWriter error)
    {
        SortedDictionary<string, string> manifest = ReadManifest(root);
        using var client = new HttpClient();
        int downloaded = 0;
        bool changed = false;
        foreach (string name in RequiredFiles())
        {
            string path = FilePath(root, name);
            manifest.TryGetValue(name, out string? pinned);
            if (File.Exists(path) && !refresh && (pinned is null || Sha256(path) == pinned))
            {
                if (pinned is null && pin)
                {
                    manifest[name] = Sha256(path);
                    changed = true;
                }

                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            byte[] bytes = client.GetByteArrayAsync(SourceUrl(name)).GetAwaiter().GetResult();
            string hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            if (pinned is not null && hash != pinned)
            {
                error.WriteLine($"{name}: the download has SHA-256 {hash}, the manifest pins {pinned}; the file is not written.");
                return 1;
            }

            File.WriteAllBytes(path, bytes);
            downloaded++;
            if (pinned is null && pin)
            {
                manifest[name] = hash;
                changed = true;
            }
        }

        if (changed)
        {
            WriteManifest(root, manifest, ReadManifest(root, "calendarFiles"));
        }

        output.WriteLine($"fetch: {downloaded} files downloaded, {manifest.Count} pinned.");
        return 0;
    }

    private static int Verify(string root, TextWriter output, TextWriter error)
    {
        SortedDictionary<string, string> manifest = ReadManifest(root);
        int failures = 0;
        foreach (string name in RequiredFiles())
        {
            string path = FilePath(root, name);
            if (!manifest.TryGetValue(name, out string? pinned))
            {
                error.WriteLine($"{name}: not pinned in eng/cldr/versions.json.");
                failures++;
            }
            else if (!File.Exists(path))
            {
                error.WriteLine($"{name}: missing; run fetch.");
                failures++;
            }
            else if (Sha256(path) != pinned)
            {
                error.WriteLine($"{name}: SHA-256 differs from the manifest.");
                failures++;
            }
        }

        if (failures == 0)
        {
            output.WriteLine($"verify: {manifest.Count} files match the manifest.");
        }

        return failures == 0 ? 0 : 1;
    }

    private static int Generate(string root, bool check, TextWriter output, TextWriter error)
    {
        if (Verify(root, TextWriter.Null, error) != 0)
        {
            return 1;
        }

        return WriteOrCheck(root, OutputPath, Emit(root), check, $"generate: {s_locales.Length} languages", output, error);
    }

    private static int WriteOrCheck(string root, string relative, string source, bool check, string summary, TextWriter output, TextWriter error)
    {
        string path = Path.Combine(root, relative);
        if (check)
        {
            if (!File.Exists(path) || File.ReadAllText(path) != source)
            {
                error.WriteLine($"{relative} differs from a regeneration.");
                return 1;
            }

            output.WriteLine($"{summary}; the committed file matches.");
            return 0;
        }

        if (!File.Exists(path) || File.ReadAllText(path) != source)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, source, new UTF8Encoding(false));
        }

        output.WriteLine($"{summary}, {source.Length} characters.");
        return 0;
    }

    private static string Emit(string root)
    {
        using var currencyData = JsonDocument.Parse(File.ReadAllText(FilePath(root, "currencyData.json")));
        var builder = new StringBuilder();
        builder.Append("// <auto-generated>\n");
        builder.Append("// Generated by tools/CldrGen/CldrGen.cs from the Unicode CLDR ").Append(Version).Append(" JSON files pinned in eng/cldr/versions.json. Do not edit.\n");
        builder.Append("// Source: https://github.com/unicode-org/cldr-json/tree/").Append(Version).Append(" (cldr-dates-full, cldr-numbers-full, cldr-core).\n");
        builder.Append("// Copyright © 2001–2026 Unicode, Inc. Unicode Data Files and Software: Unicode License v3 (SPDX Unicode-3.0), see THIRD-PARTY-NOTICES.md.\n");
        builder.Append("// </auto-generated>\n\n");
        builder.Append("namespace PowerSharp.Spreadsheet;\n\n");
        builder.Append("/// <summary>The data of the culture tables: one row per language of spec 16 section 6.13.12, compiled from Unicode CLDR ").Append(Version).Append(".</summary>\n");
        builder.Append("internal static partial class CultureTables\n{\n");
        builder.Append("    /// <summary>The version of the Unicode CLDR data that the rows are compiled from.</summary>\n");
        builder.Append("    internal const string CldrVersion = \"").Append(Version).Append("\";\n\n");
        builder.Append("    // Fields of a row, separated by '|': tag, LCID (decimal), decimal separator, group separator, 12 month names, 12 abbreviated month names,\n");
        builder.Append("    // 7 day names and 7 abbreviated day names (Sunday first), AM and PM designators, the 12 genitive (format) month names\n");
        builder.Append("    // (\u0027;\u0027 between the names, an empty field when they equal the stand-alone names), currency symbol,\n");
        builder.Append("    // .NET CurrencyPositivePattern and CurrencyNegativePattern, and the .NET short date, long date and long time patterns.\n");
        builder.Append("    private static readonly string[] s_rows =\n    [\n");
        foreach (Locale locale in s_locales.OrderBy(l => l.Tag, StringComparer.Ordinal))
        {
            builder.Append("        \"").Append(Escape(Row(root, locale, currencyData.RootElement))).Append("\",\n");
        }

        builder.Append("    ];\n}\n");
        return builder.ToString();
    }

    private static string Row(string root, Locale locale, JsonElement currencyData)
    {
        using var dates = JsonDocument.Parse(File.ReadAllText(FilePath(root, locale.Dir + "/ca-gregorian.json")));
        using var numbers = JsonDocument.Parse(File.ReadAllText(FilePath(root, locale.Dir + "/numbers.json")));
        using var currencies = JsonDocument.Parse(File.ReadAllText(FilePath(root, locale.Dir + "/currencies.json")));

        JsonElement gregorian = dates.RootElement.GetProperty("main").GetProperty(locale.Dir).GetProperty("dates").GetProperty("calendars").GetProperty("gregorian");
        JsonElement numberRoot = numbers.RootElement.GetProperty("main").GetProperty(locale.Dir).GetProperty("numbers");
        if (numberRoot.GetProperty("defaultNumberingSystem").GetString() != "latn")
        {
            throw new InvalidDataException($"{locale.Tag}: the default numbering system is not latn.");
        }

        var fields = new List<string> { locale.Tag, locale.Lcid.ToString(CultureInfo.InvariantCulture) };
        JsonElement symbols = numberRoot.GetProperty("symbols-numberSystem-latn");
        fields.Add(symbols.GetProperty("decimal").GetString()!);
        fields.Add(symbols.GetProperty("group").GetString()!);

        JsonElement standAloneMonths = gregorian.GetProperty("months").GetProperty("stand-alone");
        JsonElement formatMonths = gregorian.GetProperty("months").GetProperty("format");
        fields.AddRange(Months(standAloneMonths.GetProperty("wide")));
        fields.AddRange(Months(standAloneMonths.GetProperty("abbreviated")));
        JsonElement days = gregorian.GetProperty("days").GetProperty("stand-alone");
        fields.AddRange(s_dayKeys.Select(k => days.GetProperty("wide").GetProperty(k).GetString()!));
        fields.AddRange(s_dayKeys.Select(k => days.GetProperty("abbreviated").GetProperty(k).GetString()!));
        JsonElement periods = gregorian.GetProperty("dayPeriods").GetProperty("format").GetProperty("abbreviated");
        fields.Add(periods.GetProperty("am").GetString()!);
        fields.Add(periods.GetProperty("pm").GetString()!);
        fields.Add(Genitive(Months(standAloneMonths.GetProperty("wide")), Months(formatMonths.GetProperty("wide")), locale));

        string code = CurrentCurrency(currencyData, locale.Region);
        string symbol = currencies.RootElement.GetProperty("main").GetProperty(locale.Dir).GetProperty("numbers").GetProperty("currencies").GetProperty(code).GetProperty("symbol").GetString()!;
        fields.Add(symbol);
        (int positive, int negative) = CurrencyPatterns(locale, numberRoot.GetProperty("currencyFormats-numberSystem-latn").GetProperty("standard").GetString()!);
        fields.Add(positive.ToString(CultureInfo.InvariantCulture));
        fields.Add(negative.ToString(CultureInfo.InvariantCulture));

        JsonElement dateFormats = gregorian.GetProperty("dateFormats");
        fields.Add(ToDotNetPattern(WidenYear(dateFormats.GetProperty("short").GetString()!)));
        fields.Add(ToDotNetPattern(dateFormats.GetProperty("full").GetString()!));
        fields.Add(ToDotNetPattern(gregorian.GetProperty("timeFormats").GetProperty("medium").GetString()!));

        foreach (string field in fields)
        {
            if (field.Contains('|', StringComparison.Ordinal))
            {
                throw new InvalidDataException($"{locale.Tag}: the field '{field}' contains the separator.");
            }
        }

        return string.Join('|', fields);
    }

    /// <summary>The format (genitive) month names as one field, ';' between the names, or an empty field when they equal the stand-alone names.</summary>
    private static string Genitive(IEnumerable<string> standAlone, IEnumerable<string> format, Locale locale)
    {
        string[] formatNames = format.ToArray();
        if (standAlone.SequenceEqual(formatNames, StringComparer.Ordinal))
        {
            return string.Empty;
        }

        if (formatNames.Any(n => n.Contains(';', StringComparison.Ordinal)))
        {
            throw new InvalidDataException($"{locale.Tag}: a month name contains the separator.");
        }

        return string.Join(';', formatNames);
    }

    private static IEnumerable<string> Months(JsonElement names)
    {
        for (int month = 1; month <= 12; month++)
        {
            yield return names.GetProperty(month.ToString(CultureInfo.InvariantCulture)).GetString()!;
        }
    }

    /// <summary>The current currency of a region: the first entry of supplemental currencyData without an end date.</summary>
    private static string CurrentCurrency(JsonElement currencyData, string region)
    {
        JsonElement list = currencyData.GetProperty("supplemental").GetProperty("currencyData").GetProperty("region").GetProperty(region);
        foreach (JsonElement entry in list.EnumerateArray())
        {
            foreach (JsonProperty currency in entry.EnumerateObject())
            {
                if (!currency.Value.TryGetProperty("_to", out _) && !currency.Value.TryGetProperty("_tender", out _))
                {
                    return currency.Name;
                }
            }
        }

        throw new InvalidDataException($"{region}: no current currency.");
    }

    private static (int Positive, int Negative) CurrencyPatterns(Locale locale, string standard)
    {
        string[] parts = Normalize(standard).Split(';');
        string positive = Skeleton(parts[0]);
        string negative = parts.Length > 1 ? Skeleton(parts[1]) : "-" + positive;
        int positiveIndex = Array.IndexOf(s_positivePatterns, positive);
        int negativeIndex = Array.IndexOf(s_negativePatterns, negative);
        if (positiveIndex < 0 || negativeIndex < 0)
        {
            throw new InvalidDataException($"{locale.Tag}: the currency pattern '{standard}' has no .NET equivalent ({positive}; {negative}).");
        }

        if (locale.Tag == "en-US")
        {
            negativeIndex = 0;
        }

        return (positiveIndex, negativeIndex);
    }

    /// <summary>Reduces a CLDR currency pattern to the notation of .NET: the number is n and the symbol is $.</summary>
    private static string Skeleton(string pattern)
    {
        var builder = new StringBuilder();
        bool inNumber = false;
        foreach (char c in pattern)
        {
            if (c is '#' or ',' or '0' or '.')
            {
                if (!inNumber)
                {
                    builder.Append('n');
                }

                inNumber = true;
                continue;
            }

            inNumber = false;
            builder.Append(c == '\u00A4' ? '$' : c);
        }

        return builder.ToString();
    }

    private static string Normalize(string pattern)
    {
        return pattern.Replace('\u00A0', ' ').Replace('\u202F', ' ');
    }

    /// <summary>The short date as a Windows-style pattern with a four-digit year: "yy" outside quotes becomes "yyyy".</summary>
    private static string WidenYear(string pattern)
    {
        var builder = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < pattern.Length; i++)
        {
            char c = pattern[i];
            if (c == '\'')
            {
                quoted = !quoted;
            }

            if (!quoted && c == 'y' && i + 1 < pattern.Length && pattern[i + 1] == 'y' && (i + 2 >= pattern.Length || pattern[i + 2] != 'y') && (i == 0 || pattern[i - 1] != 'y'))
            {
                builder.Append("yyyy");
                i++;
                continue;
            }

            builder.Append(c);
        }

        return builder.ToString();
    }

    /// <summary>Converts a CLDR date or time pattern (LDML) to a .NET pattern, which NumberFormatCulture.FromData converts to format tokens.</summary>
    private static string ToDotNetPattern(string cldr)
    {
        string pattern = Normalize(cldr);
        var output = new StringBuilder();
        var literal = new StringBuilder();
        int i = 0;
        while (i < pattern.Length)
        {
            char c = pattern[i];
            if (c == '\'')
            {
                if (i + 1 < pattern.Length && pattern[i + 1] == '\'')
                {
                    literal.Append('\'');
                    i += 2;
                    continue;
                }

                int end = i + 1;
                while (end < pattern.Length)
                {
                    if (pattern[end] == '\'')
                    {
                        if (end + 1 < pattern.Length && pattern[end + 1] == '\'')
                        {
                            literal.Append('\'');
                            end += 2;
                            continue;
                        }

                        break;
                    }

                    literal.Append(pattern[end]);
                    end++;
                }

                i = end + 1;
                continue;
            }

            if (!char.IsAsciiLetter(c))
            {
                literal.Append(c);
                i++;
                continue;
            }

            int run = 1;
            while (i + run < pattern.Length && pattern[i + run] == c)
            {
                run++;
            }

            FlushLiteral(output, literal);
            switch (c)
            {
                case 'y':
                    output.Append(run == 2 ? "yy" : "yyyy");
                    break;
                case 'M':
                case 'L':
                    output.Append('M', Math.Min(run, 4));
                    break;
                case 'd':
                    output.Append('d', Math.Min(run, 2));
                    break;
                case 'E':
                case 'c':
                case 'e':
                    output.Append('d', run >= 4 ? 4 : 3);
                    break;
                case 'a':
                case 'B':
                    output.Append("tt");
                    break;
                case 'H':
                case 'h':
                case 'm':
                case 's':
                    output.Append(c, Math.Min(run, 2));
                    break;
                default:
                    throw new InvalidDataException($"The pattern '{cldr}' has the unsupported field '{c}'.");
            }

            i += run;
        }

        FlushLiteral(output, literal);
        return output.ToString();
    }

    private static void FlushLiteral(StringBuilder output, StringBuilder literal)
    {
        if (literal.Length == 0)
        {
            return;
        }

        string text = literal.ToString();
        literal.Clear();
        bool plain = text.All(ch => ch is ' ' or '.' or ',' or '-' or '/' or ':');
        if (plain)
        {
            output.Append(text);
            return;
        }

        output.Append('\'').Append(text.Replace("'", "\\'", StringComparison.Ordinal)).Append('\'');
    }

    /// <summary>Writes a row as the body of a C# string: backslash, quote and every control, format or space character other than the plain space are escaped.</summary>
    private static string Escape(string text)
    {
        var builder = new StringBuilder(text.Length + 8);
        foreach (char c in text)
        {
            UnicodeCategory category = char.GetUnicodeCategory(c);
            if (c == '\\')
            {
                builder.Append("\\\\");
            }
            else if (c == '"')
            {
                builder.Append("\\\"");
            }
            else if (c == ' ' || (c < 0x7F && c >= 0x20))
            {
                builder.Append(c);
            }
            else if (c < 0x80 || category is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.SpaceSeparator or UnicodeCategory.NonSpacingMark or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse or UnicodeCategory.OtherNotAssigned)
            {
                builder.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    private static string? FindRoot(string start)
    {
        for (DirectoryInfo? directory = new(start); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return directory.FullName;
            }
        }

        return null;
    }
}

using System.Globalization;

namespace PowerSharp.CorpusTool;

/// <summary>The options of <c>add</c>, <c>retire</c> and <c>report</c>, collected while the command line is parsed.</summary>
internal sealed class CommandOptions
{
    private static readonly string[] s_valueOptions =
    [
        "--group", "--name", "--license", "--source", "--attribution", "--producer", "--producer-version",
        "--producer-build", "--manual-tag", "--known-issue", "--opens-without-repair", "--schema-valid",
        "--notes", "--added", "--reason", "--format", "--reviewer",
    ];

    /// <summary>Gets the <c>--group</c> value.</summary>
    public string? Group { get; private set; }

    /// <summary>Gets the <c>--name</c> value.</summary>
    public string? Name { get; private set; }

    /// <summary>Gets the <c>--license</c> value.</summary>
    public string? License { get; private set; }

    /// <summary>Gets the <c>--source</c> value.</summary>
    public string? Source { get; private set; }

    /// <summary>Gets the <c>--attribution</c> value.</summary>
    public string? Attribution { get; private set; }

    /// <summary>Gets the <c>--producer</c> value (the application).</summary>
    public string? Producer { get; private set; }

    /// <summary>Gets the <c>--producer-version</c> value.</summary>
    public string? ProducerVersion { get; private set; }

    /// <summary>Gets the <c>--producer-build</c> value.</summary>
    public string? ProducerBuild { get; private set; }

    /// <summary>Gets the values of <c>--manual-tag</c>.</summary>
    public List<string> ManualTags { get; } = [];

    /// <summary>Gets the values of <c>--known-issue</c>.</summary>
    public List<string> KnownIssues { get; } = [];

    /// <summary>Gets the <c>--opens-without-repair</c> value.</summary>
    public bool? OpensWithoutRepair { get; private set; }

    /// <summary>Gets the <c>--schema-valid</c> value.</summary>
    public bool? SchemaValid { get; private set; }

    /// <summary>Gets a value that tells whether <c>--redistributable</c> was given.</summary>
    public bool Redistributable { get; private set; }

    /// <summary>Gets the <c>--notes</c> value.</summary>
    public string? Notes { get; private set; }

    /// <summary>Gets the <c>--added</c> value.</summary>
    public string? Added { get; private set; }

    /// <summary>Gets the <c>--reason</c> value.</summary>
    public string? Reason { get; private set; }

    /// <summary>Gets the <c>--format</c> value.</summary>
    public string? Format { get; private set; }

    /// <summary>Gets the <c>--reviewer</c> value.</summary>
    public string? Reviewer { get; private set; }

    /// <summary>Gets a value that tells whether <c>--accept</c> was given (<c>privacy-review</c>).</summary>
    public bool Accept { get; private set; }

    /// <summary>Gets a value that tells whether <c>--check</c> was given (<c>notices</c>).</summary>
    public bool Check { get; private set; }

    /// <summary>Tells whether an argument is an option of these commands.</summary>
    /// <param name="argument">The argument.</param>
    /// <returns><see langword="true"/> for an option that <see cref="Take"/> handles.</returns>
    public static bool Handles(string argument)
    {
        return argument is "--redistributable" or "--accept" or "--check" || Array.IndexOf(s_valueOptions, argument) >= 0;
    }

    /// <summary>Takes an option from the arguments.</summary>
    /// <param name="args">The arguments.</param>
    /// <param name="index">The index of the option; it is moved to the last argument that was used.</param>
    /// <returns>A message when the option is wrong; otherwise <see langword="null"/>.</returns>
    public string? Take(IReadOnlyList<string> args, ref int index)
    {
        string option = args[index];
        switch (option)
        {
            case "--redistributable":
                Redistributable = true;
                return null;
            case "--accept":
                Accept = true;
                return null;
            case "--check":
                Check = true;
                return null;
            default:
                break;
        }

        if (index + 1 >= args.Count)
        {
            return FormattableString.Invariant($"{option} needs a value");
        }

        string value = args[++index];
        switch (option)
        {
            case "--group":
                Group = value;
                break;
            case "--name":
                Name = value;
                break;
            case "--license":
                License = value;
                break;
            case "--source":
                Source = value;
                break;
            case "--attribution":
                Attribution = value;
                break;
            case "--producer":
                Producer = value;
                break;
            case "--producer-version":
                ProducerVersion = value;
                break;
            case "--producer-build":
                ProducerBuild = value;
                break;
            case "--manual-tag":
                ManualTags.Add(value);
                break;
            case "--known-issue":
                KnownIssues.Add(value);
                break;
            case "--opens-without-repair":
            case "--schema-valid":
                if (!bool.TryParse(value, out bool flag))
                {
                    return FormattableString.Invariant($"{option} needs true or false");
                }

                if (option == "--schema-valid")
                {
                    SchemaValid = flag;
                }
                else
                {
                    OpensWithoutRepair = flag;
                }

                break;
            case "--notes":
                Notes = value;
                break;
            case "--added":
                Added = value;
                break;
            case "--reason":
                Reason = value;
                break;
            case "--reviewer":
                Reviewer = value;
                break;
            default:
                Format = value;
                break;
        }

        return null;
    }

    /// <summary>Parses <c>--added</c> or returns <paramref name="today"/>.</summary>
    /// <param name="today">The date used when <c>--added</c> was not given.</param>
    /// <param name="date">The date, as yyyy-MM-dd.</param>
    /// <returns><see langword="true"/> when the date is valid.</returns>
    public bool TryGetAdded(DateOnly today, out string date)
    {
        if (Added is null)
        {
            date = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return true;
        }

        if (Added.Length == 10 && DateOnly.TryParseExact(Added, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly parsed))
        {
            date = parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return true;
        }

        date = string.Empty;
        return false;
    }
}

/// <summary>The syntax rules of manifest values that the commands check before they build an entry (the schema checks them again).</summary>
internal static class ManifestSyntax
{
    private const int MaxTagLength = 300;
    private const int MaxGroupLength = 64;
    private const int MaxIdLength = 200;

    /// <summary>Tells whether a string is a group name: lower-case letters and digits separated by single hyphens.</summary>
    /// <param name="group">The candidate.</param>
    /// <returns><see langword="true"/> for a group name.</returns>
    public static bool IsGroup(string group)
    {
        if (group.Length is 0 or > MaxGroupLength || group[0] == '-' || group[^1] == '-')
        {
            return false;
        }

        char previous = '\0';
        foreach (char c in group)
        {
            bool valid = c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-';
            if (!valid || (c == '-' && previous == '-'))
            {
                return false;
            }

            previous = c;
        }

        return true;
    }

    /// <summary>Tells whether a string is the name part of an id: starts with a lower-case letter or digit, then letters, digits, dot, underscore or hyphen.</summary>
    /// <param name="group">The group of the id.</param>
    /// <param name="name">The candidate name part.</param>
    /// <returns><see langword="true"/> for a name part that makes a valid id.</returns>
    public static bool IsName(string group, string name)
    {
        if (name.Length == 0 || group.Length + 1 + name.Length > MaxIdLength || name[0] is not ((>= 'a' and <= 'z') or (>= '0' and <= '9')))
        {
            return false;
        }

        foreach (char c in name)
        {
            if (c is not ((>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '_' or '-'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Tells whether a string is a tag: no whitespace, no parentheses, at most 300 characters.</summary>
    /// <param name="tag">The candidate.</param>
    /// <returns><see langword="true"/> for a tag.</returns>
    public static bool IsTag(string tag)
    {
        if (tag.Length is 0 or > MaxTagLength)
        {
            return false;
        }

        foreach (char c in tag)
        {
            if (char.IsWhiteSpace(c) || c is '(' or ')')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Tells whether a source is <c>team</c> or an http(s) URL without whitespace.</summary>
    /// <param name="source">The candidate.</param>
    /// <returns><see langword="true"/> for a valid source.</returns>
    public static bool IsSource(string source)
    {
        if (source == "team")
        {
            return true;
        }

        bool http = source.StartsWith("http://", StringComparison.Ordinal) && source.Length > "http://".Length;
        bool https = source.StartsWith("https://", StringComparison.Ordinal) && source.Length > "https://".Length;
        return (http || https) && !source.Any(char.IsWhiteSpace);
    }

    /// <summary>Derives the name part of an id from a file name: lower case, the extension removed, other characters replaced by hyphens.</summary>
    /// <param name="fileName">The file name.</param>
    /// <returns>The name, or an empty string when nothing usable is left.</returns>
    public static string NameFromFile(string fileName)
    {
        string stem = Path.GetFileNameWithoutExtension(fileName).ToLowerInvariant();
        char[] chars = [.. stem.Select(static c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '_' or '-' ? c : '-')];
        return new string(chars).TrimStart('-', '.', '_');
    }
}

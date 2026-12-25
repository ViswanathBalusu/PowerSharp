// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.Testing.Visual;

/// <summary>What PowerPoint did with a file (FR-TST-176).</summary>
public enum OpenOutcome
{
    /// <summary>PowerPoint opened it without a repair.</summary>
    Opened,

    /// <summary>PowerPoint refused it: with the repair switched off, a file that needs one does not open.</summary>
    Refused,

    /// <summary>
    /// PowerPoint did not answer in time (a reference failure). It hangs, or it asks a person something: PowerPoint for macOS asks before it repairs, so there such a file ends here.
    /// </summary>
    NoAnswer,

    /// <summary>The file was not given to PowerPoint, and the message says why. This is no success.</summary>
    Skipped,

    /// <summary>The run ended before it came to the file. This is no success.</summary>
    NotRun,
}

/// <summary>A file for the open check of the reference tool.</summary>
/// <param name="Name">The name of the file in the folder of the list.</param>
/// <param name="Corpus">The ID of the corpus file that it was made of.</param>
/// <param name="Format">The format, as the corpus manifest names it.</param>
/// <param name="Sha256">The SHA-256 of the file.</param>
/// <param name="Slides">The number of slides that PowerPoint has to find.</param>
/// <param name="IsControl">Whether the file is damaged on purpose, so that PowerPoint has to refuse it.</param>
public sealed record OpenCheckItem(string Name, string Corpus, string Format, string Sha256, int Slides, bool IsControl);

/// <summary>The files for the open check: <c>open-check.json</c> in the folder of the files (FR-TST-097).</summary>
/// <param name="Items">The files.</param>
public sealed record OpenCheckList(IReadOnlyList<OpenCheckItem> Items)
{
    /// <summary>The name of the file.</summary>
    public const string FileName = "open-check.json";

    /// <summary>Reads a list.</summary>
    /// <param name="json">The text.</param>
    /// <returns>The list.</returns>
    /// <exception cref="JsonException">The text has another form.</exception>
    public static OpenCheckList Parse(string json)
    {
        return JsonSerializer.Deserialize(json, OpenCheckJson.Default.OpenCheckList) ?? throw new JsonException("The list is null.");
    }

    /// <summary>Writes the list.</summary>
    /// <returns>The text, with LF line ends.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, OpenCheckJson.Default.OpenCheckList) + "\n";
    }
}

/// <summary>What PowerPoint did with one file of the list.</summary>
/// <param name="Item">The file.</param>
/// <param name="Outcome">How it ended.</param>
/// <param name="Slides">The number of slides that PowerPoint found, or <see langword="null"/> when it opened nothing.</param>
/// <param name="Message">What PowerPoint or the tool says, without paths of the computer, or <see langword="null"/>.</param>
public sealed record OpenCheckResult(OpenCheckItem Item, OpenOutcome Outcome, int? Slides, string? Message)
{
    /// <summary>Gets a value that tells whether PowerPoint was asked and answered. A file without an answer is neither a success nor a repair.</summary>
    [JsonIgnore]
    public bool WasChecked => Outcome is not (OpenOutcome.Skipped or OpenOutcome.NotRun);

    /// <summary>Gets what makes the file fail (FR-TST-097), or <see langword="null"/>. A file that was not checked has no problem and no success.</summary>
    [JsonIgnore]
    public string? Problem => (Item.IsControl, Outcome) switch
    {
        (true, OpenOutcome.Opened) => "PowerPoint opened the damaged control file, so the run cannot find a repair.",
        (true, _) => null,
        (false, OpenOutcome.Refused) => "PowerPoint did not open the file without a repair: " + Message,
        (false, OpenOutcome.NoAnswer) => "PowerPoint did not open the file in time: " + Message,
        (false, OpenOutcome.Opened) when Slides != Item.Slides => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"PowerPoint found {Slides} slides instead of {Item.Slides}."),
        _ => null,
    };
}

/// <summary>The results of the open check: <c>open-check-results.json</c>, which <c>tools/reference-render</c> writes into the folder of the files.</summary>
/// <param name="Platform">The platform of PowerPoint.</param>
/// <param name="Version">Its version.</param>
/// <param name="Build">Its build.</param>
/// <param name="Results">The results in the order of the list.</param>
/// <param name="Stopped">Why the run ended before the last file, or <see langword="null"/>.</param>
public sealed record OpenCheckReport(string Platform, string Version, string Build, IReadOnlyList<OpenCheckResult> Results, string? Stopped)
{
    /// <summary>The name of the file.</summary>
    public const string FileName = "open-check-results.json";

    /// <summary>Reads a report.</summary>
    /// <param name="json">The text.</param>
    /// <returns>The report.</returns>
    /// <exception cref="JsonException">The text has another form.</exception>
    public static OpenCheckReport Parse(string json)
    {
        return JsonSerializer.Deserialize(json, OpenCheckJson.Default.OpenCheckReport) ?? throw new JsonException("The report is null.");
    }

    /// <summary>Writes the report.</summary>
    /// <returns>The text, with LF line ends.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, OpenCheckJson.Default.OpenCheckReport) + "\n";
    }
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    NewLine = "\n",
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(OpenCheckList))]
[JsonSerializable(typeof(OpenCheckReport))]
internal sealed partial class OpenCheckJson : JsonSerializerContext;

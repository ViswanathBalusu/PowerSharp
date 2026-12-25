// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Testing.Visual;

/// <summary>The kind of a baseline (FR-TST-145).</summary>
public enum BaselineKind
{
    /// <summary>A reference render of PowerPoint. Only the reference tool writes it (FR-TST-173).</summary>
    Truth,

    /// <summary>A render of PowerSharp that a maintainer approved.</summary>
    Regression,
}

/// <summary>A page of a corpus file.</summary>
/// <param name="Corpus">The ID of the corpus file, <c>&lt;group&gt;/&lt;name&gt;</c>.</param>
/// <param name="PageKind">The kind of the page: one of <see cref="BaselineManifest.PageKinds"/>.</param>
/// <param name="PageIndex">The number of the page, from 1.</param>
public sealed record VisualPage(string Corpus, string PageKind, int PageIndex)
{
    /// <summary>Gets the group of the corpus file, which names the manifest file.</summary>
    public string Group => Corpus.Split('/')[0];

    /// <summary>Reads the form that <see cref="ToString"/> gives.</summary>
    /// <param name="text">For example <c>team/shapes#slide-3</c>.</param>
    /// <returns>The page.</returns>
    /// <exception cref="FormatException">The text has another form.</exception>
    public static VisualPage Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        int hash = text.LastIndexOf('#');
        int dash = text.LastIndexOf('-');
        return hash > 0 && dash > hash && int.TryParse(text.AsSpan(dash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int index)
            ? new VisualPage(text[..hash], text[(hash + 1)..dash], index)
            : throw new FormatException($"'{text}' is no page. Write <corpus id>#<page kind>-<number>, for example team/shapes#slide-3.");
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Corpus}#{PageKind}-{PageIndex}");
    }
}

/// <summary>The settings that a page is rendered with (RR-TST-001).</summary>
/// <param name="Width">The width in pixels; the height follows from the page.</param>
/// <param name="Dpi">The resolution that the width corresponds to, for hinting-free text and effects.</param>
/// <param name="ColorMode"><c>color</c>, <c>grayscale</c> or <c>black-white</c>.</param>
public sealed record VisualSettings(int Width, double Dpi, string ColorMode)
{
    /// <summary>Gets the settings of RR-TST-001 for a 13.333 inch wide slide: 1920 pixels, 144 DPI, color.</summary>
    public static VisualSettings Default { get; } = new(1920, 144, "color");
}

/// <summary>Who approved a regression baseline, and why (FR-TST-147).</summary>
/// <param name="Approver">The maintainer.</param>
/// <param name="Date">The date, <c>yyyy-MM-dd</c>.</param>
/// <param name="Reason">What changed.</param>
/// <param name="Justification">The requirement ID, task ID or issue number that justifies the change.</param>
public sealed record BaselineApproval(string Approver, string Date, string Reason, string Justification);

/// <summary>
/// Where a picture of PowerPoint comes from (FR-TST-171). PowerPoint for Windows and PowerPoint for macOS lay out and draw the same slide differently, so a page can have one
/// truth baseline of each, and a run compares with those of one platform only.
/// </summary>
/// <param name="Platform">The platform of PowerPoint: one of <see cref="ReferenceProvenance.Platforms"/>.</param>
/// <param name="OsVersion">The version of the operating system.</param>
/// <param name="Runner">The version of the runner image, or <c>manual</c> for a computer that no image describes.</param>
/// <param name="Date">The date of the export, <c>yyyy-MM-dd</c>.</param>
/// <param name="FontsSha256">The SHA-256 of the list of the installed font files, a text file in the store.</param>
/// <param name="BundledFontsOnly">Whether the computer had no font but the bundled test fonts and those of the operating system and PowerPoint (FR-TST-172).</param>
/// <param name="ColorProfile">The name of the color profile in the exported files, or <see langword="null"/> when they have none, which means sRGB.</param>
public sealed record ReferenceProvenance(string Platform, string OsVersion, string Runner, string Date, string FontsSha256, bool BundledFontsOnly, string? ColorProfile = null)
{
    /// <summary>PowerPoint for Windows, the platform of the reference runner (FR-TST-170).</summary>
    public const string Windows = "windows";

    /// <summary>PowerPoint for macOS.</summary>
    public const string MacOS = "macos";

    /// <summary>Gets the platforms.</summary>
    public static IReadOnlyList<string> Platforms { get; } = [Windows, MacOS];
}

/// <summary>One baseline (SR-TST-003).</summary>
public sealed record BaselineEntry
{
    /// <summary>Gets the ID of the corpus file.</summary>
    public required string Corpus { get; init; }

    /// <summary>Gets the kind of the page.</summary>
    public required string PageKind { get; init; }

    /// <summary>Gets the number of the page, from 1.</summary>
    public required int PageIndex { get; init; }

    /// <summary>Gets what rendered the image: <c>powerpoint</c> (truth) or <c>powersharp</c> (regression).</summary>
    public required string Renderer { get; init; }

    /// <summary>Gets the version of the renderer.</summary>
    public required string RendererVersion { get; init; }

    /// <summary>Gets the build of the renderer: the PowerPoint build, or the commit of PowerSharp.</summary>
    public required string RendererBuild { get; init; }

    /// <summary>Gets the settings of the render.</summary>
    public required VisualSettings Settings { get; init; }

    /// <summary>Gets the SHA-256 of the PNG file in the store, in lower-case hexadecimal digits.</summary>
    public required string Sha256 { get; init; }

    /// <summary>
    /// Gets the SHA-256 of the display list of the approved run, a text file in the store, or <see langword="null"/> when the renderer had none (FR-TST-149). Only a regression baseline has one.
    /// </summary>
    public string? DisplayListSha256 { get; init; }

    /// <summary>Gets the regions that comparisons leave out.</summary>
    public IReadOnlyList<MaskRegion>? Masks { get; init; }

    /// <summary>Gets the approval. A regression baseline has one; a truth baseline has none.</summary>
    public BaselineApproval? Approval { get; init; }

    /// <summary>Gets where the picture of PowerPoint comes from. Only a truth baseline has it; a committed one must (<see cref="BaselineManifest.Validate"/>).</summary>
    public ReferenceProvenance? Provenance { get; init; }

    /// <summary>
    /// Gets the platform of PowerPoint, or <see langword="null"/> for a regression baseline. A truth baseline without provenance is of Windows: such entries exist only in the
    /// memory of suites that read the picture archives of the corpus, and all of those were made there.
    /// </summary>
    [JsonIgnore]
    public string? Platform => Kind == BaselineKind.Truth ? Provenance?.Platform ?? ReferenceProvenance.Windows : null;

    /// <summary>Gets the page.</summary>
    [JsonIgnore]
    public VisualPage Page => new(Corpus, PageKind, PageIndex);

    /// <summary>Gets the kind of the baseline.</summary>
    [JsonIgnore]
    public BaselineKind Kind => Renderer == BaselineManifest.PowerPoint ? BaselineKind.Truth : BaselineKind.Regression;

    /// <summary>Gets the mask, or <see langword="null"/> when nothing is left out.</summary>
    /// <returns>The mask.</returns>
    public ImageMask? Mask()
    {
        return Masks is { Count: > 0 } ? new ImageMask(Masks) : null;
    }
}

/// <summary>The baselines of one group of corpus files: <c>corpus/baselines/&lt;group&gt;.json</c> (SR-TST-003, T36.04.04).</summary>
public sealed partial class BaselineManifest
{
    /// <summary>The renderer of truth baselines.</summary>
    public const string PowerPoint = "powerpoint";

    /// <summary>The renderer of regression baselines.</summary>
    public const string PowerSharp = "powersharp";

    private BaselineManifest(IEnumerable<BaselineEntry> entries)
    {
        Entries = [.. entries
            .OrderBy(static entry => entry.Corpus, StringComparer.Ordinal)
            .ThenBy(static entry => entry.PageKind, StringComparer.Ordinal)
            .ThenBy(static entry => entry.PageIndex)
            .ThenBy(static entry => entry.Renderer, StringComparer.Ordinal)
            .ThenBy(static entry => entry.Platform, StringComparer.Ordinal)];
    }

    /// <summary>Gets a manifest without entries.</summary>
    public static BaselineManifest Empty { get; } = new([]);

    /// <summary>Gets the kinds of pages.</summary>
    public static IReadOnlyList<string> PageKinds { get; } = ["slide", "notes", "handout", "shape"];

    /// <summary>Gets the entries, sorted by corpus ID, page, renderer and platform.</summary>
    public IReadOnlyList<BaselineEntry> Entries { get; }

    /// <summary>Reads a manifest. It checks only the form of the file; <see cref="Validate"/> checks the rules.</summary>
    /// <param name="json">The text of the file.</param>
    /// <returns>The manifest.</returns>
    /// <exception cref="JsonException">The text is no manifest: an unknown or missing property, a wrong type.</exception>
    public static BaselineManifest Parse(string json)
    {
        BaselineFile file = JsonSerializer.Deserialize(json, BaselineJson.Default.BaselineFile) ?? throw new JsonException("The manifest is null.");
        return new BaselineManifest(file.Entries);
    }

    /// <summary>Writes the manifest.</summary>
    /// <returns>The text of the file, with LF line ends.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(new BaselineFile { Schema = "manifest.schema.json", Entries = Entries }, BaselineJson.Default.BaselineFile) + "\n";
    }

    /// <summary>Adds an entry, or replaces the one of the same page, renderer and platform.</summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The new manifest.</returns>
    public BaselineManifest With(BaselineEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new BaselineManifest(Entries.Where(other => other.Page != entry.Page || other.Renderer != entry.Renderer || other.Platform != entry.Platform).Append(entry));
    }

    /// <summary>Checks the rules of SR-TST-003 and FR-TST-147.</summary>
    /// <param name="group">The group that the file is named after.</param>
    /// <param name="committed">Whether the entries are those of a file in the repository, where each picture of PowerPoint names its origin (FR-TST-174).</param>
    /// <returns>One line for each violation; empty when the manifest is valid.</returns>
    public IReadOnlyList<string> Validate(string group, bool committed = false)
    {
        List<string> problems = [];
        HashSet<(VisualPage, string, string?)> seen = [];
        foreach (BaselineEntry entry in Entries)
        {
            void Report(bool wrong, string text)
            {
                if (wrong)
                {
                    problems.Add($"{entry.Page} ({entry.Renderer}): {text}");
                }
            }

            Report(entry.Page.Group != group || !entry.Corpus.Contains('/', StringComparison.Ordinal), $"the corpus ID does not start with '{group}/'");
            Report(!PageKinds.Contains(entry.PageKind), $"the page kind is not one of {string.Join(", ", PageKinds)}");
            Report(entry.PageIndex < 1, "the page index is below 1");
            Report(entry.Renderer is not (PowerPoint or PowerSharp), $"the renderer is neither {PowerPoint} nor {PowerSharp}");
            Report(string.IsNullOrWhiteSpace(entry.RendererVersion) || string.IsNullOrWhiteSpace(entry.RendererBuild), "the version or build of the renderer is missing");
            Report(entry.Settings.Width < 1 || !(entry.Settings.Dpi > 0) || string.IsNullOrWhiteSpace(entry.Settings.ColorMode), "the settings are incomplete");
            Report(!Sha256Pattern().IsMatch(entry.Sha256), "sha256 is no lower-case SHA-256");
            Report(entry.DisplayListSha256 is { } list && !Sha256Pattern().IsMatch(list), "displayListSha256 is no lower-case SHA-256");
            Report(!seen.Add((entry.Page, entry.Renderer, entry.Platform)), "the page has two baselines of this renderer");
            Report((entry.Masks ?? []).Any(static mask => mask.X < 0 || mask.Y < 0 || mask.Width < 1 || mask.Height < 1 || string.IsNullOrWhiteSpace(mask.Reason)), "a mask has no size or no reason");
            if (entry.Renderer == PowerPoint)
            {
                Report(entry.DisplayListSha256 is not null, "a truth baseline has no display list");
                Report(entry.Approval is not null, "a truth baseline cannot be approved; it changes only with the reference tool (FR-TST-173)");
                Report(committed && entry.Provenance is null, "a truth baseline needs its provenance");
                if (entry.Provenance is { } provenance)
                {
                    Report(!ReferenceProvenance.Platforms.Contains(provenance.Platform), $"the platform is not one of {string.Join(", ", ReferenceProvenance.Platforms)}");
                    Report(string.IsNullOrWhiteSpace(provenance.OsVersion) || string.IsNullOrWhiteSpace(provenance.Runner), "the provenance has no version of the system or no runner");
                    Report(!Sha256Pattern().IsMatch(provenance.FontsSha256), "fontsSha256 is no lower-case SHA-256");
                    Report(!DateOnly.TryParseExact(provenance.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _), "the date of the export is not yyyy-MM-dd");
                }
            }
            else if (entry.Approval is not { } approval)
            {
                Report(true, "a regression baseline needs an approval");
            }
            else
            {
                Report(entry.Provenance is not null, "only a truth baseline has a provenance");
                Report(string.IsNullOrWhiteSpace(approval.Approver) || string.IsNullOrWhiteSpace(approval.Reason), "the approval has no approver or no reason");
                Report(!DateOnly.TryParseExact(approval.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _), "the date of the approval is not yyyy-MM-dd");
                Report(!IsJustification(approval.Justification), "the justification names no requirement (FR-TXT-042), task (T11.24.01), decision (D-112) or issue (#123)");
            }
        }

        return problems;
    }

    /// <summary>Gets a value that tells whether a text names a requirement, a task, a decision or an issue.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public static bool IsJustification(string? text)
    {
        return text is not null && JustificationPattern().IsMatch(text);
    }

    [GeneratedRegex("^[0-9a-f]{64}\\z", RegexOptions.CultureInvariant)]
    private static partial Regex Sha256Pattern();

    [GeneratedRegex("(^|[ (,;])([A-Z]{2,3}-[A-Z]{2,4}-[0-9]{3}|T[0-9]{2}\\.[0-9]{2}\\.[0-9]{2}|D-[0-9]{3}|#[0-9]+)($|[ ),;.:])", RegexOptions.CultureInvariant)]
    private static partial Regex JustificationPattern();
}

internal sealed class BaselineFile
{
    [JsonPropertyName("$schema")]
    public string? Schema { get; init; }

    public required IReadOnlyList<BaselineEntry> Entries { get; init; }
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    NewLine = "\n",
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(BaselineFile))]
[JsonSerializable(typeof(VisualResults))]
internal sealed partial class BaselineJson : JsonSerializerContext;

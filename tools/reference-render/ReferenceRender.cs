// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Visual;

namespace PowerSharp.ReferenceRenderTool;

/// <summary>What a reference run is made with.</summary>
internal sealed record ReferenceOptions
{
    /// <summary>The time for one file (spec 36 section 6.9).</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(120);

    /// <summary>Gets the kinds of pages to export.</summary>
    public IReadOnlyList<string> PageKinds { get; init; } = ["slide"];

    /// <summary>Gets the width of the pictures in pixels (FR-TST-171).</summary>
    public int Width { get; init; } = VisualSettings.Default.Width;

    /// <summary>Gets the time for one file.</summary>
    public TimeSpan Timeout { get; init; } = DefaultTimeout;

    /// <summary>Gets the version of the runner image, or <c>manual</c>.</summary>
    public string Runner { get; init; } = "manual";

    /// <summary>Gets the folder for the copies that PowerPoint opens.</summary>
    public required string WorkFolder { get; init; }
}

/// <summary>A page that was rendered.</summary>
/// <param name="Page">The page, as <see cref="VisualPage.Parse"/> reads it.</param>
/// <param name="Sha256">The hash of its picture.</param>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
internal sealed record ReferencePage(string Page, string Sha256, int Width, int Height);

/// <summary>The result of one corpus file.</summary>
/// <param name="Corpus">Its ID.</param>
/// <param name="Outcome">What PowerPoint did with it.</param>
/// <param name="Message">What went wrong or why it was left out, or <see langword="null"/>.</param>
/// <param name="Notes">What a person should know about the pictures.</param>
/// <param name="Pages">The pages that were recorded. A file with a problem has none: its baselines are complete or stay as they were.</param>
internal sealed record ReferenceFileResult(string Corpus, OpenOutcome Outcome, string? Message, IReadOnlyList<string> Notes, IReadOnlyList<ReferencePage> Pages)
{
    /// <summary>Gets a value that tells whether PowerPoint was asked and no pictures came of it: a reference failure.</summary>
    [JsonIgnore]
    public bool Failed => Outcome is OpenOutcome.Refused or OpenOutcome.NoAnswer || (Outcome == OpenOutcome.Opened && Message is not null);
}

/// <summary>The results of a reference run: <c>reference-results.json</c>.</summary>
internal sealed record ReferenceReport
{
    /// <summary>The name of the file.</summary>
    public const string FileName = "reference-results.json";

    /// <summary>Gets the platform of PowerPoint.</summary>
    public required string Platform { get; init; }

    /// <summary>Gets its version, or <see langword="null"/> when it did not start.</summary>
    public string? Version { get; init; }

    /// <summary>Gets its build.</summary>
    public string? Build { get; init; }

    /// <summary>Gets the version of the operating system.</summary>
    public string? OsVersion { get; init; }

    /// <summary>Gets the version of the runner image, or <c>manual</c>.</summary>
    public required string Runner { get; init; }

    /// <summary>Gets the bundled test fonts that are not installed (FR-TST-172).</summary>
    public IReadOnlyList<string> MissingFonts { get; init; } = [];

    /// <summary>Gets how many font files are installed that neither the system, PowerPoint nor the bundled set brings (FR-TST-172).</summary>
    public int AddedFonts { get; init; }

    /// <summary>Gets why the run ended before the last file, or <see langword="null"/>.</summary>
    public string? Stopped { get; init; }

    /// <summary>Gets the files.</summary>
    public required IReadOnlyList<ReferenceFileResult> Files { get; init; }

    /// <summary>Writes the report.</summary>
    /// <returns>The text, with LF line ends.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, ReferenceJson.Default.ReferenceReport) + "\n";
    }
}

/// <summary>A baseline that a run replaced or added.</summary>
/// <param name="Old">The entry before the run, or <see langword="null"/>.</param>
/// <param name="New">The entry of the run.</param>
internal sealed record RecordedBaseline(BaselineEntry? Old, BaselineEntry New);

/// <summary>Makes truth baselines of corpus files (T36.15.01, FR-TST-170, FR-TST-171, FR-TST-176).</summary>
/// <param name="catalog">The corpus.</param>
/// <param name="baselines">The baselines that get the entries and the pictures.</param>
/// <param name="fonts">The fonts of this computer.</param>
/// <param name="time">The clock.</param>
internal sealed class ReferenceRender(CorpusCatalog catalog, BaselineStore baselines, FontInventory fonts, TimeProvider time)
{
    private readonly List<RecordedBaseline> _recorded = [];

    /// <summary>Gets the baselines that <see cref="Run"/> recorded.</summary>
    public IReadOnlyList<RecordedBaseline> Recorded => _recorded;

    /// <summary>Tells why a file is not given to PowerPoint.</summary>
    /// <param name="file">The file.</param>
    /// <param name="licenses">The license filter.</param>
    /// <param name="session">The session.</param>
    /// <returns>The reason, or <see langword="null"/>.</returns>
    public static string? Exclusion(CorpusFile file, LicenseFilter licenses, IPowerPointSession session)
    {
        ArgumentNullException.ThrowIfNull(file);
        return file.HasTag("hostile") || file.HasTag("malformed") ? "a hostile or malformed file (FR-TST-500)"
            : !file.OpensWithoutRepair ? "the manifest expects that PowerPoint repairs the file"
            : licenses.Refusal(file.Id) is { } refusal ? refusal
            : !session.Formats.Contains(file.Format) ? $"PowerPoint on {session.Platform} does not open the format {file.Format} without a question"
            : file.Tags.Any(static tag => tag == "encrypted" || tag.StartsWith("encrypted:", StringComparison.Ordinal)) ? "PowerPoint asks for the password"
            : session.AsksBeforeRepair && file.Tags.Any(static tag => tag.StartsWith("rel-external:", StringComparison.Ordinal) && !tag.EndsWith("/hyperlink", StringComparison.Ordinal)) ? "PowerPoint asks about linked files"
            : file.IsCached ? null
            : "the file is not in the cache; run " + Corpus.FetchCommand;
    }

    /// <summary>Renders files.</summary>
    /// <param name="files">The files.</param>
    /// <param name="licenses">The license filter.</param>
    /// <param name="session">The session, which is not started yet.</param>
    /// <param name="options">The options.</param>
    /// <param name="when">Decides after the start, when the build is known, whether to go on; <see langword="null"/> to go on always.</param>
    /// <returns>The report, with a result for every file.</returns>
    public ReferenceReport Run(IReadOnlyList<CorpusFile> files, LicenseFilter licenses, IPowerPointSession session, ReferenceOptions options, Func<PowerPointInfo, bool>? when = null)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(options);
        FileRunner runner = new(session, options.WorkFolder, options.Timeout, time);
        List<ReferenceFileResult> results = [];
        PowerPointInfo? info = runner.Start();
        if (info is null || when?.Invoke(info) != false)
        {
            foreach (CorpusFile file in files)
            {
                results.Add(Exclusion(file, licenses, session) is { } reason ? new ReferenceFileResult(file.Id, OpenOutcome.Skipped, reason, [], [])
                    : info is null ? new ReferenceFileResult(file.Id, OpenOutcome.NotRun, null, [], [])
                    : Render(file, runner, session, info, options));
            }
        }

        var bundled = TestFontSet.Open(catalog.RepositoryRoot);
        return new ReferenceReport
        {
            Platform = session.Platform,
            Version = info?.Version,
            Build = info?.Build,
            OsVersion = info?.OsVersion,
            Runner = options.Runner,
            MissingFonts = fonts.Missing(bundled),
            AddedFonts = fonts.Added.Count,
            Stopped = runner.Stopped,
            Files = results,
        };
    }

    private ReferenceFileResult Render(CorpusFile file, FileRunner runner, IPowerPointSession session, PowerPointInfo info, ReferenceOptions options)
    {
        byte[] content = File.ReadAllBytes(file.CachePath);
        if (Convert.ToHexStringLower(SHA256.HashData(content)) != file.Sha256)
        {
            return new ReferenceFileResult(file.Id, OpenOutcome.Skipped, "the cached file has another hash than the manifest; fetch it again", [], []);
        }

        List<string> notes = [];
        List<(VisualPage Page, ExportedPicture Picture)> pictures = [];
        FileRun run = runner.Run(content, file.Format, (opened, folder, left) =>
        {
            if (!opened.IsReadOnly)
            {
                notes.Add("PowerPoint did not hold the copy read-only; it was closed without saving.");
            }

            foreach (string kind in options.PageKinds)
            {
                string target = Path.Combine(folder, kind);
                _ = Directory.CreateDirectory(target);
                try
                {
                    session.Export(kind, target, options.Width, left());
                }
                catch (PowerPointException exception) when (exception.Failure == PowerPointFailure.Unsupported)
                {
                    notes.Add(exception.Message);
                    continue;
                }

                pictures.AddRange(ReadPictures(file.Id, kind, target, opened.Slides, options.Width));
            }
        });
        if (run.Outcome != OpenOutcome.Opened || run.Message is not null)
        {
            return new ReferenceFileResult(file.Id, run.Outcome, run.Message, notes, []);
        }

        ReferenceProvenance provenance = new(
            session.Platform,
            info.OsVersion,
            options.Runner,
            time.GetUtcNow().UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            baselines.PutFontList(fonts.Text),
            fonts.Added.Count == 0);
        List<ReferencePage> pages = [];
        bool masked = true;
        foreach ((VisualPage page, ExportedPicture picture) in pictures)
        {
            BaselineEntry? old = baselines.Find(page, session.Platform).Truth;
            BaselineEntry entry = new()
            {
                Corpus = page.Corpus,
                PageKind = page.PageKind,
                PageIndex = page.PageIndex,
                Renderer = BaselineManifest.PowerPoint,
                RendererVersion = info.Version,
                RendererBuild = info.Build,
                // Pixels for each inch of the page. A notes page has another width, which PowerPoint for Windows alone exports; its picture has the same number of pixels.
                Settings = new VisualSettings(picture.Image.Width, Math.Round(picture.Image.Width * 72 / run.Opened!.SlideWidth, 4), "color"),
                Sha256 = baselines.PutImage(picture.Png),
                // The masks say what changes from day to day, which a new picture does not change.
                Masks = old?.Masks,
                Provenance = provenance with { ColorProfile = picture.ColorProfile },
            };
            baselines.Record(entry);
            _recorded.Add(new RecordedBaseline(old, entry));
            pages.Add(new ReferencePage(page.ToString(), entry.Sha256, picture.Image.Width, picture.Image.Height));
            masked &= entry.Masks is { Count: > 0 };
        }

        if (!masked && HasDateField(content))
        {
            notes.Add("A slide has a date or time field and its baseline no mask (RR-TST-002). Add the mask to the manifest.");
        }

        if (pictures.Find(static item => item.Picture.ColorProfile is not null).Picture is { } other)
        {
            notes.Add($"The pictures have the color profile '{other.ColorProfile}', not sRGB (RR-TST-001).");
        }

        return new ReferenceFileResult(file.Id, OpenOutcome.Opened, null, notes, pages);
    }

    private static List<(VisualPage Page, ExportedPicture Picture)> ReadPictures(string corpus, string kind, string folder, int slides, int width)
    {
        IReadOnlyList<string> files = ExportedPicture.Files(folder);
        if (files.Count != slides)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"PowerPoint exported {files.Count} {kind} pages of {slides}."));
        }

        List<(VisualPage, ExportedPicture)> pictures = [];
        for (int i = 0; i < files.Count; i++)
        {
            var picture = ExportedPicture.Read(File.ReadAllBytes(files[i]));
            RgbaImage first = i == 0 ? picture.Image : pictures[0].Item2.Image;
            if (picture.Image.Width != width || picture.Image.Height != first.Height)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"PowerPoint exported {kind} page {i + 1} with {picture.Image.Width} x {picture.Image.Height} pixels; {width} pixels of width were asked for (FR-TST-171)."));
            }

            pictures.Add((new VisualPage(corpus, kind, i + 1), picture));
        }

        return pictures;
    }

    private static bool HasDateField(byte[] content)
    {
        // A binary file is no archive; its fields are not looked at.
        if (!content.AsSpan().StartsWith("PK"u8))
        {
            return false;
        }

        using ZipArchive zip = new(new MemoryStream(content, writable: false), ZipArchiveMode.Read);
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => entry.FullName.StartsWith("ppt/slides/", StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using StreamReader reader = new(entry.Open(), Encoding.UTF8);
            if (reader.ReadToEnd().Contains("type=\"datetime", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    NewLine = "\n",
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ReferenceReport))]
[JsonSerializable(typeof(TruthChangeReport))]
internal sealed partial class ReferenceJson : JsonSerializerContext;

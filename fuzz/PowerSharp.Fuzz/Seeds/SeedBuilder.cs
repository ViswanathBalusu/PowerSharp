// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;

namespace PowerSharp.Fuzz.Seeds;

/// <summary>Where a seed candidate came from (FR-TST-216).</summary>
public enum SeedSourceKind
{
    /// <summary>A small file of the corpus or of the repository.</summary>
    CorpusFile,

    /// <summary>A part taken out of a larger file: an entry of a ZIP package.</summary>
    ExtractedPart,

    /// <summary>The output of a builder: the test package builder, or any generator that makes valid and nearly valid inputs.</summary>
    BuilderOutput,
}

/// <summary>Why a candidate is not in the seed set.</summary>
public enum SeedRejectionReason
{
    /// <summary>The input is empty; the engine adds an empty input itself when a corpus has none.</summary>
    Empty,

    /// <summary>The same bytes are in the set already (from another source, or after minimizing).</summary>
    Duplicate,

    /// <summary>The source is larger than <see cref="SeedBuilderOptions.MaxSourceBytes"/>, or the sources together are larger than <see cref="SeedBuilderOptions.MaxTotalSourceBytes"/>; it was not read.</summary>
    SourceTooLarge,

    /// <summary>The source could not be read: a damaged archive, a file that disappeared.</summary>
    Unreadable,

    /// <summary>The input is larger than <see cref="SeedBuilderOptions.MaxSeedBytes"/> (after minimizing, when the builder minimizes).</summary>
    TooLarge,

    /// <summary>The target fails on the input: it is a finding for <see cref="FindingStore"/>, not a seed.</summary>
    Failing,

    /// <summary>A smaller input in the set has the same behaviour signature (<see cref="FuzzExecution.Behaviour"/>), so this one adds nothing to the corpus.</summary>
    SameBehaviour,

    /// <summary>The set holds <see cref="SeedBuilderOptions.MaxSeeds"/> seeds already.</summary>
    TooMany,
}

/// <summary>A seed of a <see cref="SeedSet"/>.</summary>
/// <param name="Name">The name of the source, such as a file path or <c>package.pptx!ppt/slides/slide1.xml</c>.</param>
/// <param name="Kind">The kind of source.</param>
/// <param name="Content">The seed.</param>
/// <param name="OriginalLength">The length of the source before it was minimized.</param>
public sealed record SeedEntry(string Name, SeedSourceKind Kind, ReadOnlyMemory<byte> Content, int OriginalLength)
{
    /// <summary>Gets the first 16 lowercase hexadecimal characters of the SHA-256 of the content; the name of the seed's file (<see cref="SeedCorpus.FileNameOf"/>).</summary>
    public string Hash => SeedCorpus.HashOf(Content.Span);
}

/// <summary>A candidate that is not in the seed set, and why.</summary>
/// <param name="Name">The name of the source.</param>
/// <param name="Reason">Why it was left out.</param>
public sealed record SeedRejection(string Name, SeedRejectionReason Reason);

/// <summary>The seeds of one target, as <see cref="SeedBuilder.Build"/> made them.</summary>
public sealed class SeedSet
{
    internal SeedSet(string? target, IReadOnlyList<SeedEntry> seeds, IReadOnlyList<SeedRejection> rejected, int candidates)
    {
        Target = target;
        Seeds = seeds;
        Rejected = rejected;
        Candidates = candidates;
    }

    /// <summary>Gets the target that the seeds were checked and minimized against, or <see langword="null"/> when they were built without one.</summary>
    public string? Target { get; }

    /// <summary>Gets the seeds, smallest first (then by content hash), so the same sources always give the same set.</summary>
    public IReadOnlyList<SeedEntry> Seeds { get; }

    /// <summary>Gets the candidates that were left out, in the order they were considered.</summary>
    public IReadOnlyList<SeedRejection> Rejected { get; }

    /// <summary>Gets the number of candidates that were added to the builder.</summary>
    public int Candidates { get; }

    /// <summary>Gets the seeds' content, in the order of <see cref="Seeds"/>.</summary>
    public IReadOnlyList<ReadOnlyMemory<byte>> Inputs => [.. Seeds.Select(static seed => seed.Content)];

    /// <summary>Gets the total size of the seeds in bytes.</summary>
    public long TotalBytes => Seeds.Sum(static seed => (long)seed.Content.Length);

    /// <summary>
    /// Writes the seeds to a folder, one file per seed named after its content (<see cref="SeedCorpus.FileNameOf"/>), and removes the other
    /// <c>.bin</c> files of the folder, so the folder is exactly this set. Other files (a <c>README.md</c>) stay.
    /// </summary>
    /// <param name="directory">The folder, usually <c>fuzz/seeds/&lt;target&gt;</c>; it is created.</param>
    /// <returns>The names of the seed files.</returns>
    public IReadOnlyList<string> WriteTo(string directory)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        _ = Directory.CreateDirectory(directory);
        HashSet<string> keep = new(StringComparer.Ordinal);
        foreach (SeedEntry seed in Seeds)
        {
            string name = SeedCorpus.FileNameOf(seed.Content.Span);
            _ = keep.Add(name);
            string path = Path.Combine(directory, name);
            if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(seed.Content.Span))
            {
                File.WriteAllBytes(path, seed.Content.ToArray());
            }
        }

        foreach (string existing in Directory.GetFiles(directory, "*" + SeedCorpus.FileExtension))
        {
            if (!keep.Contains(Path.GetFileName(existing)))
            {
                File.Delete(existing);
            }
        }

        return [.. keep.Order(StringComparer.Ordinal)];
    }
}

/// <summary>The limits and switches of <see cref="SeedBuilder"/>.</summary>
public sealed class SeedBuilderOptions
{
    /// <summary>The default size limit of a source file: seeds come from small files.</summary>
    public const long DefaultMaxSourceBytes = 1 << 20;

    /// <summary>The default limit of all sources together.</summary>
    public const long DefaultMaxTotalSourceBytes = 64L << 20;

    /// <summary>The default number of seeds of a set.</summary>
    public const int DefaultMaxSeeds = 256;

    /// <summary>The default execution budget for minimizing one seed.</summary>
    public const int DefaultMinimizeBudget = 500;

    /// <summary>The default number of ZIP entries that <see cref="SeedBuilder.AddZipParts"/> looks at.</summary>
    public const int DefaultMaxZipEntries = 4096;

    private readonly long _maxSourceBytes = DefaultMaxSourceBytes;
    private readonly long _maxTotalSourceBytes = DefaultMaxTotalSourceBytes;
    private readonly int _maxSeedBytes = FuzzCampaignOptions.DefaultMaxInputLength;
    private readonly int _maxSeeds = DefaultMaxSeeds;
    private readonly int _minimizeBudget = DefaultMinimizeBudget;
    private readonly int _maxZipEntries = DefaultMaxZipEntries;

    /// <summary>Gets the largest source that the builder reads, in bytes; a larger file or ZIP entry is rejected unread (<see cref="SeedRejectionReason.SourceTooLarge"/>).</summary>
    public long MaxSourceBytes
    {
        get => _maxSourceBytes;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1L);
            _maxSourceBytes = value;
        }
    }

    /// <summary>Gets the most bytes that all sources together may hold in memory.</summary>
    public long MaxTotalSourceBytes
    {
        get => _maxTotalSourceBytes;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1L);
            _maxTotalSourceBytes = value;
        }
    }

    /// <summary>
    /// Gets the longest seed. The default is the engine's default input length (<see cref="FuzzCampaignOptions.DefaultMaxInputLength"/>): the
    /// engine cuts a longer seed, and a cut ZIP package or image is not the seed that was meant.
    /// </summary>
    public int MaxSeedBytes
    {
        get => _maxSeedBytes;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxSeedBytes = value;
        }
    }

    /// <summary>Gets the most seeds of a set; the smallest are kept.</summary>
    public int MaxSeeds
    {
        get => _maxSeeds;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxSeeds = value;
        }
    }

    /// <summary>Gets the most runs of the target that minimizing one seed may make.</summary>
    public int MinimizeBudget
    {
        get => _minimizeBudget;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _minimizeBudget = value;
        }
    }

    /// <summary>Gets the most entries of one ZIP file that <see cref="SeedBuilder.AddZipParts"/> considers; a ZIP file with more is rejected as unreadable.</summary>
    public int MaxZipEntries
    {
        get => _maxZipEntries;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxZipEntries = value;
        }
    }

    /// <summary>
    /// Gets a value indicating whether the builder keeps one seed per behaviour signature (the smallest), as the engine's corpus does. The
    /// default is <see langword="true"/>; it applies only when a target is given to <see cref="SeedBuilder.Build"/>.
    /// </summary>
    public bool Distill { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether the builder shrinks each seed while its behaviour signature stays the same, with the structure-aware
    /// passes and byte-level delta debugging of the finding minimizer (FR-TST-214). The default is <see langword="true"/>; it applies only
    /// when a target is given to <see cref="SeedBuilder.Build"/>. A seed whose behaviour the empty input shows too stays as it is: an empty seed
    /// would say nothing, and the engine adds the empty input itself when a corpus has none.
    /// </summary>
    public bool Minimize { get; init; } = true;

    /// <summary>Gets the oracle's rules for the runs that check and minimize seeds.</summary>
    public OracleOptions Oracle { get; init; } = OracleOptions.Default;
}

/// <summary>
/// Builds the seed corpus of one target (FR-TST-216) from small corpus files, parts extracted from larger files, and the output of builders,
/// "minimized for size": inputs are de-duplicated, then (given the target) every input runs under the oracle, the ones that fail are set
/// aside as findings, one input per behaviour signature is kept (the smallest), and each is shrunk while its behaviour stays the same.
/// </summary>
/// <remarks>
/// <para>
/// The result is deterministic: it depends on the bytes and names of the sources and on the options, not on the order in which they were
/// added. The builder never reads a source larger than <see cref="SeedBuilderOptions.MaxSourceBytes"/>, caps the bytes it holds, and reads
/// ZIP entries with a bound, so a bomb among the sources costs a rejection, not memory.
/// </para>
/// <para>
/// Sources are repository files, files of the corpus cache and generated inputs only; a seed is a copy of its source, so a source that must
/// not be redistributed (FR-TST-483) does not belong in a committed corpus.
/// </para>
/// </remarks>
public sealed class SeedBuilder
{
    private readonly SeedBuilderOptions _options;
    private readonly List<Candidate> _candidates = [];
    private readonly List<SeedRejection> _rejected = [];
    private long _heldBytes;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="options">The limits and switches, or <see langword="null"/> for the defaults.</param>
    public SeedBuilder(SeedBuilderOptions? options = null)
    {
        _options = options ?? new SeedBuilderOptions();
    }

    /// <summary>Gets the number of candidates added so far.</summary>
    public int CandidateCount => _candidates.Count;

    /// <summary>Adds an input that is in memory, for example the output of a builder.</summary>
    /// <param name="name">The name that reports use for the source.</param>
    /// <param name="content">The input; it is copied.</param>
    /// <param name="kind">The kind of source.</param>
    /// <returns>This builder.</returns>
    public SeedBuilder AddBytes(string name, ReadOnlySpan<byte> content, SeedSourceKind kind = SeedSourceKind.BuilderOutput)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (content.Length > _options.MaxSourceBytes || _heldBytes + content.Length > _options.MaxTotalSourceBytes)
        {
            Reject(name, SeedRejectionReason.SourceTooLarge);
            return this;
        }

        Add(name, kind, content.ToArray());
        return this;
    }

    /// <summary>Adds a file. A file larger than <see cref="SeedBuilderOptions.MaxSourceBytes"/> is rejected unread.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="kind">The kind of source; a corpus file by default.</param>
    /// <returns>This builder.</returns>
    public SeedBuilder AddFile(string path, SeedSourceKind kind = SeedSourceKind.CorpusFile)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string name = Path.GetFileName(path);
        try
        {
            long length = new FileInfo(path).Length;
            if (length > _options.MaxSourceBytes || _heldBytes + length > _options.MaxTotalSourceBytes)
            {
                Reject(name, SeedRejectionReason.SourceTooLarge);
                return this;
            }

            // The length is only what the file had a moment ago: the read is bounded by the limit too.
            byte[] content = ReadBounded(File.OpenRead(path), _options.MaxSourceBytes, out bool tooLarge);
            if (tooLarge)
            {
                Reject(name, SeedRejectionReason.SourceTooLarge);
            }
            else
            {
                Add(name, kind, content);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Reject(name, SeedRejectionReason.Unreadable);
        }

        return this;
    }

    /// <summary>Adds the files of a folder, in ordinal order of their relative paths.</summary>
    /// <param name="directory">The folder.</param>
    /// <param name="searchPattern">A file name pattern, <c>*</c> for every file.</param>
    /// <param name="recurse"><see langword="true"/> to include the subfolders.</param>
    /// <param name="kind">The kind of source.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="DirectoryNotFoundException">The folder does not exist.</exception>
    public SeedBuilder AddDirectory(string directory, string searchPattern = "*", bool recurse = false, SeedSourceKind kind = SeedSourceKind.CorpusFile)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentException.ThrowIfNullOrEmpty(searchPattern);
        var options = new EnumerationOptions { RecurseSubdirectories = recurse, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System };
        foreach (string file in Directory.GetFiles(directory, searchPattern, options).Order(StringComparer.Ordinal))
        {
            _ = AddFile(file, kind);
        }

        return this;
    }

    /// <summary>
    /// Adds the entries of a ZIP package (a PPTX, a template, a corpus file) as seeds of their own: the XML parts of a deck are small
    /// valid inputs for the XML targets (FR-TST-216, "extracted parts"). Every entry is read with a bound, so an entry that claims a small
    /// size and inflates to more is rejected, and an archive that is damaged or has more than <see cref="SeedBuilderOptions.MaxZipEntries"/>
    /// entries is rejected as a whole.
    /// </summary>
    /// <param name="name">The name of the archive in reports.</param>
    /// <param name="archive">The archive; it is not kept.</param>
    /// <param name="includePart">A filter on the entry name (the full name inside the archive), or <see langword="null"/> for every file entry.</param>
    /// <returns>This builder.</returns>
    public SeedBuilder AddZipParts(string name, ReadOnlySpan<byte> archive, Func<string, bool>? includePart = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        if (archive.Length > _options.MaxTotalSourceBytes)
        {
            Reject(name, SeedRejectionReason.SourceTooLarge);
            return this;
        }

        try
        {
            using var stream = new MemoryStream(archive.ToArray(), writable: false);
            using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
            if (zip.Entries.Count > _options.MaxZipEntries)
            {
                Reject(name, SeedRejectionReason.Unreadable);
                return this;
            }

            foreach (ZipArchiveEntry entry in zip.Entries.OrderBy(static entry => entry.FullName, StringComparer.Ordinal))
            {
                if (entry.FullName.EndsWith('/') || (includePart is not null && !includePart(entry.FullName)))
                {
                    continue;
                }

                AddZipEntry(string.Concat(name, "!", entry.FullName), entry);
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or NotSupportedException)
        {
            Reject(name, SeedRejectionReason.Unreadable);
        }

        return this;
    }

    /// <summary>Adds the entries of a ZIP file; see <see cref="AddZipParts"/>. A file larger than <see cref="SeedBuilderOptions.MaxTotalSourceBytes"/> is rejected unread.</summary>
    /// <param name="path">The path of the ZIP file.</param>
    /// <param name="includePart">A filter on the entry name, or <see langword="null"/> for every file entry.</param>
    /// <returns>This builder.</returns>
    public SeedBuilder AddZipFile(string path, Func<string, bool>? includePart = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string name = Path.GetFileName(path);
        try
        {
            if (new FileInfo(path).Length > _options.MaxTotalSourceBytes)
            {
                Reject(name, SeedRejectionReason.SourceTooLarge);
                return this;
            }

            byte[] archive = ReadBounded(File.OpenRead(path), _options.MaxTotalSourceBytes, out bool tooLarge);
            if (tooLarge)
            {
                Reject(name, SeedRejectionReason.SourceTooLarge);
                return this;
            }

            return AddZipParts(name, archive, includePart);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Reject(name, SeedRejectionReason.Unreadable);
            return this;
        }
    }

    private void AddZipEntry(string partName, ZipArchiveEntry entry)
    {
        if (entry.Length > _options.MaxSourceBytes || _heldBytes + entry.Length > _options.MaxTotalSourceBytes)
        {
            Reject(partName, SeedRejectionReason.SourceTooLarge);
            return;
        }

        try
        {
            // The size in the central directory is only a claim: the read is bounded by the limits, not by the claim.
            byte[] content = ReadBounded(entry.Open(), Math.Min(_options.MaxSourceBytes, _options.MaxTotalSourceBytes - _heldBytes), out bool tooLarge);
            if (tooLarge)
            {
                Reject(partName, SeedRejectionReason.SourceTooLarge);
            }
            else
            {
                Add(partName, SeedSourceKind.ExtractedPart, content);
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or NotSupportedException)
        {
            Reject(partName, SeedRejectionReason.Unreadable);
        }
    }

    /// <summary>Builds the seed set.</summary>
    /// <param name="target">
    /// The target the seeds are for, or <see langword="null"/> to only de-duplicate and apply the size limit. With a target, the builder runs
    /// every input (<see cref="Engine.RunInput"/>), sets the failing ones aside, and distills and minimizes as the options say.
    /// </param>
    /// <returns>The seed set.</returns>
    public SeedSet Build(IFuzzTarget? target = null)
    {
        List<SeedRejection> rejected = [.. _rejected];
        List<Candidate> pool = Deduplicate(_candidates, rejected);
        var oracle = new Oracle(_options.Oracle);
        List<Candidate> kept = [];
        if (target is null)
        {
            foreach (Candidate candidate in pool)
            {
                if (candidate.Content.Length > _options.MaxSeedBytes)
                {
                    rejected.Add(new SeedRejection(candidate.Name, SeedRejectionReason.TooLarge));
                }
                else
                {
                    kept.Add(candidate);
                }
            }
        }
        else
        {
            HashSet<string> behaviours = new(StringComparer.Ordinal);
            foreach (Candidate candidate in pool)
            {
                FuzzExecution execution = Engine.RunInput(target, candidate.Content, oracle);
                if (execution.Verdict.IsFailure)
                {
                    rejected.Add(new SeedRejection(candidate.Name, SeedRejectionReason.Failing));
                }
                else if (_options.Distill && !behaviours.Add(execution.Behaviour))
                {
                    rejected.Add(new SeedRejection(candidate.Name, SeedRejectionReason.SameBehaviour));
                }
                else
                {
                    kept.Add(candidate.WithBehaviour(execution.Behaviour));
                }
            }

            if (_options.Minimize)
            {
                for (int i = 0; i < kept.Count; i++)
                {
                    kept[i] = Shrink(target, kept[i], oracle);
                }

                kept = Deduplicate(kept, rejected);
            }

            List<Candidate> fitting = [];
            foreach (Candidate candidate in kept)
            {
                if (candidate.Content.Length > _options.MaxSeedBytes)
                {
                    rejected.Add(new SeedRejection(candidate.Name, SeedRejectionReason.TooLarge));
                }
                else
                {
                    fitting.Add(candidate);
                }
            }

            kept = fitting;
        }

        for (int i = _options.MaxSeeds; i < kept.Count; i++)
        {
            rejected.Add(new SeedRejection(kept[i].Name, SeedRejectionReason.TooMany));
        }

        if (kept.Count > _options.MaxSeeds)
        {
            kept.RemoveRange(_options.MaxSeeds, kept.Count - _options.MaxSeeds);
        }

        SeedEntry[] seeds = [.. kept.Select(static candidate => new SeedEntry(candidate.Name, candidate.Kind, candidate.Content, candidate.OriginalLength))];
        return new SeedSet(target?.Name, seeds, rejected, _candidates.Count + _rejected.Count);
    }

    /// <summary>Reads at most <paramref name="limit"/> bytes of a stream and closes it; <paramref name="tooLarge"/> says that the stream had more.</summary>
    private static byte[] ReadBounded(Stream stream, long limit, out bool tooLarge)
    {
        using (stream)
        {
            using var buffer = new MemoryStream();
            byte[] chunk = new byte[8192];
            long total = 0;
            int read;
            while ((read = stream.Read(chunk, 0, (int)Math.Min(chunk.Length, limit + 1 - total))) > 0)
            {
                total += read;
                if (total > limit)
                {
                    tooLarge = true;
                    return [];
                }

                buffer.Write(chunk, 0, read);
            }

            tooLarge = false;
            return buffer.ToArray();
        }
    }

    /// <summary>
    /// Sorts candidates smallest first (then by content hash, then by name) and drops the ones whose bytes appeared before, so the survivor
    /// of equal bytes is the one with the first name in ordinal order, whatever the order of the sources.
    /// </summary>
    private static List<Candidate> Deduplicate(IEnumerable<Candidate> candidates, List<SeedRejection> rejected)
    {
        List<Candidate> sorted = [.. candidates.OrderBy(static candidate => candidate.Content.Length)
            .ThenBy(static candidate => candidate.Hash, StringComparer.Ordinal)
            .ThenBy(static candidate => candidate.Name, StringComparer.Ordinal)];
        List<Candidate> result = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (Candidate candidate in sorted)
        {
            if (candidate.Content.Length == 0)
            {
                rejected.Add(new SeedRejection(candidate.Name, SeedRejectionReason.Empty));
            }
            else if (!seen.Add(candidate.Hash))
            {
                rejected.Add(new SeedRejection(candidate.Name, SeedRejectionReason.Duplicate));
            }
            else
            {
                result.Add(candidate);
            }
        }

        return result;
    }

    private Candidate Shrink(IFuzzTarget target, Candidate candidate, Oracle oracle)
    {
        string behaviour = candidate.Behaviour ?? Engine.RunInput(target, candidate.Content, oracle).Behaviour;

        bool SameBehaviour(ReadOnlySpan<byte> input)
        {
            FuzzExecution execution = Engine.RunInput(target, input, oracle);
            return !execution.Verdict.IsFailure && string.Equals(execution.Behaviour, behaviour, StringComparison.Ordinal);
        }

        var options = new MinimizerOptions { MaxExecutions = _options.MinimizeBudget, Oracle = _options.Oracle };
        MinimizationResult result = Minimizer.Minimize(candidate.Content, target.InputFormat, SameBehaviour, options);
        return result.Reproduced && result.MinimizedLength > 0 && result.MinimizedLength < candidate.Content.Length
            ? candidate.WithContent(result.Minimized.ToArray())
            : candidate;
    }

    private void Add(string name, SeedSourceKind kind, byte[] content)
    {
        _heldBytes += content.Length;
        _candidates.Add(new Candidate(name, kind, content, content.Length));
    }

    private void Reject(string name, SeedRejectionReason reason)
    {
        _rejected.Add(new SeedRejection(name, reason));
    }

    private sealed class Candidate(string name, SeedSourceKind kind, byte[] content, int originalLength, string? behaviour = null)
    {
        public string Name { get; } = name;

        public SeedSourceKind Kind { get; } = kind;

        public byte[] Content { get; } = content;

        public int OriginalLength { get; } = originalLength;

        /// <summary>Gets the behaviour signature of the content, or <see langword="null"/> before the target ran it.</summary>
        public string? Behaviour { get; } = behaviour;

        public string Hash { get; } = Convert.ToHexStringLower(SHA256.HashData(content));

        public Candidate WithBehaviour(string value)
        {
            return new Candidate(Name, Kind, Content, OriginalLength, value);
        }

        public Candidate WithContent(byte[] value)
        {
            return new Candidate(Name, Kind, value, OriginalLength, Behaviour);
        }
    }
}

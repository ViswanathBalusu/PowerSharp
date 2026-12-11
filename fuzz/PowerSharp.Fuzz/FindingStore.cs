// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;

namespace PowerSharp.Fuzz;

/// <summary>A finding as <see cref="FindingStore"/> keeps it on disk: the four files of a folder of SR-TST-006, read back.</summary>
/// <param name="Directory">The folder of the finding.</param>
/// <param name="Metadata">The content of <c>meta.json</c>.</param>
/// <param name="Signature">The signature read from <c>stack.txt</c>.</param>
/// <param name="Input">The content of <c>input.bin</c>.</param>
/// <param name="Minimized">The content of <c>minimized.bin</c>, or <see langword="null"/> when the finding is not minimized yet.</param>
public sealed record StoredFinding(string Directory, FindingMetadata Metadata, StackSignature Signature, ReadOnlyMemory<byte> Input, ReadOnlyMemory<byte>? Minimized)
{
    /// <summary>Gets the finding that is stored here, as the engine and the minimizer see it.</summary>
    /// <returns>The finding.</returns>
    public Finding ToFinding()
    {
        return new Finding
        {
            Target = Metadata.Target,
            Kind = Metadata.Kind,
            Signature = Signature,
            Message = Metadata.Message,
            Input = Input,
            Minimized = Minimized,
            Seed = Metadata.Seed,
            EngineName = Metadata.Engine,
            EngineVersion = Metadata.EngineVersion,
            FirstSeen = Metadata.FirstSeen,
            LastSeen = Metadata.LastSeen,
        };
    }
}

/// <summary>What <see cref="FindingStore.Add"/> did with a finding.</summary>
public enum FindingStoreAction
{
    /// <summary>The signature was new for the target: its folder was written.</summary>
    Created,

    /// <summary>The signature was known, and the folder changed: a smaller input or minimized input, or other times seen.</summary>
    Updated,

    /// <summary>The signature was known, and nothing in the folder would change.</summary>
    Unchanged,
}

/// <summary>The outcome of <see cref="FindingStore.Add"/>.</summary>
/// <param name="Action">What happened.</param>
/// <param name="Directory">The folder of the finding.</param>
public sealed record FindingStoreResult(FindingStoreAction Action, string Directory);

/// <summary>
/// The finding store (FR-TST-214, SR-TST-006): one folder <c>&lt;target&gt;/&lt;signature-hash&gt;/</c> per distinct stack signature below a root,
/// with <c>input.bin</c>, <c>minimized.bin</c>, <c>stack.txt</c> and <c>meta.json</c>. Findings with the same signature are de-duplicated:
/// the folder is written once, and a later finding with the same signature only changes it when it brings a smaller input (which takes its
/// seed and engine with it), a smaller minimized input, an earlier first sighting or a later last sighting.
/// </summary>
/// <remarks>
/// <para>
/// The store assumes one writer at a time. Each file is written to a temporary file and moved into place, and <c>meta.json</c> is written
/// last, so a reader never sees a half-written file; a folder without a valid <c>meta.json</c>, <c>stack.txt</c> and <c>input.bin</c> that
/// agree with its name is not a finding: <see cref="Load"/> skips it and <see cref="Add"/> writes it again.
/// </para>
/// <para>
/// "Smaller" is a total order, so the choice never depends on the order in which findings arrive: shorter first, then the lower bytes.
/// </para>
/// </remarks>
public sealed class FindingStore
{
    private const string TemporarySuffix = ".tmp";

    /// <summary>Initializes a new instance.</summary>
    /// <param name="root">The finding root; it is created by the first <see cref="Add"/>.</param>
    public FindingStore(string root)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        Root = Path.GetFullPath(root);
    }

    /// <summary>Gets the finding root as a full path.</summary>
    public string Root { get; }

    /// <summary>
    /// Merges findings of the same signature into one: the smaller input with its seed, engine and message, the smaller minimized input, the
    /// earliest first sighting and the latest last sighting.
    /// </summary>
    /// <param name="first">A finding.</param>
    /// <param name="second">Another finding of the same target and signature.</param>
    /// <returns>The merged finding.</returns>
    /// <exception cref="ArgumentException">The findings are of different targets or signatures.</exception>
    public static Finding Merge(Finding first, Finding second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        if (!string.Equals(first.Target, second.Target, StringComparison.Ordinal) || !string.Equals(first.Signature.Hash, second.Signature.Hash, StringComparison.Ordinal))
        {
            throw new ArgumentException("Only findings of one target and one signature can be merged.", nameof(second));
        }

        Finding chosen = Compare(second.Input.Span, first.Input.Span) < 0 ? second : first;
        ReadOnlyMemory<byte>? minimized = first.Minimized;
        if (second.Minimized is { } other && (minimized is not { } current || Compare(other.Span, current.Span) < 0))
        {
            minimized = other;
        }

        return chosen with
        {
            Minimized = minimized,
            FirstSeen = first.FirstSeen <= second.FirstSeen ? first.FirstSeen : second.FirstSeen,
            LastSeen = first.LastSeen >= second.LastSeen ? first.LastSeen : second.LastSeen,
        };
    }

    /// <summary>De-duplicates findings by target and signature, merging each group with <see cref="Merge"/>.</summary>
    /// <param name="findings">The findings.</param>
    /// <returns>One finding per target and signature, in the order in which each signature first appears.</returns>
    public static IReadOnlyList<Finding> Deduplicate(IEnumerable<Finding> findings)
    {
        ArgumentNullException.ThrowIfNull(findings);
        List<Finding> result = [];
        Dictionary<string, int> index = new(StringComparer.Ordinal);
        foreach (Finding finding in findings)
        {
            string key = FindingLayout.RelativeDirectory(finding.Target, finding.Signature);
            if (index.TryGetValue(key, out int position))
            {
                result[position] = Merge(result[position], finding);
            }
            else
            {
                index.Add(key, result.Count);
                result.Add(finding);
            }
        }

        return result;
    }

    /// <summary>Stores a finding, or merges it into the folder of its signature.</summary>
    /// <param name="finding">The finding.</param>
    /// <returns>What happened and where.</returns>
    public FindingStoreResult Add(Finding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        string directory = FindingLayout.GetDirectory(Root, finding.Target, finding.Signature);
        StoredFinding? existing = TryLoad(directory);
        Finding merged = existing is null ? finding : Merge(existing.ToFinding(), finding);
        FindingStoreAction action = FindingStoreAction.Created;
        if (existing is not null)
        {
            bool same = existing.Input.Span.SequenceEqual(merged.Input.Span)
                && SameMinimized(existing.Minimized, merged.Minimized)
                && existing.Metadata == merged.ToMetadata();
            if (same)
            {
                return new FindingStoreResult(FindingStoreAction.Unchanged, directory);
            }

            action = FindingStoreAction.Updated;
        }

        Write(directory, merged);
        return new FindingStoreResult(action, directory);
    }

    /// <summary>Records the minimized input of a stored finding (<c>minimized.bin</c>), keeping a smaller one that is already there.</summary>
    /// <param name="finding">The stored finding.</param>
    /// <param name="minimized">The minimized input.</param>
    /// <returns>The finding as stored after the call.</returns>
    /// <exception cref="InvalidOperationException">The finding is not stored in this store any more.</exception>
    public StoredFinding SetMinimized(StoredFinding finding, ReadOnlyMemory<byte> minimized)
    {
        ArgumentNullException.ThrowIfNull(finding);
        string directory = FindingLayout.GetDirectory(Root, finding.Metadata.Target, finding.Signature);
        StoredFinding current = TryLoad(directory) ?? throw new InvalidOperationException("The finding is not stored in " + Root + ".");
        Finding merged = Merge(current.ToFinding(), current.ToFinding() with { Minimized = minimized });
        Write(directory, merged);
        return TryLoad(directory) ?? throw new InvalidOperationException("The finding could not be read back from " + directory + ".");
    }

    /// <summary>Reads the stored findings.</summary>
    /// <param name="target">Only the findings of this target, or <see langword="null"/> for all.</param>
    /// <returns>The findings in ordinal order of target and signature hash. Folders that are not findings are left out.</returns>
    public IReadOnlyList<StoredFinding> Load(string? target = null)
    {
        List<StoredFinding> result = [];
        if (!Directory.Exists(Root))
        {
            return result;
        }

        foreach (string targetDirectory in Directory.GetDirectories(Root).Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileName(targetDirectory);
            if (!IsValidTargetName(name) || (target is not null && !string.Equals(name, target, StringComparison.Ordinal)))
            {
                continue;
            }

            foreach (string findingDirectory in Directory.GetDirectories(targetDirectory).Order(StringComparer.Ordinal))
            {
                if (IsSignatureHash(Path.GetFileName(findingDirectory)) && TryLoad(findingDirectory) is { } stored)
                {
                    result.Add(stored);
                }
            }
        }

        return result;
    }

    /// <summary>Reads one stored finding.</summary>
    /// <param name="target">The target.</param>
    /// <param name="signature">The signature.</param>
    /// <returns>The finding, or <see langword="null"/> when none is stored.</returns>
    public StoredFinding? TryLoad(string target, StackSignature signature)
    {
        return TryLoad(FindingLayout.GetDirectory(Root, target, signature));
    }

    private static bool SameMinimized(ReadOnlyMemory<byte>? left, ReadOnlyMemory<byte>? right)
    {
        return left is null || right is null ? left is null && right is null : left.Value.Span.SequenceEqual(right.Value.Span);
    }

    private static int Compare(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
    {
        return left.Length != right.Length ? left.Length.CompareTo(right.Length) : left.SequenceCompareTo(right);
    }

    private static bool IsValidTargetName(string name)
    {
        try
        {
            _ = FindingLayout.ValidateTargetName(name);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static bool IsSignatureHash(string name)
    {
        return name.Length == StackSignature.HashLength && name.All(static c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f'));
    }

    private static StoredFinding? TryLoad(string directory)
    {
        string metadataPath = Path.Combine(directory, FindingLayout.MetadataFileName);
        string stackPath = Path.Combine(directory, FindingLayout.StackFileName);
        string inputPath = Path.Combine(directory, FindingLayout.InputFileName);
        if (!File.Exists(metadataPath) || !File.Exists(stackPath) || !File.Exists(inputPath))
        {
            return null;
        }

        try
        {
            var metadata = FindingMetadata.Parse(File.ReadAllText(metadataPath, Encoding.UTF8));
            var signature = StackSignature.Parse(File.ReadAllText(stackPath, Encoding.UTF8));
            string hash = Path.GetFileName(directory);
            string target = Path.GetFileName(Path.GetDirectoryName(directory) ?? string.Empty);
            if (!string.Equals(signature.Hash, hash, StringComparison.Ordinal)
                || !string.Equals(metadata.Signature, hash, StringComparison.Ordinal)
                || !string.Equals(metadata.Target, target, StringComparison.Ordinal)
                || signature.Kind != metadata.Kind)
            {
                return null;
            }

            string minimizedPath = Path.Combine(directory, FindingLayout.MinimizedFileName);
            // Not "cond ? bytes : null": a null array converts to a present, empty ReadOnlyMemory.
            ReadOnlyMemory<byte>? minimized = null;
            if (File.Exists(minimizedPath))
            {
                minimized = File.ReadAllBytes(minimizedPath);
            }

            return new StoredFinding(directory, metadata, signature, File.ReadAllBytes(inputPath), minimized);
        }
        catch (Exception exception) when (exception is FormatException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;
        }
    }

    private static void Write(string directory, Finding finding)
    {
        _ = Directory.CreateDirectory(directory);
        WriteFile(Path.Combine(directory, FindingLayout.InputFileName), finding.Input.Span);
        string minimizedPath = Path.Combine(directory, FindingLayout.MinimizedFileName);
        if (finding.Minimized is { } minimized)
        {
            WriteFile(minimizedPath, minimized.Span);
        }
        else if (File.Exists(minimizedPath))
        {
            File.Delete(minimizedPath);
        }

        WriteFile(Path.Combine(directory, FindingLayout.StackFileName), Encoding.UTF8.GetBytes(finding.Signature.Text));
        WriteFile(Path.Combine(directory, FindingLayout.MetadataFileName), Encoding.UTF8.GetBytes(finding.ToMetadata().ToJson()));
    }

    private static void WriteFile(string path, ReadOnlySpan<byte> content)
    {
        string temporary = string.Create(CultureInfo.InvariantCulture, $"{path}.{Environment.ProcessId}{TemporarySuffix}");
        File.WriteAllBytes(temporary, content.ToArray());
        File.Move(temporary, path, overwrite: true);
    }
}

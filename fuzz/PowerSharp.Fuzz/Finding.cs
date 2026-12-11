// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PowerSharp.Fuzz;

/// <summary>The kinds of failure that the oracle reports (FR-TST-213 and the worker faults of FR-TST-217), most severe first.</summary>
public enum FindingKind
{
    /// <summary>The worker process ended abnormally while it ran the input.</summary>
    WorkerCrash,

    /// <summary>The worker process ended with a stack overflow.</summary>
    StackOverflow,

    /// <summary>A debug assertion failed.</summary>
    DebugAssertion,

    /// <summary>An exception other than the accepted ones: not a <c>PowerSharpException</c>, not a cancellation, not a documented argument exception.</summary>
    UnexpectedException,

    /// <summary>The run exceeded the memory budget.</summary>
    MemoryBudgetExceeded,

    /// <summary>The run exceeded the per-input time budget.</summary>
    TimeBudgetExceeded,

    /// <summary>A repeated run of the same input gave a different result although the target asked for a determinism check.</summary>
    DeterminismDifference,
}

/// <summary>
/// A failing input as the harness reports it: what failed, how to recognize it again and how to reproduce it (FR-TST-214).
/// The findings of one signature of one target are stored in one folder (<see cref="FindingLayout"/>, SR-TST-006).
/// </summary>
public sealed record Finding
{
    private readonly string _target = string.Empty;

    /// <summary>Gets the name of the fuzz target that ran the input; a safe file name (<see cref="FindingLayout.ValidateTargetName"/>).</summary>
    public required string Target
    {
        get => _target;
        init => _target = FindingLayout.ValidateTargetName(value);
    }

    /// <summary>Gets the kind of failure.</summary>
    public required FindingKind Kind { get; init; }

    /// <summary>Gets the normalized stack signature that identifies the finding for de-duplication.</summary>
    public required StackSignature Signature { get; init; }

    /// <summary>Gets a one-line description of the failure.</summary>
    public required string Message { get; init; }

    /// <summary>Gets the input that caused the failure, as the engine produced it.</summary>
    public required ReadOnlyMemory<byte> Input { get; init; }

    /// <summary>Gets the minimized input that still fails with the same signature, or <see langword="null"/> before the minimizer ran (T36.06.07).</summary>
    public ReadOnlyMemory<byte>? Minimized { get; init; }

    /// <summary>Gets the seed of the random generator of the run that found the input, so that the run can be repeated.</summary>
    public required long Seed { get; init; }

    /// <summary>Gets the name of the engine that found the input (the in-house engine or a SharpFuzz backend).</summary>
    public required string EngineName { get; init; }

    /// <summary>Gets the version of the engine.</summary>
    public required string EngineVersion { get; init; }

    /// <summary>Gets when the finding was first made.</summary>
    public required DateTimeOffset FirstSeen { get; init; }

    /// <summary>Gets when the finding was last made again.</summary>
    public required DateTimeOffset LastSeen { get; init; }

    /// <summary>Gets the folder of the finding below the finding root: <c>&lt;target&gt;/&lt;signature-hash&gt;</c>, with forward slashes.</summary>
    public string RelativeDirectory => FindingLayout.RelativeDirectory(Target, Signature);

    /// <summary>Builds the finding for a violation that the oracle reported.</summary>
    /// <param name="target">The name of the fuzz target.</param>
    /// <param name="violation">The violation.</param>
    /// <param name="input">The input of the run.</param>
    /// <param name="seed">The seed of the run.</param>
    /// <param name="engineName">The engine name.</param>
    /// <param name="engineVersion">The engine version.</param>
    /// <param name="seen">When the run happened; it becomes <see cref="FirstSeen"/> and <see cref="LastSeen"/>.</param>
    /// <returns>The finding.</returns>
    public static Finding Create(string target, OracleViolation violation, ReadOnlySpan<byte> input, long seed, string engineName, string engineVersion, DateTimeOffset seen)
    {
        ArgumentNullException.ThrowIfNull(violation);
        return new Finding
        {
            Target = target,
            Kind = violation.Kind,
            Signature = violation.Signature,
            Message = violation.Message,
            Input = input.ToArray(),
            Seed = seed,
            EngineName = engineName,
            EngineVersion = engineVersion,
            FirstSeen = seen,
            LastSeen = seen,
        };
    }

    /// <summary>Gets the content of <c>meta.json</c> for this finding.</summary>
    /// <returns>The metadata.</returns>
    public FindingMetadata ToMetadata()
    {
        return new FindingMetadata(Target, Kind, Signature.Hash, Signature.ExceptionType, EngineName, EngineVersion, Seed, FirstSeen, LastSeen, Message);
    }
}

/// <summary>
/// The storage layout of fuzz findings (SR-TST-006): <c>&lt;target&gt;/&lt;signature-hash&gt;/</c> below the finding root, holding
/// <c>input.bin</c>, <c>minimized.bin</c>, <c>stack.txt</c> and <c>meta.json</c>.
/// </summary>
public static class FindingLayout
{
    /// <summary>The input that caused the failure.</summary>
    public const string InputFileName = "input.bin";

    /// <summary>The minimized input.</summary>
    public const string MinimizedFileName = "minimized.bin";

    /// <summary>The text of the stack signature (<see cref="StackSignature.Text"/>).</summary>
    public const string StackFileName = "stack.txt";

    /// <summary>The metadata (<see cref="FindingMetadata"/>).</summary>
    public const string MetadataFileName = "meta.json";

    /// <summary>The names of the four files of a finding folder, in the order of SR-TST-006.</summary>
    public static IReadOnlyList<string> FileNames { get; } = [InputFileName, MinimizedFileName, StackFileName, MetadataFileName];

    /// <summary>
    /// Checks that a target name is usable as a folder name: ASCII letters and digits, dot, underscore and hyphen, starting with a letter or
    /// digit, at most 100 characters. A name from a target is never trusted to be a path.
    /// </summary>
    /// <param name="target">The target name.</param>
    /// <returns><paramref name="target"/>.</returns>
    /// <exception cref="ArgumentException">The name is not usable.</exception>
    public static string ValidateTargetName(string target)
    {
        ArgumentNullException.ThrowIfNull(target);
        bool valid = target.Length is > 0 and <= 100 && char.IsAsciiLetterOrDigit(target[0]);
        for (int i = 0; valid && i < target.Length; i++)
        {
            valid = char.IsAsciiLetterOrDigit(target[i]) || target[i] is '.' or '_' or '-';
        }

        return valid
            ? target
            : throw new ArgumentException("A fuzz target name must start with an ASCII letter or digit and contain only ASCII letters, digits, '.', '_' and '-' (at most 100 characters).", nameof(target));
    }

    /// <summary>Gets the folder of a finding relative to the finding root, with forward slashes: <c>&lt;target&gt;/&lt;signature-hash&gt;</c>.</summary>
    /// <param name="target">The target name.</param>
    /// <param name="signature">The signature of the finding.</param>
    /// <returns>The relative folder.</returns>
    /// <exception cref="ArgumentException">The target name is not usable as a folder name.</exception>
    public static string RelativeDirectory(string target, StackSignature signature)
    {
        ArgumentNullException.ThrowIfNull(signature);
        return string.Concat(ValidateTargetName(target), "/", signature.Hash);
    }

    /// <summary>Gets the folder of a finding below a finding root, with the separators of the platform.</summary>
    /// <param name="root">The finding root.</param>
    /// <param name="target">The target name.</param>
    /// <param name="signature">The signature of the finding.</param>
    /// <returns>The folder path.</returns>
    /// <exception cref="ArgumentException">The target name is not usable as a folder name.</exception>
    public static string GetDirectory(string root, string target, StackSignature signature)
    {
        ArgumentException.ThrowIfNullOrEmpty(root);
        ArgumentNullException.ThrowIfNull(signature);
        return Path.Combine(root, ValidateTargetName(target), signature.Hash);
    }
}

/// <summary>The content of <c>meta.json</c> (SR-TST-006): target, engine and version, seed, first and last seen, plus what identifies the finding.</summary>
/// <param name="Target">The fuzz target.</param>
/// <param name="Kind">The kind of failure.</param>
/// <param name="Signature">The signature hash, which is also the folder name.</param>
/// <param name="ExceptionType">The normalized exception type, or <see langword="null"/>.</param>
/// <param name="Engine">The engine name.</param>
/// <param name="EngineVersion">The engine version.</param>
/// <param name="Seed">The seed of the run.</param>
/// <param name="FirstSeen">When the finding was first made.</param>
/// <param name="LastSeen">When the finding was last made again.</param>
/// <param name="Message">A one-line description, cut to <see cref="MaxMessageLength"/> characters.</param>
public sealed record FindingMetadata(
    string Target,
    FindingKind Kind,
    string Signature,
    string? ExceptionType,
    string Engine,
    string EngineVersion,
    long Seed,
    DateTimeOffset FirstSeen,
    DateTimeOffset LastSeen,
    string Message)
{
    /// <summary>The version of the layout of <c>meta.json</c>.</summary>
    public const int SchemaVersion = 1;

    /// <summary>The longest message that <c>meta.json</c> keeps.</summary>
    public const int MaxMessageLength = 512;

    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'";

    /// <summary>
    /// Writes the JSON text of <c>meta.json</c>: indented, <c>\n</c> line ends, a final line end, property order fixed, times in UTC with
    /// seven fractional digits, so the same finding always gives the same bytes.
    /// </summary>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        using MemoryStream stream = new();
        using (Utf8JsonWriter writer = new(stream, new JsonWriterOptions { Indented = true, NewLine = "\n" }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schema", SchemaVersion);
            writer.WriteString("target", Target);
            writer.WriteString("kind", Kind.ToString());
            writer.WriteString("signature", Signature);
            if (ExceptionType is null)
            {
                writer.WriteNull("exception");
            }
            else
            {
                writer.WriteString("exception", ExceptionType);
            }

            writer.WriteString("engine", Engine);
            writer.WriteString("engineVersion", EngineVersion);
            writer.WriteNumber("seed", Seed);
            writer.WriteString("firstSeen", FirstSeen.ToUniversalTime().ToString(TimeFormat, CultureInfo.InvariantCulture));
            writer.WriteString("lastSeen", LastSeen.ToUniversalTime().ToString(TimeFormat, CultureInfo.InvariantCulture));
            writer.WriteString("message", Message.Length <= MaxMessageLength ? Message : Message[..MaxMessageLength]);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    /// <summary>Reads the text that <see cref="ToJson"/> wrote.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The metadata.</returns>
    /// <exception cref="FormatException">The text is not valid JSON, has another schema version, or lacks or mistypes a property.</exception>
    public static FindingMetadata Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || root.GetProperty("schema").GetInt32() != SchemaVersion)
            {
                throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"meta.json must be an object with schema {SchemaVersion}."));
            }

            string kindText = RequireString(root, "kind");
            if (!Enum.TryParse(kindText, ignoreCase: false, out FindingKind kind) || !Enum.IsDefined(kind))
            {
                throw new FormatException($"meta.json names the unknown kind '{kindText}'.");
            }

            JsonElement exceptionType = root.GetProperty("exception");
            return new FindingMetadata(
                RequireString(root, "target"),
                kind,
                RequireString(root, "signature"),
                exceptionType.ValueKind == JsonValueKind.Null ? null : exceptionType.GetString(),
                RequireString(root, "engine"),
                RequireString(root, "engineVersion"),
                root.GetProperty("seed").GetInt64(),
                ParseTime(RequireString(root, "firstSeen")),
                ParseTime(RequireString(root, "lastSeen")),
                RequireString(root, "message"));
        }
        catch (Exception failure) when (failure is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new FormatException("meta.json is not valid: " + failure.Message, failure);
        }
    }

    private static string RequireString(JsonElement root, string name)
    {
        return root.GetProperty(name).GetString() ?? throw new FormatException($"meta.json property '{name}' must be a string.");
    }

    private static DateTimeOffset ParseTime(string text)
    {
        return DateTimeOffset.ParseExact(text, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);
    }
}

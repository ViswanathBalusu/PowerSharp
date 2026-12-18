// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Conversion;

/// <summary>
/// How a conversion changed a value that the target format cannot hold exactly (spec 22 section 3.3, FR-PPT-350): the kind of a
/// <see cref="ConversionLoss"/>.
/// </summary>
/// <remarks>The JSON token of a member is its camelCase name.</remarks>
[JsonConverter(typeof(JsonStringEnumConverter<ConversionLossKind>))]
public enum ConversionLossKind
{
    /// <summary>The value was left out. The JSON token is <c>dropped</c>.</summary>
    [JsonStringEnumMemberName("dropped")]
    Dropped = 0,

    /// <summary>The value was replaced by the nearest value that the target can hold. The JSON token is <c>approximated</c>.</summary>
    [JsonStringEnumMemberName("approximated")]
    Approximated = 1,

    /// <summary>A structure was replaced by a simpler one that looks the same, for example a table style by direct formatting. The JSON token is <c>flattened</c>.</summary>
    [JsonStringEnumMemberName("flattened")]
    Flattened = 2,

    /// <summary>An editable element was replaced by a picture of it. The JSON token is <c>rasterized</c>.</summary>
    [JsonStringEnumMemberName("rasterized")]
    Rasterized = 3,

    /// <summary>Embedded content became a link to external content. The JSON token is <c>linked</c>.</summary>
    [JsonStringEnumMemberName("linked")]
    Linked = 4,

    /// <summary>A value outside the range of the target was moved to the nearest end of the range. The JSON token is <c>clamped</c>.</summary>
    [JsonStringEnumMemberName("clamped")]
    Clamped = 5,
}

/// <summary>
/// How much a <see cref="ConversionLoss"/> matters to a reader of the converted document (spec 22 section 3.3): the severity of a loss, which is
/// a different scale from the severity of the diagnostic that reports it.
/// </summary>
/// <remarks>The members are in ascending order of severity, so a larger value is the more serious loss. The JSON token of a member is its camelCase name.</remarks>
[JsonConverter(typeof(JsonStringEnumConverter<LossSeverity>))]
public enum LossSeverity
{
    /// <summary>The target looks and behaves the same; the report only records how the value was written. The JSON token is <c>info</c>.</summary>
    [JsonStringEnumMemberName("info")]
    Info = 0,

    /// <summary>A small visual difference that most readers do not notice. The JSON token is <c>minor</c>.</summary>
    [JsonStringEnumMemberName("minor")]
    Minor = 1,

    /// <summary>A difference that a reader sees, but the content and its meaning remain. The JSON token is <c>major</c>.</summary>
    [JsonStringEnumMemberName("major")]
    Major = 2,

    /// <summary>Content or behaviour that cannot be recovered from the converted document is gone. The JSON token is <c>dataLoss</c>.</summary>
    [JsonStringEnumMemberName("dataLoss")]
    DataLoss = 3,
}

/// <summary>
/// What a conversion does when the target format cannot hold a value exactly (spec 22 section 3.3, FR-PPT-351), shared by the PPT and the ODP
/// writers.
/// </summary>
public enum ConversionLossPolicy
{
    /// <summary>Write the nearest value that the target can hold and report the loss. This is the default.</summary>
    ApproximateAndReport = 0,

    /// <summary>Leave out what cannot be held exactly instead of approximating it, and report the loss.</summary>
    DropAndReport = 1,

    /// <summary>Raise <c>FeatureNotSupportedException</c> for the first planned loss and write nothing.</summary>
    Fail = 2,
}

/// <summary>
/// One lossy mapping of a conversion, aggregated per code and feature (spec 22 section 3.3, FR-PPT-350, IR-PPT-002): what changed, how badly,
/// where it first happened, how often, and what was written instead.
/// </summary>
/// <remarks>
/// <para>
/// A report holds one loss per (<see cref="Code"/>, <see cref="Feature"/>) pair; <see cref="Occurrences"/> counts how many elements the pair
/// affected and <see cref="Target"/> is the first of them. The record is immutable and has value semantics; the constructor and the
/// <see langword="init"/> accessors check their values, so a loss that exists is always well formed.
/// </para>
/// <para>The loss holds no file path, user name or document text, so a report can be logged and shared.</para>
/// </remarks>
/// <param name="Code">The code of the diagnostic that reports the loss, for example <c>PS2241</c>; a diagnostic code (<c>PS</c> prefix), not an operation error or a lint rule.</param>
/// <param name="Kind">How the value was changed.</param>
/// <param name="Severity">How much the change matters.</param>
/// <param name="Feature">The stable feature key, for example <c>effect.glow</c>, <c>smartArt</c> or <c>media.video</c>; never empty.</param>
/// <param name="Target">The first element that is affected, or <see langword="null"/> when the loss is not tied to an element.</param>
/// <param name="Occurrences">How many elements are affected; at least 1.</param>
/// <param name="Action">What was written instead, as one short English phrase, for example <c>written as a picture</c> or <c>omitted</c>.</param>
public sealed record ConversionLoss(
    string Code,
    ConversionLossKind Kind,
    LossSeverity Severity,
    string Feature,
    ElementRef? Target,
    int Occurrences,
    string Action)
{
    private readonly string _code = CheckCode(Code, nameof(Code));
    private readonly ConversionLossKind _kind = CheckKind(Kind, nameof(Kind));
    private readonly LossSeverity _severity = CheckSeverity(Severity, nameof(Severity));
    private readonly string _feature = CheckText(Feature, nameof(Feature));
    private readonly int _occurrences = CheckOccurrences(Occurrences, nameof(Occurrences));
    private readonly string _action = CheckAction(Action, nameof(Action));

    /// <summary>Gets the code of the diagnostic that reports the loss, in canonical form, for example <c>PS2241</c>.</summary>
    /// <exception cref="ArgumentNullException">The value being set is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value being set is not a diagnostic code.</exception>
    public string Code
    {
        get => _code;
        init => _code = CheckCode(value, nameof(Code));
    }

    /// <summary>Gets how the value was changed.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value being set is not a member of <see cref="ConversionLossKind"/>.</exception>
    public ConversionLossKind Kind
    {
        get => _kind;
        init => _kind = CheckKind(value, nameof(Kind));
    }

    /// <summary>Gets how much the change matters.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value being set is not a member of <see cref="LossSeverity"/>.</exception>
    public LossSeverity Severity
    {
        get => _severity;
        init => _severity = CheckSeverity(value, nameof(Severity));
    }

    /// <summary>Gets the stable feature key, for example <c>effect.glow</c>.</summary>
    /// <exception cref="ArgumentNullException">The value being set is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value being set is empty.</exception>
    public string Feature
    {
        get => _feature;
        init => _feature = CheckText(value, nameof(Feature));
    }

    /// <summary>
    /// Gets the first element that is affected, or <see langword="null"/> when the loss is not tied to an element. The property is declared
    /// here, not synthesized, so that the JSON contract writes it in the order of the record.
    /// </summary>
    public ElementRef? Target { get; init; } = Target;

    /// <summary>Gets how many elements are affected.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value being set is less than 1.</exception>
    public int Occurrences
    {
        get => _occurrences;
        init => _occurrences = CheckOccurrences(value, nameof(Occurrences));
    }

    /// <summary>Gets what was written instead.</summary>
    /// <exception cref="ArgumentNullException">The value being set is <see langword="null"/>.</exception>
    public string Action
    {
        get => _action;
        init => _action = CheckAction(value, nameof(Action));
    }

    private static string CheckCode(string code, string name)
    {
        ArgumentNullException.ThrowIfNull(code, name);
        if (!DiagnosticCode.TryParse(code.AsSpan(), out DiagnosticCode parsed) || parsed.Kind != DiagnosticCodeKind.Diagnostic)
        {
            throw new ArgumentException("The code of a loss must be a diagnostic code such as PS2241.", name);
        }

        return parsed.Value;
    }

    private static ConversionLossKind CheckKind(ConversionLossKind kind, string name)
    {
        return Enum.IsDefined(kind) ? kind : throw new ArgumentOutOfRangeException(name, kind, "The kind of a loss is not a defined value.");
    }

    private static LossSeverity CheckSeverity(LossSeverity severity, string name)
    {
        return Enum.IsDefined(severity) ? severity : throw new ArgumentOutOfRangeException(name, severity, "The severity of a loss is not a defined value.");
    }

    private static string CheckText(string value, string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(value, name);
        return value;
    }

    private static int CheckOccurrences(int occurrences, string name)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(occurrences, 1, name);
        return occurrences;
    }

    private static string CheckAction(string action, string name)
    {
        ArgumentNullException.ThrowIfNull(action, name);
        return action;
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The generic operation error codes of spec 38 (<c>PSA38xx</c>, section 7) and the registry entries of every <c>PSA</c> code
/// (FR-AIX-141): name, message template, default hint and documentation link, read from the agent catalog <c>codes.json</c>
/// (<see cref="CodeCatalog"/>), which the registry tool generates from <c>eng/diagnostics/registry.json</c>.
/// </summary>
/// <remarks>
/// <para>
/// The operations engine writes the messages of the errors it makes itself (<see cref="StaleRead"/>, <see cref="InternalError"/>)
/// from the template of the code, followed by what is specific to the error, and gives every <see cref="OpError"/> without a hint of its
/// own the default hint of its code. Area chapters register their codes (<c>PSA</c> and the chapter number) in the same registry.
/// </para>
/// <para>The members are safe to use from any thread.</para>
/// </remarks>
public static class PsaCodes
{
    /// <summary>
    /// The batch was made against a version of the deck that is no longer current (<c>ifMatchVersion</c>, section 6.4); the registry
    /// names the code <c>StaleVersion</c>.
    /// </summary>
    public const string StaleRead = "PSA3801";

    /// <summary>An <c>expectText</c> or <c>expectValue</c> guard does not match the actual value (section 6.4).</summary>
    public const string GuardMismatch = "PSA3802";

    /// <summary>The target ref does not exist.</summary>
    public const string UnknownTarget = "PSA3803";

    /// <summary>The target ref has the wrong kind for the operation.</summary>
    public const string WrongTargetKind = "PSA3804";

    /// <summary>The operation does not match its schema: unknown or missing member, wrong JSON type, malformed value.</summary>
    public const string SchemaViolation = "PSA3805";

    /// <summary>A value is out of range.</summary>
    public const string ValueOutOfRange = "PSA3806";

    /// <summary>The <c>op</c> names no registered operation (FR-AIX-132).</summary>
    public const string UnknownOperation = "PSA3807";

    /// <summary>The request has more operations or more bytes than its limits allow (FR-AIX-138).</summary>
    public const string RequestTooLarge = "PSA3808";

    /// <summary>An unexpected exception occurred while an operation was validated or applied, and its changes were rolled back (FR-AIX-139).</summary>
    public const string InternalError = "PSA3809";

    /// <summary>A batch-local alias is invalid, unknown or declared twice (FR-AIX-137).</summary>
    public const string InvalidAlias = "PSA3810";

    /// <summary>Looks up the registry entry of an operation error code.</summary>
    /// <param name="code">The code, <c>PSA</c> and four digits, such as <c>PSA3801</c>.</param>
    /// <param name="info">The entry, or <see langword="null"/> when <paramref name="code"/> is not a registered operation error code.</param>
    /// <returns><see langword="true"/> when the code is a registered <c>PSA</c> code.</returns>
    /// <exception cref="InvalidOperationException">The embedded catalog cannot be read (a defect of the build).</exception>
    public static bool TryGet(string? code, [NotNullWhen(true)] out CodeInfo? info)
    {
        info = null;
        return DiagnosticCode.TryParse(code, null, out DiagnosticCode parsed)
            && parsed.Kind == DiagnosticCodeKind.OperationError
            && CodeCatalog.TryGet(parsed, out info);
    }

    /// <summary>Returns the registry entry of an operation error code.</summary>
    /// <param name="code">The code, such as <c>PSA3801</c>.</param>
    /// <returns>The entry: name, message template, default hint (<see cref="CodeInfo.Remediation"/>) and documentation link.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="code"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="code"/> is not a registered <c>PSA</c> code.</exception>
    /// <exception cref="InvalidOperationException">The embedded catalog cannot be read (a defect of the build).</exception>
    public static CodeInfo Get(string code)
    {
        ArgumentNullException.ThrowIfNull(code);
        if (TryGet(code, out CodeInfo? info))
        {
            return info;
        }

        throw new ArgumentException("The code '" + MessageText.Sanitize(code) + "' is not a registered operation error code (PSA and four digits).", nameof(code));
    }

    /// <summary>Returns the default hint of a code: its remediation in the registry, or <see langword="null"/> when it has none or is not registered.</summary>
    /// <param name="code">The code.</param>
    /// <returns>The hint, or <see langword="null"/>.</returns>
    internal static string? DefaultHint(string code)
    {
        return TryGet(code, out CodeInfo? info) && info.Remediation.Length > 0 ? info.Remediation : null;
    }

    /// <summary>
    /// Writes a message from the template of a registered code (FR-AIX-141): each <c>{name}</c> placeholder is replaced by the value given
    /// for it, sanitized and truncated (FR-DIA-007), then <paramref name="detail"/> follows after a space.
    /// </summary>
    /// <param name="code">A registered <c>PSA</c> code.</param>
    /// <param name="detail">What is specific to this error, written by the engine; <see langword="null"/> for none.</param>
    /// <param name="arguments">The values of the placeholders, by name; a placeholder without a value stays as it is.</param>
    /// <returns>The message.</returns>
    /// <exception cref="ArgumentException"><paramref name="code"/> is not a registered <c>PSA</c> code.</exception>
    internal static string Format(string code, string? detail, params ReadOnlySpan<(string Name, string Value)> arguments)
    {
        string template = Get(code).MessageTemplate;
        var builder = new StringBuilder(template.Length + (detail?.Length ?? 0) + 1);
        int i = 0;
        while (i < template.Length)
        {
            int open = template.IndexOf('{', i);
            int close = open < 0 ? -1 : template.IndexOf('}', open + 1);
            if (close < 0)
            {
                _ = builder.Append(template, i, template.Length - i);
                break;
            }

            _ = builder.Append(template, i, open - i);
            ReadOnlySpan<char> name = template.AsSpan(open + 1, close - open - 1);
            string? value = null;
            foreach ((string Name, string Value) argument in arguments)
            {
                if (name.SequenceEqual(argument.Name))
                {
                    value = argument.Value;
                    break;
                }
            }

            _ = value is null ? builder.Append(template, open, close - open + 1) : builder.Append(MessageText.Sanitize(value));
            i = close + 1;
        }

        if (!string.IsNullOrEmpty(detail))
        {
            _ = builder.Append(' ').Append(detail);
        }

        return builder.ToString();
    }
}

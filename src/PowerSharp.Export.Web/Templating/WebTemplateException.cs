// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Web.Templating;

/// <summary>
/// The exception thrown when a template does not compile (<c>PS3015</c>, FR-WEB-203), when a render fails (<c>PS3014</c>: a value that
/// <c>{{{path}}}</c> does not accept, a missing partial or template, a strict-mode miss), or when a template, a render or an output file exceeds a
/// limit of <see cref="WebTemplateLimits"/> (<c>PS3016</c>, FR-WEB-206).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="PowerSharpException.Code"/> is the code of the diagnostic that the pipeline reported before it threw (FR-DIA-112). The exception names
/// the template and, when it knows where, the one-based line and column of the tag that failed; <see cref="PowerSharpException.Location"/> carries
/// the same three facts. The message quotes paths and names of the template and never a value of the model.
/// </para>
/// <para>
/// A custom <see cref="IWebTemplateEngine"/> reports a compile error by throwing this exception with <c>PS3015</c>; the pipeline lets it pass.
/// </para>
/// </remarks>
public sealed class WebTemplateException : PowerSharpException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="code">The registered code of the failure: <c>PS3014</c>, <c>PS3015</c> or <c>PS3016</c>. It must not be <c>default</c>.</param>
    /// <param name="message">The message that describes the failure, on one line. Text from a document must already be sanitized with <see cref="MessageText"/>.</param>
    /// <param name="templateKey">The key of the template that failed.</param>
    /// <param name="line">The one-based line of the tag that failed, or 0 when it is not known.</param>
    /// <param name="column">The one-based column of the tag that failed, or 0 when it is not known.</param>
    /// <param name="innerException">The exception that caused this one, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="code"/> is <c>default(DiagnosticCode)</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> or <paramref name="templateKey"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="line"/> or <paramref name="column"/> is negative.</exception>
    public WebTemplateException(DiagnosticCode code, string message, string templateKey, int line = 0, int column = 0, Exception? innerException = null)
        : base(code, message, LocationOf(templateKey, line, column), innerException)
    {
        TemplateKey = templateKey;
        Line = line;
        Column = column;
    }

    /// <summary>Gets the key of the template that failed, as it was registered.</summary>
    public string TemplateKey { get; }

    /// <summary>Gets the one-based line of the tag that failed, or 0 when the failure belongs to no tag (for example a missing template or an output limit).</summary>
    public int Line { get; }

    /// <summary>Gets the one-based column of the tag that failed, or 0 when the failure belongs to no tag.</summary>
    public int Column { get; }

    /// <summary>Reports a compile error through the reporter and throws it (FR-WEB-203).</summary>
    /// <param name="reporter">The reporter, or <see langword="null"/> to report to nothing.</param>
    /// <param name="error">The error of the parser or the analysis.</param>
    /// <exception cref="WebTemplateException">Always, after the diagnostic was reported.</exception>
    [DoesNotReturn]
    internal static void ThrowCompile(DiagnosticsReporter? reporter, TemplateSyntaxError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        Throw(reporter, error.Descriptor, error.Key, error.Line, error.Column, error.Message);
    }

    /// <summary>Reports a render error through the reporter and throws it.</summary>
    /// <param name="reporter">The reporter, or <see langword="null"/> to report to nothing.</param>
    /// <param name="error">The error of the renderer.</param>
    /// <exception cref="WebTemplateException">Always, after the diagnostic was reported.</exception>
    [DoesNotReturn]
    internal static void ThrowRender(DiagnosticsReporter? reporter, TemplateRenderError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        Throw(reporter, error.Descriptor, error.Key, error.Line, error.Column, error.Message);
    }

    /// <summary>Reports the diagnostic of a descriptor through the reporter and throws the exception that matches it (FR-DIA-112).</summary>
    /// <param name="reporter">The reporter, or <see langword="null"/> to report to nothing.</param>
    /// <param name="descriptor">The descriptor of <c>PS3014</c>, <c>PS3015</c> or <c>PS3016</c>.</param>
    /// <param name="templateKey">The key of the template that failed.</param>
    /// <param name="line">The one-based line, or 0 when not known.</param>
    /// <param name="column">The one-based column, or 0 when not known.</param>
    /// <param name="detail">What is wrong, in one sentence, without model values.</param>
    /// <exception cref="WebTemplateException">Always, after the diagnostic was reported.</exception>
    [DoesNotReturn]
    internal static void Throw(DiagnosticsReporter? reporter, DiagnosticDescriptor descriptor, string templateKey, int line, int column, string detail)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(templateKey);
        ArgumentNullException.ThrowIfNull(detail);
        string key = MessageText.Sanitize(templateKey);
        string where = line > 0
            ? string.Create(CultureInfo.InvariantCulture, $"Template '{key}', line {line}, column {column}: ")
            : "Template '" + key + "': ";
        string message = descriptor.MessageTemplate.Format(ReadOnlySpan<KeyValuePair<string, string>>.Empty) + " " + where + detail;
        var exception = new WebTemplateException(descriptor.Code, message, templateKey, Math.Max(line, 0), Math.Max(column, 0));
        (reporter ?? new DiagnosticsReporter(DiagnosticsSinks.Null)).ReportAndThrow(descriptor, exception, exception.Location);
    }

    private static DiagnosticLocation LocationOf(string templateKey, int line, int column)
    {
        ArgumentNullException.ThrowIfNull(templateKey);
        ArgumentOutOfRangeException.ThrowIfNegative(line);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        return new DiagnosticLocation(
            PartName: MessageText.Sanitize(templateKey),
            Line: line > 0 ? line : null,
            Column: line > 0 && column > 0 ? column : null);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Export.Web.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Web.Templating;

/// <summary>
/// Why a template does not parse (FR-WEB-203): the template key, the line and column of the problem and a message. An error is
/// <c>PS3015</c> (template compile error) unless <see cref="IsLimitExceeded"/>, which is <c>PS3016</c> (FR-WEB-206). <c>WebTemplateSet.Add</c>
/// turns the error into the <c>WebTemplateException</c> of the pipeline.
/// </summary>
/// <remarks>The message names the construct that is wrong, quotes at most a short word of the template and never the whole template.</remarks>
internal sealed class TemplateSyntaxError
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="key">The template key.</param>
    /// <param name="position">Where the problem is.</param>
    /// <param name="message">What is wrong and what the grammar expects.</param>
    /// <param name="isLimitExceeded"><see langword="true"/> when the template exceeds a limit (<c>PS3016</c>) and is not malformed (<c>PS3015</c>).</param>
    public TemplateSyntaxError(string key, TemplatePosition position, string message, bool isLimitExceeded = false)
    {
        Key = key;
        Position = position;
        Message = message;
        IsLimitExceeded = isLimitExceeded;
    }

    /// <summary>Gets the template key.</summary>
    public string Key { get; }

    /// <summary>Gets where the problem is.</summary>
    public TemplatePosition Position { get; }

    /// <summary>Gets the one-based line of the problem.</summary>
    public int Line => Position.Line;

    /// <summary>Gets the one-based column of the problem.</summary>
    public int Column => Position.Column;

    /// <summary>Gets what is wrong and what the grammar expects.</summary>
    public string Message { get; }

    /// <summary>Gets a value indicating whether a limit is exceeded (<c>PS3016</c>) rather than the grammar broken (<c>PS3015</c>).</summary>
    public bool IsLimitExceeded { get; }

    /// <summary>Gets the descriptor of the diagnostic: <c>PS3015</c>, or <c>PS3016</c> for a limit.</summary>
    public DiagnosticDescriptor Descriptor => IsLimitExceeded ? DiagnosticDescriptors.TemplateLimitExceeded : DiagnosticDescriptors.TemplateCompileError;

    /// <summary>Writes the error as <c>PS3015: template 'key', line 3, column 7: message</c>.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Descriptor.Code}: template '{Key}', line {Line}, column {Column}: {Message}");
    }
}

/// <summary>The limits of one parse. The public <c>WebTemplateLimits</c> of FR-WEB-206 supplies <see cref="MaxTemplateBytes"/>.</summary>
/// <param name="MaxTemplateBytes">The most UTF-8 bytes of template text (default 1 MiB, FR-WEB-206).</param>
/// <param name="MaxNestingDepth">The deepest nesting of sections (default 64; the spec sets no limit, see the report of T30.12.01), at most <see cref="AbsoluteMaxNestingDepth"/>.</param>
internal readonly record struct TemplateParseLimits(int MaxTemplateBytes = TemplateParseLimits.DefaultMaxTemplateBytes, int MaxNestingDepth = TemplateParseLimits.DefaultMaxNestingDepth)
{
    /// <summary>The default text limit: 1 MiB (FR-WEB-206).</summary>
    public const int DefaultMaxTemplateBytes = 1024 * 1024;

    /// <summary>The default nesting limit.</summary>
    public const int DefaultMaxNestingDepth = 64;

    /// <summary>The largest nesting limit that a caller can ask for: code that walks the tree may recurse once per level.</summary>
    public const int AbsoluteMaxNestingDepth = 256;

    /// <summary>Gets the default limits.</summary>
    public static TemplateParseLimits Default => new(DefaultMaxTemplateBytes, DefaultMaxNestingDepth);

    /// <summary>Checks that the limits are positive and that the nesting limit is at most <see cref="AbsoluteMaxNestingDepth"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A limit is out of range.</exception>
    public void Validate()
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxTemplateBytes, 1, nameof(MaxTemplateBytes));
        ArgumentOutOfRangeException.ThrowIfLessThan(MaxNestingDepth, 1, nameof(MaxNestingDepth));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(MaxNestingDepth, AbsoluteMaxNestingDepth, nameof(MaxNestingDepth));
    }
}

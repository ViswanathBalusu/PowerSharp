// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Html;

/// <summary>The limits of <see cref="HtmlImportLimits"/>, which the indexer of <see cref="HtmlImportLimits"/> turns into an <see cref="ImportLimit"/> for a <see cref="LimitGuard"/>.</summary>
public enum HtmlLimitKind
{
    /// <summary>The limit <see cref="HtmlImportLimits.MaxInputChars"/>.</summary>
    MaxInputChars = 0,

    /// <summary>The limit <see cref="HtmlImportLimits.MaxNestingDepth"/>.</summary>
    MaxNestingDepth = 1,

    /// <summary>The limit <see cref="HtmlImportLimits.MaxAttributesPerElement"/>.</summary>
    MaxAttributesPerElement = 2,

    /// <summary>The limit <see cref="HtmlImportLimits.MaxParagraphs"/>.</summary>
    MaxParagraphs = 3,

    /// <summary>The limit <see cref="HtmlImportLimits.MaxSlides"/>.</summary>
    MaxSlides = 4,

    /// <summary>The limit <see cref="HtmlImportLimits.MaxStyleBytes"/>.</summary>
    MaxStyleBytes = 5,

    /// <summary>The limit <see cref="HtmlImportLimits.MaxResourceBytes"/>.</summary>
    MaxResourceBytes = 6,

    /// <summary>The limit <see cref="HtmlImportLimits.MaxResourceCount"/>.</summary>
    MaxResourceCount = 7,
}

/// <summary>
/// The limits of HTML import (spec 31 section 8.2, FR-IMP-003, FR-IMP-500): every HTML source is untrusted input, so each importer reads its limits
/// from this record and enforces them with a <see cref="LimitGuard"/> before it allocates.
/// </summary>
/// <remarks>
/// <para>
/// The defaults are those of the table in spec 31 section 8.2. A limit marked "throws" fails the import with a <see cref="ResourceLimitExceededException"/>
/// that names it (<c>HtmlImportLimits.</c> and the property name, for example <c>HtmlImportLimits.MaxSlides</c>); the others reduce the content, report
/// the diagnostic that the table names, and go on. The indexer returns that rule for a <see cref="LimitGuard"/>.
/// </para>
/// <para>
/// The names of these limits are qualified because the limit catalog of spec 05 section 8.1 lists a limit <c>MaxSlides</c> with another value; the import
/// limits are not members of <see cref="ResourceLimits"/>. The record is immutable; set a limit with an object initializer or a <see langword="with"/>
/// expression, which reject negative values and, for limits that must allow something, zero.
/// </para>
/// </remarks>
public sealed record HtmlImportLimits
{
    private static readonly DiagnosticCode s_ps3131 = DiagnosticCode.Parse("PS3131", CultureInfo.InvariantCulture);
    private static readonly DiagnosticCode s_ps3135 = DiagnosticCode.Parse("PS3135", CultureInfo.InvariantCulture);
    private static readonly DiagnosticCode s_ps3137 = DiagnosticCode.Parse("PS3137", CultureInfo.InvariantCulture);

    /// <summary>Gets the limits with the defaults of spec 31 section 8.2.</summary>
    public static HtmlImportLimits Default { get; } = new();

    /// <summary>Gets the most characters of the HTML source (default 16,777,216). On excess: throws.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxInputChars
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxInputChars));
            field = value;
        }
    } = 16_777_216;

    /// <summary>Gets the deepest nesting of elements (default 256). On excess: deeper elements are flattened into their parent and PS3137 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxNestingDepth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxNestingDepth));
            field = value;
        }
    } = 256;

    /// <summary>Gets the most attributes that one element keeps (default 1,024). On excess: the extra attributes are dropped and PS3137 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is negative.</exception>
    public int MaxAttributesPerElement
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 0, nameof(MaxAttributesPerElement));
            field = value;
        }
    } = 1_024;

    /// <summary>Gets the most paragraphs that one import creates (default 100,000). On excess: throws.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxParagraphs
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxParagraphs));
            field = value;
        }
    } = 100_000;

    /// <summary>Gets the most slides that one import creates (default 1,000). On excess: throws.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is less than 1.</exception>
    public int MaxSlides
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(MaxSlides));
            field = value;
        }
    } = 1_000;

    /// <summary>Gets the most bytes of all <c>&lt;style&gt;</c> content together (default 4 MiB). On excess: the remaining rules are ignored and PS3131 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is negative.</exception>
    public long MaxStyleBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 0, nameof(MaxStyleBytes));
            field = value;
        }
    } = 4L * 1024 * 1024;

    /// <summary>Gets the most bytes of one external resource (default 32 MiB). On excess: the resource stays unresolved and PS3135 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is negative.</exception>
    public long MaxResourceBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 0, nameof(MaxResourceBytes));
            field = value;
        }
    } = 32L * 1024 * 1024;

    /// <summary>Gets the most external resources that one import resolves (default 256). On excess: the resource stays unresolved and PS3135 is reported.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is negative.</exception>
    public int MaxResourceCount
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 0, nameof(MaxResourceCount));
            field = value;
        }
    } = 256;

    /// <summary>Gets one limit as the <see cref="ImportLimit"/> that a <see cref="LimitGuard"/> checks: its name, its value and what happens on excess.</summary>
    /// <param name="limit">The limit, as an <see cref="Int32"/> value of <see cref="HtmlLimitKind"/>.</param>
    /// <value>The limit rule.</value>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is not a member of <see cref="HtmlLimitKind"/>.</exception>
    public ImportLimit this[HtmlLimitKind limit]
    {
        get
        {
            return limit switch
            {
                HtmlLimitKind.MaxInputChars => Rule(nameof(MaxInputChars), MaxInputChars, LimitAction.Fail),
                HtmlLimitKind.MaxNestingDepth => Rule(nameof(MaxNestingDepth), MaxNestingDepth, LimitAction.Clamp, s_ps3137),
                HtmlLimitKind.MaxAttributesPerElement => Rule(nameof(MaxAttributesPerElement), MaxAttributesPerElement, LimitAction.Clamp, s_ps3137),
                HtmlLimitKind.MaxParagraphs => Rule(nameof(MaxParagraphs), MaxParagraphs, LimitAction.Fail),
                HtmlLimitKind.MaxSlides => Rule(nameof(MaxSlides), MaxSlides, LimitAction.Fail),
                HtmlLimitKind.MaxStyleBytes => Rule(nameof(MaxStyleBytes), MaxStyleBytes, LimitAction.Clamp, s_ps3131),
                HtmlLimitKind.MaxResourceBytes => Rule(nameof(MaxResourceBytes), MaxResourceBytes, LimitAction.Clamp, s_ps3135),
                HtmlLimitKind.MaxResourceCount => Rule(nameof(MaxResourceCount), MaxResourceCount, LimitAction.Clamp, s_ps3135),
                _ => throw new ArgumentOutOfRangeException(nameof(limit), limit, "The value is not a limit of HtmlImportLimits."),
            };
        }
    }

    private static ImportLimit Rule(string name, long value, LimitAction onExcess, DiagnosticCode report = default)
    {
        return new ImportLimit(new LimitId(nameof(HtmlImportLimits) + "." + name), value, onExcess, report);
    }
}

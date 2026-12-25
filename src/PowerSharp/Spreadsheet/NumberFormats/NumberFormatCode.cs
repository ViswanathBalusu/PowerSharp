// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// A parsed number-format code in the grammar of ECMA-376-1:2016 section 18.8 (element <c>numFmt</c>) as Excel interprets it
/// (spec 16 sections 3.17 and 6.13). A code has one to four sections: positive, negative, zero and text. Instances are
/// immutable, safe for concurrent use, and cached by text.
/// </summary>
public sealed class NumberFormatCode
{
    private readonly NumberFormatSection[] _sections;
    private readonly IReadOnlyList<NumberFormatSection> _sectionList;

    internal NumberFormatCode(string text, NumberFormatSection[] sections, IReadOnlyList<string> errors)
    {
        Text = text;
        _sections = sections;
        _sectionList = Array.AsReadOnly(sections);
        Errors = errors;

        bool hasConditions = false;
        for (int i = 0; i < sections.Length; i++)
        {
            hasConditions |= sections[i].HasCondition;
        }

        HasConditions = hasConditions;
        NumberFormatSection first = sections[0];
        IsGeneral = errors.Count > 0 || (sections.Length == 1 && first.IsPlainGeneral);
        IsDateTime = errors.Count == 0 && first.IsDateTime;
        IsPercent = errors.Count == 0 && first.IsPercent;
        IsApproximated = errors.Count == 0 && sections.Any(static section => section.IsApproximated);
        IsText = errors.Count == 0 && sections.Length == 1 && first.Kind == NumberFormatSectionKind.Text;
    }

    /// <summary>Gets the <c>General</c> format code (one section, no errors).</summary>
    public static NumberFormatCode General { get; } = NumberFormatParser.ParseUncached("General");

    /// <summary>Gets the code as given, also for an invalid code.</summary>
    public string Text { get; }

    /// <summary>
    /// Gets the sections in order. A valid code has one to four. An invalid code (see <see cref="Errors"/>) has one section,
    /// the <c>General</c> format.
    /// </summary>
    public IReadOnlyList<NumberFormatSection> Sections => _sectionList;

    /// <summary>
    /// Gets a value indicating whether the code formats as <c>General</c>: it is <c>General</c> in any case, it is empty, or it
    /// is invalid (<see cref="Errors"/> is not empty).
    /// </summary>
    public bool IsGeneral { get; }

    /// <summary>Gets a value indicating whether the first section has date or time tokens.</summary>
    public bool IsDateTime { get; }

    /// <summary>Gets a value indicating whether the first section has a <c>%</c> outside literals.</summary>
    public bool IsPercent { get; }

    /// <summary>Gets a value indicating whether the code has one section, that section has <c>@</c>, and it has no digit placeholders.</summary>
    public bool IsText { get; }

    /// <summary>Gets the reasons the code is invalid, in the order found. The list is empty for a valid code. Readers report a non-empty list as <c>PS1614</c>.</summary>
    public IReadOnlyList<string> Errors { get; }

    /// <summary>Gets a value indicating whether a section asks for an era, a calendar or a numeral system, which shows in the closest way that the engine has.</summary>
    internal bool IsApproximated { get; }

    /// <summary>Gets a value indicating whether any section has an effective condition.</summary>
    internal bool HasConditions { get; }

    /// <summary>Gets the section that formats text values: the fourth section, the only section of a text code, or <see langword="null"/>.</summary>
    internal NumberFormatSection? TextSection
    {
        get
        {
            if (_sections.Length == 4)
            {
                return _sections[3];
            }

            return IsText ? _sections[0] : null;
        }
    }

    /// <summary>
    /// Parses a format code. The method never throws: a code that breaks the grammar of section 6.13.1 (more than four
    /// sections, an unclosed quote or bracket, an unknown bracket token, a condition in the text section, <c>@</c> mixed
    /// with digits or dates, <c>E+</c> without digit placeholders, more than 255 characters) parses as <c>General</c> with
    /// <see cref="Errors"/> set. Parsed codes are kept in a bounded, thread-safe cache keyed by the code text.
    /// </summary>
    /// <param name="code">The format code. A <see langword="null"/> or empty code is <c>General</c>.</param>
    /// <returns>The parsed code.</returns>
    public static NumberFormatCode Parse(string code)
    {
        return NumberFormatParser.Parse(code);
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return Text;
    }
}

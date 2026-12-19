// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.ObjectModel;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Localization;

/// <summary>Why XLIFF import left a translation unit alone (spec 40 FR-ENH-141).</summary>
public enum XliffImportIssueKind
{
    /// <summary>A unit of the document has no target, has one for only some of its segments, or has one without text.</summary>
    MissingTarget = 0,

    /// <summary>A unit of the document has an ID that no text of the deck has.</summary>
    UnitNotInDeck = 1,

    /// <summary>A text of the deck has no unit in the document.</summary>
    UnitNotInDocument = 2,

    /// <summary>The same unit ID occurs in more than one file of the document, so it is not clear which translation is meant.</summary>
    DuplicateUnit = 3,

    /// <summary>The source of the unit is no longer what the deck holds: its text, formatting, links or fields changed after the export.</summary>
    SourceChanged = 4,

    /// <summary>
    /// The target cannot be turned back into runs: an inline code is unknown, repeated, deleted or moved although it must not be, not closed or
    /// wrongly nested, or the text holds a character that the deck cannot hold.
    /// </summary>
    MalformedUnit = 5,

    /// <summary>The unit has a target although the document says that it is not to be translated (<c>translate="no"</c>).</summary>
    NotTranslatable = 6,
}

/// <summary>One translation unit that XLIFF import did not apply, and why. The text it stands for is completely unchanged.</summary>
public sealed class XliffImportIssue
{
    internal XliffImportIssue(XliffImportIssueKind kind, string unitId, ModelNode? node, string message)
    {
        Kind = kind;
        UnitId = unitId;
        Node = node;
        Message = message;
    }

    /// <summary>Gets the code of the issue, always <c>PSA4008</c> (<c>MalformedXliff</c>).</summary>
    public DiagnosticCode Code { get; } = XliffReader.MalformedCode;

    /// <summary>Gets why the unit was not applied.</summary>
    public XliffImportIssueKind Kind { get; }

    /// <summary>Gets the ID of the unit, exactly as the document or the deck has it. An ID from the document is untrusted text.</summary>
    public string UnitId { get; }

    /// <summary>Gets the shape or comment of the deck that owns the text, or <see langword="null"/> when no text of the deck has the ID.</summary>
    public ModelNode? Node { get; }

    /// <summary>Gets an explanation in English. It quotes no text of the unit.</summary>
    public string Message { get; }
}

/// <summary>What XLIFF import did (spec 40 section 3, FR-ENH-141): how many units it applied and which ones it left alone.</summary>
public sealed class XliffImportResult
{
    internal XliffImportResult(string? targetLanguage, int unitCount, int updatedUnitCount, int unchangedUnitCount, XliffImportIssue[] issues)
    {
        TargetLanguage = targetLanguage;
        UnitCount = unitCount;
        UpdatedUnitCount = updatedUnitCount;
        UnchangedUnitCount = unchangedUnitCount;
        Issues = new ReadOnlyCollection<XliffImportIssue>(issues);
    }

    /// <summary>Gets the language of the targets (<c>trgLang</c>) as the document spells it, or <see langword="null"/> when it declares none.</summary>
    public string? TargetLanguage { get; }

    /// <summary>Gets the number of translation units in the document.</summary>
    public int UnitCount { get; }

    /// <summary>Gets the number of units whose translation was written to the deck.</summary>
    public int UpdatedUnitCount { get; }

    /// <summary>
    /// Gets the number of units that asked for no change: the target equals the source, or the unit is marked as not translatable and has no
    /// target.
    /// </summary>
    public int UnchangedUnitCount { get; }

    /// <summary>
    /// Gets the units that were not applied: those of the document in document order, then the texts of the deck that the document does not
    /// have, in deck order.
    /// </summary>
    public IReadOnlyList<XliffImportIssue> Issues { get; }
}

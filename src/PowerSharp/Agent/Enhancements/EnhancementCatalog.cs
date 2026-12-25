// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.AgentInterface.Enhancements;

/// <summary>An operation or a read-only tool of spec 40 section 12.</summary>
/// <param name="Name">The name that agents use, for example <c>resizeSlides</c>.</param>
/// <param name="Annotations">
/// What hosts tell a model about it (FR-ENH-905). A read-only tool is read-only and idempotent. For an operation this is what the specification asks for; its descriptor in the
/// <see cref="OperationRegistry"/> can add <see cref="OperationFlags.Idempotent"/>.
/// </param>
/// <param name="ErrorCodes">The codes that section 12 names for it, beside those that every operation has.</param>
/// <param name="InputSchema">The document of <see cref="AgentSchemas"/> that describes its input, or <see langword="null"/> while there is none.</param>
/// <param name="OutputSchema">The document of <see cref="AgentSchemas"/> that describes its result, or <see langword="null"/> while there is none.</param>
internal sealed record EnhancementEntry(string Name, OperationFlags Annotations, IReadOnlyList<string> ErrorCodes, string? InputSchema, string? OutputSchema)
{
    /// <summary>Gets a value indicating whether it is a tool that never changes a deck, and not an operation.</summary>
    public bool IsReadOnlyTool => (Annotations & OperationFlags.ReadOnly) != 0;

    /// <summary>Gets a value indicating whether it deletes or replaces content.</summary>
    public bool IsDestructive => (Annotations & OperationFlags.Destructive) != 0;
}

/// <summary>
/// The operations and read-only tools of the enhancements (spec 40 section 12, FR-ENH-900, FR-ENH-905): one table, written by hand, so that hosts and tests find every name without
/// reflection. An entry is here before its feature exists; it gets its schemas with the task that implements it. Every operation supports a dry run, because
/// <see cref="ApplyOptions.DryRun"/> belongs to the engine.
/// </summary>
internal static class EnhancementCatalog
{
    private const string Result = "apply-result";

    /// <summary>Gets every entry, in the order of section 12.</summary>
    public static IReadOnlyList<EnhancementEntry> Entries { get; } =
    [
        Tool("diffDecks", null, "deck-diff", "PSA4010"),
        Destructive("mergeDecks", false, "PSA4011"),
        Operation("bindTemplate", "PSA4002", "PSA4003"),
        Operation("importMarkdown", "PSA4004"),
        Tool("inspectDocument", null, "inspection-report"),
        Destructive("sanitizeDocument", true, "PSA4005"),
        Tool("checkBrandKit", null, "lint-report", "PSA4006"),
        Destructive("applyBrandKit", true, "PSA4006", "PSA4013"),
        Destructive("resizeSlides", true, "PSA3806", "PSA4007"),
        Tool("exportXliff", null, null),
        Destructive("importXliff", true, "PSA4008"),
        Existing("pseudoLocalize", "PSA3806"),
        Destructive("mirrorForRtl", true, "PSA3806"),
        Operation("addProvenance", "PSA4009"),
        Tool("readProvenance", null, null),
        Tool("scanSecurity", null, "security-report"),
        Existing("fixReadingOrder"),
        Existing("fixTableHeaders"),
        Existing("fixContrast", "PSA2401"),
        Existing("fixAltText"),
        Tool("exportOperationLog", null, "operation-log-entry"),
        Destructive("replayOperationLog", true, "PSA4001"),
        Tool("estimateRehearsal", null, "rehearsal-report", "PSA3806"),
        Tool("exportDeckAsCode", null, "deck-as-code"),
        Operation("importDeckAsCode", "PSA4012"),
        Tool("extractBindingSchema", null, null),
        Tool("deriveBrandKit", null, "brand-kit", "PSA4010"),
        Tool("previewReflow", null, "reflow-preview", "PSA4007"),
        Tool("checkAccessibility", null, "accessibility-report"),
    ];

    /// <summary>Finds an entry.</summary>
    /// <param name="name">The name; case matters.</param>
    /// <param name="entry">The entry, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when section 12 has the name.</returns>
    public static bool TryGet(string name, [NotNullWhen(true)] out EnhancementEntry? entry)
    {
        ArgumentNullException.ThrowIfNull(name);
        entry = Entries.FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.Ordinal));
        return entry is not null;
    }

    private static EnhancementEntry Tool(string name, string? input, string? output, params string[] codes)
    {
        return new EnhancementEntry(name, OperationFlags.ReadOnly | OperationFlags.Idempotent, codes, input, output);
    }

    // An operation that changes or makes a deck and replaces nothing that a user wrote.
    private static EnhancementEntry Operation(string name, params string[] codes)
    {
        return new EnhancementEntry(name, OperationFlags.None, codes, null, null);
    }

    // The same, with its schemas.
    private static EnhancementEntry Existing(string name, params string[] codes)
    {
        return new EnhancementEntry(name, OperationFlags.None, codes, "operations/" + name, Result);
    }

    private static EnhancementEntry Destructive(string name, bool exists, params string[] codes)
    {
        return new EnhancementEntry(name, OperationFlags.Destructive, codes, exists ? "operations/" + name : null, exists ? Result : null);
    }
}

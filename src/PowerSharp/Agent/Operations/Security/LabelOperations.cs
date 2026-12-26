// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;

namespace PowerSharp.AgentInterface.Operations.Security;

/// <summary>
/// Sets the sensitivity label that a site gives the deck (<c>setSensitivityLabel</c>, spec 32 section 12.2). A label is metadata: it encrypts nothing and draws no marking. Another label that the
/// deck has from the same site is marked as removed.
/// </summary>
public sealed record SetSensitivityLabelOperation() : DeckOperation("setSensitivityLabel")
{
    /// <summary>Gets the GUID of the label. The member <c>id</c> of an operation is the correlation ID.</summary>
    public required string LabelId { get; init; }

    /// <summary>Gets the GUID of the tenant that defines the label.</summary>
    public required string SiteId { get; init; }

    /// <summary>Gets how the label was chosen: <c>standard</c>, the default, by a rule, or <c>privileged</c> by a person.</summary>
    public string? Method { get; init; }

    /// <summary>Gets the markings that the label stands for: <c>header</c>, <c>footer</c>, <c>watermark</c> and <c>encryption</c>.</summary>
    public IReadOnlyList<string>? ContentMarkings { get; init; }

    /// <summary>Gets whether the label is in force; it is when absent.</summary>
    public bool? Enabled { get; init; }
}

/// <summary>Takes a sensitivity label away (<c>removeSensitivityLabel</c>).</summary>
public sealed record RemoveSensitivityLabelOperation() : DeckOperation("removeSensitivityLabel")
{
    /// <summary>Gets the GUID of the label.</summary>
    public required string LabelId { get; init; }

    /// <summary>Gets <c>markRemoved</c>, the default, which keeps a record that the label was there, or <c>delete</c>.</summary>
    public string? Mode { get; init; }
}

internal static class LabelOperations
{
    internal const string MalformedIdentifier = "PSA3204";

    private const string Delete = "delete";

    internal static readonly string[] Methods = ["standard", "privileged"];
    internal static readonly string[] Markings = ["header", "footer", "watermark", "encryption"];
    internal static readonly string[] Modes = ["markRemoved", Delete];

    private static readonly ContentMarkings[] s_markings = [ContentMarkings.Header, ContentMarkings.Footer, ContentMarkings.Watermark, ContentMarkings.Encryption];

    internal static void ValidateSet(SetSensitivityLabelOperation operation, ValidationContext context)
    {
        _ = Identifier(operation.LabelId, "/labelId", context);
        _ = Identifier(operation.SiteId, "/siteId", context);
        _ = PasswordOperations.CheckName(operation.Method, Methods, "/method", context);
        for (int i = 0; i < (operation.ContentMarkings?.Count ?? 0); i++)
        {
            _ = PasswordOperations.CheckName(operation.ContentMarkings![i], Markings, "/contentMarkings/" + i.ToString(CultureInfo.InvariantCulture), context);
        }
    }

    internal static void ApplySet(SetSensitivityLabelOperation operation, ApplyContext context)
    {
        var id = Guid.Parse(operation.LabelId);
        var siteId = Guid.Parse(operation.SiteId);
        SensitivityLabelCollection labels = context.Presentation.Security.SensitivityLabels;
        foreach (SensitivityLabel other in labels.Where(label => label.SiteId == siteId && label.Id != id && !label.Removed).ToList())
        {
            other.Removed = true;
        }

        ContentMarkings markings = (operation.ContentMarkings ?? []).Aggregate(ContentMarkings.None, static (all, name) => all | s_markings[Array.IndexOf(Markings, name)]);
        SensitivityLabel set = labels.Set(id, siteId, operation.Method == Methods[1] ? LabelAssignmentMethod.Privileged : LabelAssignmentMethod.Standard, markings);
        set.Enabled = operation.Enabled ?? true;
        context.ReportChanged(ElementRef.Deck);
    }

    internal static void ValidateRemove(RemoveSensitivityLabelOperation operation, ValidationContext context)
    {
        _ = PasswordOperations.CheckName(operation.Mode, Modes, "/mode", context);
        if (Identifier(operation.LabelId, "/labelId", context) is { } id && context.Presentation.ExistingSecurity?.SensitivityLabels.Contains(id) != true)
        {
            context.Report(
                PsaCodes.UnknownTarget,
                "/labelId",
                "The deck has no label with this ID.",
                null,
                [.. (context.Presentation.ExistingSecurity?.SensitivityLabels ?? Enumerable.Empty<SensitivityLabel>()).Take(10).Select(static label => label.Id.ToString("D"))],
                id.ToString("D"),
                "Take the ID from security.labels of the deck view.");
        }
    }

    internal static void ApplyRemove(RemoveSensitivityLabelOperation operation, ApplyContext context)
    {
        var id = Guid.Parse(operation.LabelId);
        bool deletes = operation.Mode == Delete;
        _ = context.Presentation.Security.SensitivityLabels.Remove(id, deletes ? LabelRemoval.Delete : LabelRemoval.MarkRemoved);
        if (deletes)
        {
            // Without a label the next save writes no label metadata, and a load would take the label from its custom properties again.
            CustomPropertyCollection custom = context.Presentation.Properties.Custom;
            string prefix = MsipPropertyMapper.Prefix + id.ToString("D") + "_";
            foreach (string name in custom.Select(static property => property.Name).Where(name => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToList())
            {
                _ = custom.Remove(name);
            }
        }

        context.ReportChanged(ElementRef.Deck);
    }

    private static Guid? Identifier(string text, string pointer, ValidationContext context)
    {
        if (Guid.TryParseExact(text, "D", out Guid id) && id != Guid.Empty)
        {
            return id;
        }

        context.Report(
            MalformedIdentifier,
            pointer,
            "The value is not a GUID, or it is the empty one.",
            null,
            ["xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx"],
            MessageText.Sanitize(text),
            "Use the GUID that the administrator of the labels gives.");
        return null;
    }
}

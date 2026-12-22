// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations.Package;

/// <summary>
/// The scope of <c>removePreservedContent</c>: the string <c>deck</c>, or a list of refs. A ref stands for the node and everything under it; the ref of a
/// slide, layout or master also stands for the preserved parts that its part leads to.
/// </summary>
[JsonConverter(typeof(PreservedContentScopeJsonConverter))]
public sealed record PreservedContentScopeJson
{
    /// <summary>Gets the refs, or <see langword="null"/> for the whole deck.</summary>
    public IReadOnlyList<string>? Refs { get; init; }
}

/// <summary>Removes preserved content that the model keeps without modelling it (spec 21 section 12.3, FR-PPTX-302).</summary>
public sealed record RemovePreservedContentOperation() : DeckOperation("removePreservedContent")
{
    /// <summary>Gets the scope: the deck or refs.</summary>
    public required PreservedContentScopeJson Scope { get; init; }

    /// <summary>Gets the kinds to remove: <c>extension</c>, <c>element</c>, <c>attribute</c>, <c>alternateContent</c> and <c>part</c>.</summary>
    public required IReadOnlyList<string> Kinds { get; init; }

    /// <summary>
    /// Gets the namespace URIs or extension URIs that narrow the removal, or <see langword="null"/> for every owner. A part is matched by its relationship type.
    /// </summary>
    public IReadOnlyList<string>? Owners { get; init; }
}

internal sealed class PreservedContentScopeJsonConverter : JsonConverter<PreservedContentScopeJson>
{
    public override PreservedContentScopeJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String && reader.ValueTextEquals("deck"u8))
        {
            return new PreservedContentScopeJson();
        }

        return reader.TokenType == JsonTokenType.StartArray
            ? new PreservedContentScopeJson { Refs = JsonSerializer.Deserialize(ref reader, PreservedContentScopeJsonContext.Default.IReadOnlyListString) }
            : throw new JsonException("The scope is the string deck or a list of refs.");
    }

    public override void Write(Utf8JsonWriter writer, PreservedContentScopeJson value, JsonSerializerOptions options)
    {
        if (value.Refs is { } refs)
        {
            JsonSerializer.Serialize(writer, refs, PreservedContentScopeJsonContext.Default.IReadOnlyListString);
        }
        else
        {
            writer.WriteStringValue("deck");
        }
    }
}

[JsonSerializable(typeof(IReadOnlyList<string>))]
internal sealed partial class PreservedContentScopeJsonContext : JsonSerializerContext;

internal static class RemovePreservedContentOperations
{
    private const string PartKindName = "part";

    private static readonly string[] s_kinds = ["extension", "element", "attribute", "alternateContent", PartKindName];

    public static void Validate(RemovePreservedContentOperation operation, ValidationContext context)
    {
        if (operation.Kinds.Count == 0)
        {
            context.Report(PsaCodes.ValueOutOfRange, "/kinds", "Name at least one kind to remove.", null, s_kinds, "0", "Give one or more of the kinds.");
        }

        for (int i = 0; i < operation.Kinds.Count; i++)
        {
            string kind = operation.Kinds[i];
            if (!s_kinds.Contains(kind, StringComparer.Ordinal))
            {
                context.Report(
                    "PSA2103",
                    "/kinds/" + i.ToString(CultureInfo.InvariantCulture),
                    "'" + MessageText.Sanitize(kind) + "' is not a kind of preserved content; use extension, element, attribute, alternateContent or part.",
                    null,
                    s_kinds,
                    MessageText.Sanitize(kind),
                    "Use one of the listed kinds.");
            }
        }

        if (operation.Scope.Refs is not { } refs)
        {
            return;
        }

        if (refs.Count == 0)
        {
            context.Report(PsaCodes.ValueOutOfRange, "/scope", "A list of refs names at least one ref; use \"deck\" for the whole deck.", null, ["deck", "1 or more refs"], "0", "Use \"deck\" or give refs.");
        }

        for (int i = 0; i < refs.Count; i++)
        {
            _ = context.TryResolveTarget(refs[i], "/scope/" + i.ToString(CultureInfo.InvariantCulture), out ModelNode? _);
        }
    }

    public static void Apply(RemovePreservedContentOperation operation, ApplyContext context)
    {
        Presentation presentation = context.Presentation;
        var scope = operation.Scope.Refs?.Select(context.ResolveReference<ModelNode>).ToList();
        var kinds = new HashSet<string>(operation.Kinds, StringComparer.Ordinal);
        PreservedContentInventory inventory = presentation.PreservedContent;

        var removed = new List<(PreservedItem Item, string Kind)>();
        foreach (PreservedItem item in inventory.Items)
        {
            string kind = KindOf(item.Kind);
            if (kinds.Contains(kind) && item.OwnerRef is { } owner)
            {
                context.ReportChanging(owner);
            }

            if (kinds.Contains(kind) && InScope(item.Owner, scope) && IsOwnedBy(item.Payload, operation.Owners) && item.Owner.PreservedOrNull is { } content && content.Remove(item.Payload))
            {
                removed.Add((item, kind));
            }
        }

        // One report for each distinct item of an owner; equal entries of the same owner are counted together.
        foreach (IGrouping<(ModelNode Owner, string Kind, string Name), (PreservedItem Item, string Kind)> group in removed.GroupBy(static entry => (entry.Item.Owner, entry.Kind, entry.Item.Name)))
        {
            PreservedItem first = group.First().Item;
            long bytes = group.Sum(static entry => entry.Item.Bytes);
            string? target = first.OwnerRef?.ToString();
            context.ReportWarning(
                "PSA2104",
                string.Empty,
                string.Create(CultureInfo.InvariantCulture, $"Removed preserved {group.Key.Kind} '{MessageText.Sanitize(group.Key.Name)}' ({group.Count()} entries, {bytes} bytes) of {target ?? MessageText.Sanitize(first.Owner.DiagnosticName)}."),
                target);
            if (first.OwnerRef is { } reference)
            {
                context.ReportChanged(reference);
            }
        }

        if (kinds.Contains(PartKindName) && presentation.PreservedPartsOrNull is { } copier)
        {
            RemoveParts(operation, context, copier, inventory.Parts, scope);
        }
    }

    // The selected parts, and then the preserved parts that nothing else leads to any more: they are not written either.
    private static void RemoveParts(RemovePreservedContentOperation operation, ApplyContext context, PreservedPartCopier copier, IReadOnlyList<PreservedPartInfo> present, List<ModelNode>? scope)
    {
        var infos = present.ToDictionary(static part => part.PartName, StringComparer.Ordinal);
        HashSet<PartName>? pages = scope is null ? null : PagePartsOf(context.Presentation, scope);
        var selected = new HashSet<PartName>();
        foreach (PreservedPart part in copier.Parts)
        {
            if (infos.TryGetValue(part.Name.Value, out PreservedPartInfo? info)
                && (operation.Owners is not { } owners || owners.Contains(info.RelationshipType, StringComparer.OrdinalIgnoreCase))
                && (pages is null || (part.Via.Owner is { } owner && pages.Contains(owner))))
            {
                _ = selected.Add(part.Name);
            }
        }

        if (selected.Count == 0)
        {
            return;
        }

        var kept = new HashSet<PartName>();
        var queue = new Queue<PartName>();
        void Keep(Relationship relationship)
        {
            if (relationship.ResolvedTarget is { } target && !selected.Contains(target) && copier.TryGetPart(target, out _) && kept.Add(target))
            {
                queue.Enqueue(target);
            }
        }

        foreach (PreservedLink link in copier.Links)
        {
            if (link.Owner is not { } owner || !copier.TryGetPart(owner, out _))
            {
                Keep(link.Relationship);
            }
        }

        while (queue.TryDequeue(out PartName next))
        {
            foreach (Relationship relationship in RelationshipsOf(copier, next))
            {
                Keep(relationship);
            }
        }

        PartName[] gone = [.. copier.Parts.Select(static part => part.Name).Where(name => infos.ContainsKey(name.Value) && !kept.Contains(name))
            .Where(name => selected.Contains(name) || IsReachedFrom(copier, selected, name))];
        context.Presentation.RemovePreservedParts(gone);
        foreach (PartName name in gone)
        {
            PreservedPartInfo info = infos[name.Value];
            context.ReportWarning(
                "PSA2104",
                string.Empty,
                string.Create(CultureInfo.InvariantCulture, $"Removed preserved part '{MessageText.Sanitize(info.PartName)}' ({MessageText.Sanitize(info.ContentType)}, {info.Bytes ?? 0} bytes)."));
        }
    }

    private static bool IsReachedFrom(PreservedPartCopier copier, HashSet<PartName> roots, PartName name)
    {
        var seen = new HashSet<PartName>(roots);
        var queue = new Queue<PartName>(roots);
        while (queue.TryDequeue(out PartName next))
        {
            foreach (Relationship relationship in RelationshipsOf(copier, next))
            {
                if (relationship.ResolvedTarget is { } target)
                {
                    if (target == name)
                    {
                        return true;
                    }

                    if (seen.Add(target))
                    {
                        queue.Enqueue(target);
                    }
                }
            }
        }

        return false;
    }

    private static ImmutableArray<Relationship> RelationshipsOf(PreservedPartCopier copier, PartName name)
    {
        return copier.TryGetPart(name, out PreservedPart? part) ? part!.Relationships : [];
    }

    private static HashSet<PartName> PagePartsOf(Presentation presentation, List<ModelNode> scope)
    {
        var parts = new HashSet<PartName>();
        if (presentation.SourcePackage is { } source)
        {
            foreach (ModelNode node in scope)
            {
                if (node is SlideBase page && source.Pages.TryGetValue(page, out SourcePage? sourcePage))
                {
                    _ = parts.Add(sourcePage.Part.Name);
                }
            }
        }

        return parts;
    }

    private static bool InScope(ModelNode owner, List<ModelNode>? scope)
    {
        if (scope is null)
        {
            return true;
        }

        for (ModelNode? node = owner; node is not null; node = node.Parent)
        {
            if (scope.Contains(node))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsOwnedBy(PreservedPayload payload, IReadOnlyList<string>? owners)
    {
        if (owners is null)
        {
            return true;
        }

        foreach (string owner in owners)
        {
            if (string.Equals(owner, payload.ExtensionUri, StringComparison.OrdinalIgnoreCase)
                || string.Equals(owner, payload.NamespaceUri, StringComparison.Ordinal)
                || payload.Namespaces.Any(declared => string.Equals(owner, declared.NamespaceUri, StringComparison.Ordinal)))
            {
                return true;
            }
        }

        return false;
    }

    internal static string KindOf(PreservedKind kind)
    {
        return kind switch
        {
            PreservedKind.Extension => "extension",
            PreservedKind.Attribute => "attribute",
            PreservedKind.AlternateContent => "alternateContent",
            _ => "element",
        };
    }
}

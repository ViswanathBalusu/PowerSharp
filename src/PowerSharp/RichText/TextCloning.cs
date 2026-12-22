// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.RichText;

/// <summary>
/// The steps that every clone of a node of the text model shares (spec 11 section 6.6, FR-TXT-010): copying the preserved content of
/// a node, and translating what a <see cref="TextCloneMap"/> names.
/// </summary>
internal static class TextCloning
{
    /// <summary>
    /// Copies the preserved payloads of <paramref name="source"/> onto the detached <paramref name="copy"/> with their anchors, in
    /// order. Payloads are immutable, so the copy shares them, except those whose recorded relationship IDs the map changes, which
    /// become new payloads (T01.05.02). Call it after the children of the copy are in place: adding children shifts the anchors of the
    /// payloads that are already there.
    /// </summary>
    /// <param name="source">The node whose payloads are copied.</param>
    /// <param name="copy">The detached copy; it holds no payload yet.</param>
    /// <param name="map">The translation, or <see langword="null"/> to copy as it is.</param>
    internal static void CopyPreserved(ModelNode source, ModelNode copy, TextCloneMap? map)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(copy);
        PreservedContent? preserved = source.PreservedOrNull;
        if (preserved is not { Count: > 0 })
        {
            return;
        }

        foreach (PreservedPayload payload in preserved)
        {
            copy.Preserved.Add(Remap(payload, map));
        }
    }

    /// <summary>
    /// Translates the relationship IDs inside the preserved payloads that the detached <paramref name="copy"/> already holds, for a copy
    /// whose payloads an older clone method copied as they were. The anchors stay.
    /// </summary>
    /// <param name="copy">The detached copy.</param>
    /// <param name="map">The translation, or <see langword="null"/> to change nothing.</param>
    internal static void RemapPreserved(ModelNode copy, TextCloneMap? map)
    {
        ArgumentNullException.ThrowIfNull(copy);
        if (map is null or { RelationshipId: null, Payload: null } || copy.PreservedOrNull is not { Count: > 0 } preserved)
        {
            return;
        }

        PreservedPayload[] payloads = preserved.SnapshotPayloads();
        bool changed = false;
        for (int i = 0; i < payloads.Length; i++)
        {
            PreservedPayload remapped = Remap(payloads[i], map);
            changed |= !ReferenceEquals(remapped, payloads[i]);
            payloads[i] = remapped;
        }

        if (changed)
        {
            preserved.RestorePayloads(payloads);
        }
    }

    /// <summary>Returns <paramref name="payload"/> with the relationship IDs that the map changes; the payload itself when none changes.</summary>
    /// <param name="payload">The payload.</param>
    /// <param name="map">The translation, or <see langword="null"/>.</param>
    /// <returns>The payload for the copy.</returns>
    internal static PreservedPayload Remap(PreservedPayload payload, TextCloneMap? map)
    {
        ArgumentNullException.ThrowIfNull(payload);
        payload = map?.Payload?.Invoke(payload) ?? payload;
        return map?.RelationshipId is { } translate ? RelationshipReferenceRewriter.Remap(payload, translate) : payload;
    }

    /// <summary>Returns a copy of <paramref name="source"/> that holds the translated payloads, the link targets and the picture bullet image of the map.</summary>
    /// <param name="source">The paragraph properties, of a paragraph, a list style level or a field.</param>
    /// <param name="map">The translation, or <see langword="null"/> to copy as it is.</param>
    /// <returns>A detached copy.</returns>
    internal static ParagraphProperties CloneParagraphProperties(ParagraphProperties source, TextCloneMap? map)
    {
        ArgumentNullException.ThrowIfNull(source);
        ParagraphProperties copy = source.Clone();
        if (map is not null)
        {
            copy.DefaultRunPropertiesOrNull?.ApplyMap(map);
            RemapPreserved(copy, map);
            if (map.Image is { } translate && copy.Bullet is Bullet.Picture picture)
            {
                copy.Bullet = picture.MapImages(translate);
            }
        }

        return copy;
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Shapes;

/// <summary>
/// Derives the creation ID of a shape (<c>a16:creationId@id</c>, [MS-ODRAWXML]) from the ID seed of its presentation, its page and
/// its shape ID, so that the same inputs give the same GUID on every run and every machine (spec 09 FR-SHP-024, constraint
/// C8).
/// </summary>
/// <remarks>
/// <para>
/// The GUID is a UUID version 5 (RFC 9562 section 5.5) with the seed (<see cref="DeterministicIds.Seed"/>) as namespace and
/// the UTF-8 name <c>shapeCreationId:{kind}/{page ID}/{creation ID of the page}/{shape ID}</c>, with invariant decimal digits and 0 for an ID that the page does not have. The page belongs to the name because
/// shape IDs start again on each page: without it the first shapes of all slides would have the same creation ID, and programs that recognize a shape by it, such as Morph, would take them for one shape.
/// </para>
/// <para>
/// Nothing is counted or remembered. The ID is given once, when a new shape gets its shape ID: a creation ID read from a file keeps its value, and so does the one of a shape that moves to another page.
/// </para>
/// </remarks>
internal static class CreationIdGenerator
{
    /// <summary>The start of the hashed name.</summary>
    internal const string NamePrefix = "shapeCreationId:";

    /// <summary>Returns the creation ID of the shape with ID <paramref name="shapeId"/> on a page of a presentation seeded with <paramref name="seed"/>.</summary>
    /// <param name="seed">The ID seed of the presentation.</param>
    /// <param name="page">The page whose shape tree gave the shape its ID, or <see langword="null"/> for a tree that belongs to no page.</param>
    /// <param name="shapeId">The <see cref="Shape.Id"/> of the new shape.</param>
    /// <returns>The creation ID.</returns>
    internal static Guid Create(Guid seed, SlideBase? page, uint shapeId)
    {
        // The prefix, the longest kind and three numbers always fit.
        Span<char> name = stackalloc char[128];
        _ = name.TryWrite(CultureInfo.InvariantCulture, $"{NamePrefix}{GetKind(page)}/{page?.PageId ?? 0}/{page?.CreationId ?? 0}/{shapeId}", out int length);
        return GuidIdAllocator.CreateNameBased(seed, name[..length]);
    }

    // Written out, because the names are part of the hash and must not follow the names of the enumeration.
    private static string GetKind(SlideBase? page)
    {
        return page switch
        {
            Slide => "slide",
            SlideLayout => "layout",
            SlideMaster => "master",
            NotesSlide => "notes",
            NotesMaster => "notesMaster",
            HandoutMaster => "handoutMaster",
            _ => "none",
        };
    }
}

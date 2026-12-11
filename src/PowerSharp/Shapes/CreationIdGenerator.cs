// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Shapes;

/// <summary>
/// Derives the creation ID of a shape (<c>a16:creationId@id</c>, [MS-ODRAWXML]) from the ID seed of its presentation and
/// its shape ID, so that the same inputs give the same GUID on every run and every machine (spec 09 FR-SHP-024, constraint
/// C8).
/// </summary>
/// <remarks>
/// <para>
/// The GUID is a UUID version 5 (RFC 9562 section 5.5) with the seed (<see cref="DeterministicIds.Seed"/>) as namespace and
/// the UTF-8 name <c>shapeCreationId:</c> followed by the shape ID in invariant decimal digits. Nothing is counted or
/// remembered: the value depends only on the two inputs, so a shape created or cloned in a tree gets the same creation ID
/// whenever it gets the same shape ID from the same seed.
/// </para>
/// <para>
/// The factories and the clone path of the shape-editing API (S09.08) call <see cref="Create"/> after the new shape has its
/// ID; a creation ID read from a file keeps its value.
/// </para>
/// </remarks>
internal static class CreationIdGenerator
{
    /// <summary>The name that precedes the shape ID in the hashed name.</summary>
    internal const string NamePrefix = "shapeCreationId:";

    /// <summary>Returns the creation ID of the shape with ID <paramref name="shapeId"/> in a presentation seeded with <paramref name="seed"/>.</summary>
    /// <param name="seed">The ID seed of the presentation.</param>
    /// <param name="shapeId">The <see cref="Shape.Id"/> of the new shape.</param>
    /// <returns>The creation ID.</returns>
    internal static Guid Create(Guid seed, uint shapeId)
    {
        return GuidIdAllocator.CreateNameBased(seed, NamePrefix + shapeId.ToString(CultureInfo.InvariantCulture));
    }
}

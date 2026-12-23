// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Odf.Tables;

/// <summary>
/// Says what an angle without a unit means in <c>draw:gradient</c>, <c>draw:opacity</c> and <c>draw:hatch</c> (FR-ODP-171, SR-ODP-003). The table was made from
/// files that the team wrote with the producers: LibreOffice 26.8 writes <c>draw:rotation="450"</c> for hatch lines at 45 degrees, and gradient angles with
/// <c>deg</c>. Its lineage is read as tenths of a degree, every other producer as degrees.
/// </summary>
internal static class ProducerAngleRules
{
    /// <summary>Tells whether a producer writes tenths of a degree without a unit.</summary>
    /// <param name="generator">The producer.</param>
    /// <returns><see langword="true"/> for the OpenOffice.org and LibreOffice lineage.</returns>
    public static bool WritesTenths(OdfGenerator generator)
    {
        return generator.IsOpenOfficeLineage;
    }

    /// <summary>Reads an angle by the options of the document and its producer, reporting PS2308 and PS2337.</summary>
    /// <param name="text">The attribute value, or <see langword="null"/> when it is absent.</param>
    /// <param name="document">The document.</param>
    /// <param name="attribute">The qualified attribute name.</param>
    /// <param name="location">Where the attribute is, or <see langword="null"/>.</param>
    /// <returns>The angle from 0 to less than 360 degrees; zero when the attribute is absent or invalid.</returns>
    public static Angle Read(string? text, OdfReadContext document, string attribute, DiagnosticLocation? location)
    {
        ArgumentNullException.ThrowIfNull(document);
        return OdfAngle.TryRead(text, document.Options.UnitlessGradientAngles, WritesTenths(document.Generator), document.Scope, attribute, location, out Angle angle)
            ? angle.Normalize()
            : Angle.Zero;
    }
}

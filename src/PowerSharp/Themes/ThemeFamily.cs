// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Themes;

/// <summary>
/// The identity of the theme family that a theme belongs to (<c>thm15:themeFamily@name@id@vid</c>, spec 08 sections 3.3 and 4.1,
/// FR-THM-005): the family name, the GUID of the family and the GUID of the variant.
/// </summary>
/// <remarks>
/// PowerPoint uses the family to offer the variants of a theme. A theme whose colors, fonts, formats, defaults or variants are edited
/// is no longer the theme of that family, so <see cref="Theme.Family"/> is cleared by every edit of the theme unless the caller sets it
/// again. The record is immutable and has value equality.
/// </remarks>
/// <param name="Name">The family name (<c>name</c>), for example the name that the family has in PowerPoint's theme gallery.</param>
/// <param name="Id">The GUID of the family (<c>id</c>).</param>
/// <param name="VariantId">The GUID of the variant within the family (<c>vid</c>).</param>
public sealed record ThemeFamily(string Name, Guid Id, Guid VariantId);

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.SmartArt;

/// <summary>What the library knows about a color style or a quick style.</summary>
/// <param name="Name">The name of the <see cref="SmartArtColorStyle"/> or <see cref="SmartArtQuickStyle"/> member.</param>
/// <param name="UniqueId">The identifier (<c>@uniqueId</c> of the definition).</param>
/// <param name="Title">The English title in the gallery of PowerPoint.</param>
/// <param name="Category">The category in the file format, such as <c>accent1</c> or <c>3D</c>.</param>
/// <param name="IsAvailable">Whether the library has a definition.</param>
public sealed record SmartArtStyleInfo(string Name, string UniqueId, string Title, string Category, bool IsAvailable);

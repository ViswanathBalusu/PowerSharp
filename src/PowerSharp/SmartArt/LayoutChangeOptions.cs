// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.SmartArt;

/// <summary>How <see cref="SmartArtDiagram.SetLayout(SmartArtLayout, LayoutChangeOptions)"/> changes the layout.</summary>
/// <param name="KeepNodeFormatting">Whether formatting is kept for shapes whose presentation name is in the new layout.</param>
/// <param name="Library">The library of the definition; <see langword="null"/> for <see cref="SmartArtLibrary.BuiltIn"/>.</param>
public sealed record LayoutChangeOptions(bool KeepNodeFormatting = true, SmartArtLibrary? Library = null);

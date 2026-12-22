// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Text;

/// <summary>The fonts of the system, for calls that name no fonts. They are looked for once, at the first use, and stay for the life of the process.</summary>
internal static class SharedFonts
{
    private static readonly Lazy<FontProvider> s_provider = new(static () => FontProvider.Create());

    /// <summary>Gets the provider. It is safe to use from several threads.</summary>
    internal static IFontProvider Provider => s_provider.Value;
}

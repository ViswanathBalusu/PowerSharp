// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Resources;

namespace PowerSharp.Themes;

/// <summary>
/// The themes that ship with PowerSharp (spec 08 section 3.3, FR-THM-180 to FR-THM-185). They are written by the PowerSharp team, embedded in the library as theme parts and
/// read with the same reader as the themes of files.
/// </summary>
/// <remarks>
/// <para>Every call returns a new, detached theme that the caller may edit; no edit reaches another caller.</para>
/// <para>The class is safe to use from several threads.</para>
/// </remarks>
public static class BuiltInThemes
{
    internal const string DefaultName = "PowerSharp";
    private const string ResourcePrefix = "PowerSharp.Themes.";
    private const string ResourceSuffix = ".theme.xml";

    // The themes in the order of Names. Each is read once; a caller never gets the theme held here, only a copy.
    private static readonly string[] s_names = [DefaultName];
    private static readonly Lazy<Theme>[] s_themes = Array.ConvertAll(s_names, static name => new Lazy<Theme>(() => Read(name), LazyThreadSafetyMode.ExecutionAndPublication));

    /// <summary>Gets a new copy of the default theme, "PowerSharp", which has a dark color variant in <see cref="Theme.ExtraColorSchemes"/> (FR-THM-181, FR-THM-182).</summary>
    public static Theme Default => Shared.Clone();

    /// <summary>Gets the names of the built-in themes, which <see cref="Get"/> takes; the default theme is first.</summary>
    public static IReadOnlyList<string> Names { get; } = Array.AsReadOnly(s_names);

    /// <summary>Gets the default theme itself, for reading only: it must not be edited, attached or given to a caller of the library.</summary>
    internal static Theme Shared => s_themes[0].Value;

    /// <summary>Gets a new copy of a built-in theme.</summary>
    /// <param name="name">One of <see cref="Names"/>, compared ordinally.</param>
    /// <returns>The theme, which has no owner.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">There is no built-in theme of that name; the message lists the names.</exception>
    public static Theme Get(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        int index = Array.IndexOf(s_names, name);
        return index >= 0
            ? s_themes[index].Value.Clone()
            : throw new ArgumentException("There is no built-in theme '" + name + "'. The names are: " + string.Join(", ", s_names) + ".", nameof(name));
    }

    /// <summary>Opens the theme part of a built-in theme, which the default template uses too.</summary>
    /// <param name="name">One of <see cref="Names"/>.</param>
    /// <returns>The embedded XML.</returns>
    internal static Stream OpenResource(string name)
    {
        return EmbeddedXml.Open(ResourcePrefix + name + ResourceSuffix);
    }

    private static Theme Read(string name)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(OpenResource(name), "/ppt/theme/theme1.xml", ownsStream: true);
        return ThemePartReader.Read(context, reader)
            ?? throw new InvalidOperationException("The embedded theme " + name + " has no theme element.");
    }
}

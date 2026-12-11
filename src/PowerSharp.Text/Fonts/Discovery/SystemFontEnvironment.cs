// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Text.Fonts.Discovery;

/// <summary>The kind of host that font discovery runs on, as far as the folders of spec 12 section 6.2 are concerned.</summary>
internal enum FontHostPlatform
{
    /// <summary>Windows: the fonts folder of the system and the fonts folder of the user.</summary>
    Windows = 0,

    /// <summary>macOS and Mac Catalyst: the library folders of the system, the machine and the user.</summary>
    MacOS = 1,

    /// <summary>Linux and the other Unix systems: the XDG data folders, <c>~/.fonts</c> and the fontconfig directories.</summary>
    Unix = 2,

    /// <summary>Android: <c>/system/fonts</c> and <c>/product/fonts</c>.</summary>
    Android = 3,

    /// <summary>A platform without readable system fonts: browser-wasm, wasi-wasm, iOS, tvOS and watchOS (PS1216).</summary>
    None = 4,
}

/// <summary>
/// What font discovery needs to know about its host: the kind of platform, the environment variables and the special folders. The real
/// host is <see cref="Current"/>; tests build a fake one, so that the folder lists never depend on the machine (FR-TST-005).
/// </summary>
internal sealed class SystemFontEnvironment
{
    private static readonly Lazy<SystemFontEnvironment> s_current = new(CreateCurrent);

    private readonly Func<string, string?> _getVariable;
    private readonly Func<Environment.SpecialFolder, string> _getFolderPath;

    /// <summary>Initializes an environment.</summary>
    /// <param name="platform">The kind of host.</param>
    /// <param name="getVariable">Returns the value of an environment variable, or <see langword="null"/> when it is not set.</param>
    /// <param name="getFolderPath">Returns the path of a special folder, or an empty string when the host has none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="getVariable"/> or <paramref name="getFolderPath"/> is <see langword="null"/>.</exception>
    internal SystemFontEnvironment(FontHostPlatform platform, Func<string, string?> getVariable, Func<Environment.SpecialFolder, string> getFolderPath)
    {
        ArgumentNullException.ThrowIfNull(getVariable);
        ArgumentNullException.ThrowIfNull(getFolderPath);
        Platform = platform;
        _getVariable = getVariable;
        _getFolderPath = getFolderPath;
    }

    /// <summary>Gets the environment of the machine that the process runs on.</summary>
    internal static SystemFontEnvironment Current => s_current.Value;

    /// <summary>Gets the kind of host.</summary>
    internal FontHostPlatform Platform { get; }

    /// <summary>
    /// Gets the directory that holds the fontconfig file <c>fonts.conf</c> of the system (<c>/etc/fonts</c>). It is a property so that
    /// tests can point it at a temporary folder.
    /// </summary>
    internal string SystemFontconfigDirectory { get; init; } = "/etc/fonts";

    /// <summary>Gets the home directory of the user, or an empty string when the host reports none.</summary>
    internal string Home => _getFolderPath(Environment.SpecialFolder.UserProfile) ?? string.Empty;

    /// <summary>Gets the fonts folder of Windows, or an empty string.</summary>
    internal string WindowsFontsFolder => _getFolderPath(Environment.SpecialFolder.Fonts) ?? string.Empty;

    /// <summary>Gets the local application-data folder of the user (<c>%LOCALAPPDATA%</c>), or an empty string.</summary>
    internal string LocalApplicationData => _getFolderPath(Environment.SpecialFolder.LocalApplicationData) ?? string.Empty;

    /// <summary>Gets the value of an environment variable.</summary>
    /// <param name="name">The name of the variable.</param>
    /// <returns>The value, or <see langword="null"/> when the variable is not set.</returns>
    internal string? GetVariable(string name)
    {
        return _getVariable(name);
    }

    private static SystemFontEnvironment CreateCurrent()
    {
        return new SystemFontEnvironment(SystemFontFolders.DetectPlatform(), Environment.GetEnvironmentVariable, Environment.GetFolderPath);
    }
}

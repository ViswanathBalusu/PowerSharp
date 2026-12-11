// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Text.Fonts.Discovery;

/// <summary>
/// The operating-system defaults of font discovery (spec 12 section 6.2, FR-LYT-041, FR-PLT-013). This is the one file of font discovery
/// that may branch on the operating system (<c>eng/source-policy.json</c>); everything here is a default that options can override.
/// </summary>
/// <remarks>
/// The lists are computed from a <see cref="SystemFontEnvironment"/> and touch no file: whether a folder exists is decided when it is
/// scanned. Paths of Windows are written with <c>\</c> and the paths of every other platform with <c>/</c>, whatever machine computes
/// them, so that the lists are the same on every host that runs the same platform.
/// </remarks>
internal static class SystemFontFolders
{
    /// <summary>
    /// Gets the comparer for directory paths of the current file system: case-insensitive on Windows and macOS, whose default file systems
    /// ignore case, and ordinal elsewhere.
    /// </summary>
    internal static StringComparer PathComparer { get; } =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    /// <summary>Detects the kind of the host that the process runs on.</summary>
    /// <returns>The platform; <see cref="FontHostPlatform.None"/> where no system fonts can be read.</returns>
    internal static FontHostPlatform DetectPlatform()
    {
        if (OperatingSystem.IsBrowser() || OperatingSystem.IsWasi() || OperatingSystem.IsIOS() || OperatingSystem.IsTvOS() || OperatingSystem.IsWatchOS())
        {
            return FontHostPlatform.None;
        }

        if (OperatingSystem.IsAndroid())
        {
            return FontHostPlatform.Android;
        }

        if (OperatingSystem.IsWindows())
        {
            return FontHostPlatform.Windows;
        }

        if (OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst())
        {
            return FontHostPlatform.MacOS;
        }

        return FontHostPlatform.Unix;
    }

    /// <summary>Gets the default system font folders of a host, in the order of spec 12 section 6.2, without the fontconfig entries.</summary>
    /// <param name="environment">The host.</param>
    /// <returns>The folders, without duplicates; they need not exist. Empty for a platform without readable system fonts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="environment"/> is <see langword="null"/>.</exception>
    internal static IReadOnlyList<string> GetDefaultFolders(SystemFontEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var folders = new List<string>();
        switch (environment.Platform)
        {
            case FontHostPlatform.Windows:
                AddWindows(environment, folders);
                break;
            case FontHostPlatform.MacOS:
                AddMacOS(environment, folders);
                break;
            case FontHostPlatform.Unix:
                AddUnix(environment, folders);
                break;
            case FontHostPlatform.Android:
                folders.Add("/system/fonts");
                folders.Add("/product/fonts");
                break;
            default:
                break;
        }

        return folders;
    }

    /// <summary>
    /// Gets the fontconfig files whose <c>&lt;dir&gt;</c> and <c>&lt;include&gt;</c> entries are read as data (FR-LYT-042): the
    /// <c>fonts.conf</c> of the system and the <c>fonts.conf</c> below <c>$XDG_CONFIG_HOME/fontconfig</c>.
    /// </summary>
    /// <param name="environment">The host.</param>
    /// <returns>The files, which need not exist; empty unless the platform is Linux or another Unix system.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="environment"/> is <see langword="null"/>.</exception>
    internal static IReadOnlyList<string> GetFontconfigFiles(SystemFontEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        if (environment.Platform != FontHostPlatform.Unix)
        {
            return [];
        }

        var files = new List<string> { Combine(environment.SystemFontconfigDirectory, "fonts.conf") };
        string? configHome = GetConfigHome(environment);
        if (configHome is not null)
        {
            files.Add(configHome + "/fontconfig/fonts.conf");
        }

        return files;
    }

    /// <summary>Gets <c>$XDG_DATA_HOME</c>, or <c>~/.local/share</c> when it is not set or not an absolute path.</summary>
    /// <param name="environment">The host.</param>
    /// <returns>The folder without a trailing separator, or <see langword="null"/> when there is neither a variable nor a home directory.</returns>
    internal static string? GetDataHome(SystemFontEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        return UnixAbsolute(environment.GetVariable("XDG_DATA_HOME")) ?? HomeSubfolder(environment, ".local/share");
    }

    /// <summary>Gets <c>$XDG_CONFIG_HOME</c>, or <c>~/.config</c> when it is not set or not an absolute path.</summary>
    /// <param name="environment">The host.</param>
    /// <returns>The folder without a trailing separator, or <see langword="null"/> when there is neither a variable nor a home directory.</returns>
    internal static string? GetConfigHome(SystemFontEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        return UnixAbsolute(environment.GetVariable("XDG_CONFIG_HOME")) ?? HomeSubfolder(environment, ".config");
    }

    private static void AddWindows(SystemFontEnvironment environment, List<string> folders)
    {
        string fonts = environment.WindowsFontsFolder;
        if (fonts.Length > 0)
        {
            folders.Add(fonts);
        }

        string local = environment.LocalApplicationData.TrimEnd('\\', '/');
        if (local.Length > 0)
        {
            folders.Add(local + "\\Microsoft\\Windows\\Fonts");
        }
    }

    private static void AddMacOS(SystemFontEnvironment environment, List<string> folders)
    {
        folders.Add("/System/Library/Fonts");
        folders.Add("/System/Library/Fonts/Supplemental");
        folders.Add("/Library/Fonts");
        string? user = HomeSubfolder(environment, "Library/Fonts");
        if (user is not null)
        {
            folders.Add(user);
        }
    }

    private static void AddUnix(SystemFontEnvironment environment, List<string> folders)
    {
        string? dataHome = GetDataHome(environment);
        if (dataHome is not null)
        {
            AddUnique(folders, dataHome + "/fonts");
        }

        string dataDirs = environment.GetVariable("XDG_DATA_DIRS") is { Length: > 0 } configured ? configured : "/usr/local/share:/usr/share";
        foreach (string entry in dataDirs.Split(':'))
        {
            string? directory = UnixAbsolute(entry);
            if (directory is not null)
            {
                AddUnique(folders, directory + "/fonts");
            }
        }

        string? legacy = HomeSubfolder(environment, ".fonts");
        if (legacy is not null)
        {
            AddUnique(folders, legacy);
        }
    }

    private static void AddUnique(List<string> folders, string folder)
    {
        if (!folders.Contains(folder))
        {
            folders.Add(folder);
        }
    }

    private static string? HomeSubfolder(SystemFontEnvironment environment, string relative)
    {
        string home = environment.Home.TrimEnd('/', '\\');
        return home.Length == 0 ? null : home + "/" + relative;
    }

    /// <summary>
    /// Returns an absolute Unix path without trailing slashes (the root becomes the empty string, so that appending <c>/fonts</c> gives
    /// <c>/fonts</c>), or <see langword="null"/> for a missing or relative one.
    /// </summary>
    private static string? UnixAbsolute(string? path)
    {
        return string.IsNullOrEmpty(path) || path[0] != '/' ? null : path.TrimEnd('/');
    }

    private static string Combine(string directory, string name)
    {
        return directory.TrimEnd('/') + "/" + name;
    }
}

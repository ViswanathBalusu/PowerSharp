// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Eng.Native;

/// <summary>Finds the workspace, the cargo and rustup homes and the commit time for the native commands.</summary>
internal static class NativeEnvironment
{
    /// <summary>The Cargo workspace folder: the nearest <c>native</c> folder with a <c>Cargo.toml</c> at or above <paramref name="start"/>, or a folder that holds both <c>Cargo.toml</c> and <c>rust-toolchain.toml</c>.</summary>
    public static string? FindWorkspace(string start)
    {
        DirectoryInfo? directory = new(Path.GetFullPath(start));
        while (directory is not null)
        {
            string candidate = Path.Combine(directory.FullName, "native");
            if (File.Exists(Path.Combine(candidate, "Cargo.toml")) && File.Exists(Path.Combine(candidate, "rust-toolchain.toml")))
            {
                return candidate;
            }

            if (File.Exists(Path.Combine(directory.FullName, "Cargo.toml")) && File.Exists(Path.Combine(directory.FullName, "rust-toolchain.toml")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return null;
    }

    /// <summary><c>CARGO_HOME</c>, or <c>.cargo</c> in the user profile.</summary>
    public static string CargoHome()
    {
        return HomeFolder("CARGO_HOME", ".cargo");
    }

    /// <summary><c>RUSTUP_HOME</c>, or <c>.rustup</c> in the user profile.</summary>
    public static string RustupHome()
    {
        return HomeFolder("RUSTUP_HOME", ".rustup");
    }

    /// <summary>
    /// The commit time for <c>SOURCE_DATE_EPOCH</c>: the option, else the <c>SOURCE_DATE_EPOCH</c> variable, else
    /// <c>git log -1 --format=%ct</c> in the workspace. Returns <see langword="null"/> and a message when none works.
    /// </summary>
    public static (long? Epoch, string? Problem) ResolveSourceDateEpoch(string? option, string workspace)
    {
        if (option is not null)
        {
            return TryParseEpoch(option, "--source-date-epoch");
        }

        string? variable = Environment.GetEnvironmentVariable("SOURCE_DATE_EPOCH");
        if (!string.IsNullOrEmpty(variable))
        {
            return TryParseEpoch(variable, "SOURCE_DATE_EPOCH");
        }

        using StringWriter output = new(CultureInfo.InvariantCulture);
        using StringWriter error = new(CultureInfo.InvariantCulture);
        int exitCode = ToolProcess.Run("git", ["log", "-1", "--format=%ct"], workspace, new Dictionary<string, string>(), [], output, error);
        if (exitCode != 0)
        {
            return (null, "the commit time is unknown: pass --source-date-epoch or set SOURCE_DATE_EPOCH (git log failed: " + error.ToString().Trim() + ")");
        }

        return TryParseEpoch(output.ToString().Trim(), "git log");
    }

    private static (long? Epoch, string? Problem) TryParseEpoch(string text, string source)
    {
        return long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long epoch)
            ? (epoch, null)
            : (null, $"{source} gave '{text}', which is not a number of seconds since the Unix epoch");
    }

    private static string HomeFolder(string variable, string folder)
    {
        string? value = Environment.GetEnvironmentVariable(variable);
        if (!string.IsNullOrEmpty(value))
        {
            return Path.GetFullPath(value);
        }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), folder);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace PowerSharp.Eng.Native;

// T02.07.02 (FR-PLT-030, FR-PLT-033, NFR-NFR-203, spec 26 FR-NAT-213): the reproducible native build.
// NativeBuildPlanner turns the options into a NativeBuildPlan, which is data: the unit tests check it without
// cargo, and NativeBuildRunner executes it. The settings that are the same on every machine (the build-ID and
// timestamp linker flags) are in native/.cargo/config.toml; this file adds what depends on the machine and the commit.

/// <summary>What the build needs to know about the machine and the commit.</summary>
/// <param name="Rid">The RID to build.</param>
/// <param name="WorkspaceDirectory">The absolute path of the Cargo workspace (the <c>native</c> folder); cargo runs in it, so <c>rust-toolchain.toml</c> and <c>.cargo/config.toml</c> apply.</param>
/// <param name="TargetDirectory">The absolute path of the cargo target directory.</param>
/// <param name="CargoHome"><c>CARGO_HOME</c>, where registry sources live.</param>
/// <param name="RustupHome"><c>RUSTUP_HOME</c>, where toolchains live.</param>
/// <param name="SourceDateEpoch">The commit time in seconds since the Unix epoch.</param>
/// <param name="CargoExecutable">The cargo to run: <c>cargo</c> or a path.</param>
internal sealed record NativeBuildOptions(
    NativeRid Rid,
    string WorkspaceDirectory,
    string TargetDirectory,
    string CargoHome,
    string RustupHome,
    long SourceDateEpoch,
    string CargoExecutable = "cargo");

/// <summary>One <c>--remap-path-prefix=From=To</c> argument of rustc.</summary>
/// <param name="From">The absolute directory on this machine.</param>
/// <param name="To">The fixed path that replaces it in debug information, panic locations and <c>file!()</c>.</param>
internal sealed record PathRemap(string From, string To)
{
    /// <summary>The rustc argument.</summary>
    public string Argument => "--remap-path-prefix=" + From + "=" + To;
}

/// <summary>The command that builds one RID.</summary>
/// <param name="Executable">The cargo executable.</param>
/// <param name="Arguments">The arguments, one list item per process argument.</param>
/// <param name="WorkingDirectory">The workspace folder.</param>
/// <param name="Environment">Variables to set.</param>
/// <param name="RemovedVariables">Variables to remove, because they would replace the <c>rustflags</c> of <c>.cargo/config.toml</c> or the arguments above.</param>
/// <param name="Remaps">The path remappings, in the order rustc applies them (the last matching one wins).</param>
/// <param name="ArtifactPath">The path of the RID's native asset after the build.</param>
internal sealed record NativeBuildPlan(
    string Executable,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    IReadOnlyDictionary<string, string> Environment,
    IReadOnlyList<string> RemovedVariables,
    IReadOnlyList<PathRemap> Remaps,
    string ArtifactPath)
{
    /// <summary>The command as one line for logs.</summary>
    public string CommandLine
    {
        get
        {
            StringBuilder builder = new(Executable);
            foreach (string argument in Arguments)
            {
                bool quote = argument.AsSpan().IndexOfAny(" \t\"'") >= 0;
                builder.Append(' ').Append(quote ? "\"" + argument.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"" : argument);
            }

            return builder.ToString();
        }
    }
}

/// <summary>Builds the <see cref="NativeBuildPlan"/>.</summary>
internal static class NativeBuildPlanner
{
    /// <summary>The package of the library that carries the C ABI.</summary>
    public const string Package = "powersharp-render";

    /// <summary>The fixed path that replaces the workspace folder in every artifact.</summary>
    public const string RemappedWorkspace = "/powersharp/native";

    /// <summary>The fixed path that replaces a target directory outside the workspace.</summary>
    public const string RemappedTarget = "/powersharp/target";

    /// <summary>The fixed path that replaces <c>CARGO_HOME</c>.</summary>
    public const string RemappedCargoHome = "/cargo-home";

    /// <summary>The fixed path that replaces <c>RUSTUP_HOME</c>.</summary>
    public const string RemappedRustupHome = "/rustup-home";

    /// <summary>Creates the plan. Throws <see cref="ArgumentException"/> when a path cannot be written into a cargo <c>--config</c> value.</summary>
    public static NativeBuildPlan Create(NativeBuildOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        string workspace = Normalize(options.WorkspaceDirectory);
        string target = Normalize(options.TargetDirectory);
        string cargoHome = Normalize(options.CargoHome);
        string rustupHome = Normalize(options.RustupHome);

        List<PathRemap> remaps = [new(workspace, RemappedWorkspace)];
        if (!IsInside(target, workspace))
        {
            remaps.Add(new PathRemap(target, RemappedTarget));
        }

        remaps.Add(new PathRemap(cargoHome, RemappedCargoHome));
        remaps.Add(new PathRemap(rustupHome, RemappedRustupHome));

        // The remapping is added with --config, so that it is joined with the rustflags of .cargo/config.toml. The RUSTFLAGS
        // variable would replace those, and with them the build-ID and timestamp flags.
        IEnumerable<string> flagList = remaps.Select(static remap => remap.Argument);
        if (options.Rid.Triple.Contains("-apple-", StringComparison.Ordinal))
        {
            // The linker of Apple computes LC_UUID before the symbols are stripped, from a list of the object files too. Their paths
            // become relative to the workspace, where rustc runs. The dot stands for that folder with its links resolved, which the
            // linker compares with: a temporary folder of macOS is behind a link.
            flagList = flagList.Append("-Clink-arg=-Wl,-oso_prefix,.");
        }

        string flags = string.Join(", ", flagList.Select(static flag => "'" + flag + "'"));
        string rustflags = "target." + options.Rid.Triple + ".rustflags=[" + flags + "]";

        List<string> arguments =
        [
            "build",
            "--release",
            "--locked",
            "--target", options.Rid.Triple,
            "--package", Package,
            "--target-dir", target,
            "--config", rustflags,
        ];

        Dictionary<string, string> environment = new(StringComparer.Ordinal)
        {
            ["SOURCE_DATE_EPOCH"] = options.SourceDateEpoch.ToString(CultureInfo.InvariantCulture),
            ["CARGO_INCREMENTAL"] = "0",

            // The same list has the times of the object files, unless the linker of Apple is told to leave them out.
            ["ZERO_AR_DATE"] = "1",
            ["CARGO_HOME"] = cargoHome,
            ["RUSTUP_HOME"] = rustupHome,
            ["CARGO_TERM_COLOR"] = "never",
        };

        string tripleVariable = options.Rid.Triple.ToUpperInvariant().Replace('-', '_').Replace('.', '_');
        List<string> removed =
        [
            "RUSTFLAGS",
            "CARGO_ENCODED_RUSTFLAGS",
            "CARGO_BUILD_RUSTFLAGS",
            "CARGO_TARGET_" + tripleVariable + "_RUSTFLAGS",
            "CARGO_BUILD_TARGET",
            "CARGO_TARGET_DIR",
        ];

        string artifact = Path.Combine(target, options.Rid.Triple, "release", options.Rid.Artifact);
        return new NativeBuildPlan(options.CargoExecutable, arguments, workspace, environment, removed, remaps, artifact);
    }

    /// <summary>
    /// The full path of a folder with the links on the way to it resolved. rustc writes such paths into the debug information, so a
    /// path to remap needs the same form: the temporary folder of macOS is <c>/var/...</c>, which is a link to <c>/private/var/...</c>.
    /// Parts that do not exist stay as they are, and so do paths of Windows.
    /// </summary>
    public static string ResolveLinks(string path)
    {
        string full = Path.GetFullPath(path);
        if (OperatingSystem.IsWindows())
        {
            return full;
        }

        string resolved = "/";
        foreach (string part in full.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            string next = Path.Combine(resolved, part);
            string? target = Directory.Exists(next) ? new DirectoryInfo(next).ResolveLinkTarget(returnFinalTarget: true)?.FullName : null;

            // The target of a link can have links on its own way.
            resolved = target is null ? next : ResolveLinks(target);
        }

        return resolved;
    }

    private static string Normalize(string path)
    {
        string full = Path.GetFullPath(path);
        string trimmed = Path.TrimEndingDirectorySeparator(full);
        if (trimmed.AsSpan().IndexOfAny('\'', '\n', '\r') >= 0 || trimmed.Contains('=', StringComparison.Ordinal))
        {
            throw new ArgumentException($"The path '{path}' contains a quote, an equals sign or a line break and cannot be passed to cargo --config.", nameof(path));
        }

        return trimmed;
    }

    private static bool IsInside(string path, string folder)
    {
        StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return path.StartsWith(folder + Path.DirectorySeparatorChar, comparison) || string.Equals(path, folder, comparison);
    }
}

/// <summary>Runs a child process and forwards its output.</summary>
internal static class ToolProcess
{
    /// <summary>The exit code when the process could not be started.</summary>
    public const int CannotStart = -1;

    /// <summary>
    /// Runs the executable with the given environment changes and copies its standard output and standard error to the
    /// writers line by line. Returns the exit code, or <see cref="CannotStart"/> with a message on <paramref name="error"/>.
    /// </summary>
    public static int Run(
        string executable,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        IReadOnlyList<string> removedVariables,
        TextWriter output,
        TextWriter error)
    {
        ProcessStartInfo startInfo = new(executable)
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true,
        };

        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (string name in removedVariables)
        {
            startInfo.Environment.Remove(name);
        }

        foreach (KeyValuePair<string, string> pair in environment)
        {
            startInfo.Environment[pair.Key] = pair.Value;
        }

        try
        {
            using Process process = new() { StartInfo = startInfo };
            process.Start();
            process.StandardInput.Close();
            Task pumpOutput = Pump(process.StandardOutput, output);
            Task pumpError = Pump(process.StandardError, error);
            process.WaitForExit();
            Task.WaitAll(pumpOutput, pumpError);
            return process.ExitCode;
        }
        catch (System.ComponentModel.Win32Exception exception)
        {
            lock (error)
            {
                error.WriteLine($"cannot start '{executable}': {exception.Message}");
            }

            return CannotStart;
        }
    }

    private static Task Pump(StreamReader reader, TextWriter writer)
    {
        return Task.Run(() =>
        {
            string? line;
            while ((line = reader.ReadLine()) is not null)
            {
                lock (writer)
                {
                    writer.WriteLine(line);
                }
            }
        });
    }
}

/// <summary>Executes a <see cref="NativeBuildPlan"/>.</summary>
internal static class NativeBuildRunner
{
    /// <summary>Runs the build and returns the exit code of cargo, or <see cref="ToolProcess.CannotStart"/>.</summary>
    public static int Run(NativeBuildPlan plan, TextWriter output, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(plan);
        output.WriteLine($"native-build: {plan.CommandLine}");
        return ToolProcess.Run(plan.Executable, plan.Arguments, plan.WorkingDirectory, plan.Environment, plan.RemovedVariables, output, error);
    }
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Dependencies;
using PowerSharp.Eng.Packaging;

namespace PowerSharp.Eng.Commands;

/// <summary>
/// <c>powersharp-eng verify-packages [folder]</c>: checks every <c>.nupkg</c> of a pack run (default
/// <c>artifacts/packages</c>) against the layout of its kind in <c>eng/package-layouts.json</c>, and the dependencies of its
/// nuspec against <c>eng/dependency-allowlist.json</c> (FR-PLT-048, TR-PLT-003, T02.06.06; <see cref="PackageVerifier"/>).
/// Prints one line per defect and exits with 1 when there is any. A folder without packages is an error: verifying nothing
/// proves nothing.
/// </summary>
internal sealed class VerifyPackagesCommand : Command
{
    /// <summary>The folder the build entry point packs into.</summary>
    public const string DefaultFolder = "artifacts/packages";

    public override string Name => "verify-packages";

    public override string Summary => "check the content of every .nupkg against its package layout";

    public override int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        string? folder = null;
        string? layoutsFile = null;
        string? allowListFile = null;

        for (int i = 0; i < args.Count; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "--help" or "-h":
                    WriteUsage(output);
                    return ExitOk;
                case "--layouts" or "--allowlist":
                    if (i + 1 >= args.Count)
                    {
                        error.WriteLine($"powersharp-eng verify-packages: {arg} needs a value");
                        return ExitUsage;
                    }

                    i++;
                    if (arg == "--layouts")
                    {
                        layoutsFile = args[i];
                    }
                    else
                    {
                        allowListFile = args[i];
                    }

                    break;
                default:
                    if (arg.StartsWith("--", StringComparison.Ordinal))
                    {
                        error.WriteLine($"powersharp-eng verify-packages: unknown option '{arg}'");
                        return ExitUsage;
                    }

                    if (folder is not null)
                    {
                        error.WriteLine("powersharp-eng verify-packages: expected one package folder");
                        WriteUsage(error);
                        return ExitUsage;
                    }

                    folder = arg;
                    break;
            }
        }

        folder ??= DefaultFolder;
        layoutsFile ??= PackageLayouts.FindFile(Directory.GetCurrentDirectory());
        allowListFile ??= AllowList.FindFile(Directory.GetCurrentDirectory());
        if (layoutsFile is null)
        {
            error.WriteLine($"powersharp-eng verify-packages: {PackageLayouts.DefaultRelativePath} not found; run from the repository or pass --layouts");
            return ExitUsage;
        }

        if (allowListFile is null)
        {
            error.WriteLine($"powersharp-eng verify-packages: {AllowList.DefaultRelativePath} not found; run from the repository or pass --allowlist");
            return ExitUsage;
        }

        PackageLayouts layouts;
        AllowList allowList;
        try
        {
            layouts = PackageLayouts.Load(layoutsFile);
            allowList = AllowList.Load(allowListFile);
        }
        catch (PackageLayoutException exception)
        {
            WriteErrors(error, exception.Errors);
            return ExitUsage;
        }
        catch (AllowListException exception)
        {
            WriteErrors(error, exception.Errors);
            return ExitUsage;
        }

        PackageVerification verification;
        try
        {
            verification = new PackageVerifier(layouts, allowList).VerifyFolder(folder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"powersharp-eng verify-packages: {exception.Message}");
            return ExitUsage;
        }

        if (verification.PackagesVerified == 0 && verification.Findings.Count == 0)
        {
            error.WriteLine($"powersharp-eng verify-packages: no packages to verify in {folder}");
            return ExitUsage;
        }

        foreach (string skipped in verification.Skipped)
        {
            output.WriteLine($"note: {skipped} is a repository tool that is never published, not verified");
        }

        foreach (PackageFinding finding in verification.Findings)
        {
            output.WriteLine(finding.ToString());
        }

        if (verification.Passed)
        {
            output.WriteLine($"verify-packages: {PackageComparer.Plural(verification.PackagesVerified, "package")} verified, no findings");
            return ExitOk;
        }

        output.WriteLine($"verify-packages: {PackageComparer.Plural(verification.Findings.Count, "finding")} in {PackageComparer.Plural(verification.PackagesVerified, "verified package")}");
        return ExitFindings;
    }

    private static void WriteErrors(TextWriter error, IReadOnlyList<string> errors)
    {
        foreach (string message in errors)
        {
            error.WriteLine($"powersharp-eng verify-packages: {message}");
        }
    }

    private static void WriteUsage(TextWriter output)
    {
        output.WriteLine("usage: powersharp-eng verify-packages [folder] [--layouts <file>] [--allowlist <file>]");
        output.WriteLine($"  Checks every .nupkg of the folder (default {DefaultFolder}) against the layout of its kind in eng/package-layouts.json:");
        output.WriteLine("  required files (README, icon, LICENSE, notices, the assemblies of the kind), no other files, license expression MIT,");
        output.WriteLine("  a symbol package for libraries, and the nuspec dependencies against eng/dependency-allowlist.json.");
        output.WriteLine("  Exit codes: 0 no findings, 1 findings (one line each), 2 usage error, unreadable layouts or no packages.");
    }
}

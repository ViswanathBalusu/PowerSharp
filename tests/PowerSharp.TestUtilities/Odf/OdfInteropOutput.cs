// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Odf;

/// <summary>
/// Keeps the OpenDocument files that tests write when the environment variable <c>POWERSHARP_ODP_OUTPUT</c> names a folder, so that a job can open them in LibreOffice
/// (<c>eng/interop/odp-open-in-libreoffice.sh</c>, T23.22.03). Without the variable nothing is written.
/// </summary>
public static class OdfInteropOutput
{
    private const string Variable = "POWERSHARP_ODP_OUTPUT";

    /// <summary>Writes a file when a folder is named.</summary>
    /// <param name="group">The subfolder, such as <c>signed</c>.</param>
    /// <param name="name">The file name with its extension; characters that a file name cannot have become <c>_</c>.</param>
    /// <param name="content">The file.</param>
    public static void Keep(string group, string name, byte[] content)
    {
        ArgumentException.ThrowIfNullOrEmpty(group);
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(content);
        if (Environment.GetEnvironmentVariable(Variable) is not { Length: > 0 } root)
        {
            return;
        }

        string folder = Path.Combine(root, group);
        _ = Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, string.Concat(name.Select(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' ? c : '_'))), content);
    }
}

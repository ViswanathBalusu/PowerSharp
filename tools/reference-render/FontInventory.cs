// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Visual;

namespace PowerSharp.ReferenceRenderTool;

/// <summary>
/// The font files that PowerPoint could use (FR-TST-171, FR-TST-172): the name, size and SHA-256 of each, without the folder of the account. The fonts that PowerPoint loads
/// from the network on demand are in a folder of its own, which the tool does not read.
/// </summary>
/// <param name="Text">One line for each file, sorted.</param>
/// <param name="Added">The files that neither the system nor PowerPoint nor the bundled set brings.</param>
internal sealed record FontInventory(string Text, IReadOnlyList<string> Added)
{
    private static readonly string[] s_extensions = [".ttf", ".otf", ".ttc", ".otc", ".dfont"];

    /// <summary>Lists the fonts of this computer.</summary>
    /// <param name="platform">The platform of PowerPoint.</param>
    /// <param name="bundled">The bundled test fonts.</param>
    /// <returns>The list.</returns>
    public static FontInventory Read(string platform, TestFontSet bundled)
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return platform == ReferenceProvenance.Windows
            ? Read([("system", Environment.GetFolderPath(Environment.SpecialFolder.Fonts))], [("user", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts"))], bundled)
            : Read(
                [("system", "/System/Library/Fonts"), ("powerpoint", "/Applications/Microsoft PowerPoint.app/Contents/Resources/DFonts")],
                [("computer", "/Library/Fonts"), ("user", Path.Combine(home, "Library", "Fonts"))],
                bundled);
    }

    /// <summary>Lists the fonts of folders.</summary>
    /// <param name="own">The folders of the system and of PowerPoint, with a name for the list.</param>
    /// <param name="installed">The folders into which people install fonts.</param>
    /// <param name="bundled">The bundled test fonts.</param>
    /// <returns>The list. A folder that does not exist has no fonts.</returns>
    public static FontInventory Read(IReadOnlyList<(string Name, string Path)> own, IReadOnlyList<(string Name, string Path)> installed, TestFontSet bundled)
    {
        HashSet<string> known = [.. bundled.Fonts.Select(static font => font.Sha256)];
        List<string> lines = [];
        List<string> added = [];
        foreach (((string name, string path), bool isOwn) in own.Select(static folder => (folder, true)).Concat(installed.Select(static folder => (folder, false))))
        {
            if (!Directory.Exists(path))
            {
                continue;
            }

            foreach (string file in Directory.EnumerateFiles(path, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
                .Where(static file => s_extensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)))
            {
                using FileStream stream = File.OpenRead(file);
                string sha256 = Convert.ToHexStringLower(SHA256.HashData(stream));
                string relative = name + "/" + Path.GetRelativePath(path, file).Replace('\\', '/');
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"{relative}\t{stream.Length}\t{sha256}"));
                if (!isOwn && !known.Contains(sha256))
                {
                    added.Add(relative);
                }
            }
        }

        lines.Sort(StringComparer.Ordinal);
        added.Sort(StringComparer.Ordinal);
        StringBuilder text = new();
        foreach (string line in lines)
        {
            _ = text.Append(line).Append('\n');
        }

        return new FontInventory(text.ToString(), added);
    }

    /// <summary>Gets the bundled fonts that are in none of the folders.</summary>
    /// <param name="bundled">The bundled test fonts.</param>
    /// <returns>The families and styles.</returns>
    public IReadOnlyList<string> Missing(TestFontSet bundled)
    {
        return [.. bundled.Fonts.Where(font => !Text.Contains(font.Sha256, StringComparison.Ordinal)).Select(static font => font.Family + " " + font.Style)];
    }
}

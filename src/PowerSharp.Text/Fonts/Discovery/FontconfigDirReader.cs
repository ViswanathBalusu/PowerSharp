// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.Text.Fonts.Discovery;

/// <summary>
/// Reads the font directories that fontconfig files name (spec 12 FR-LYT-042): the <c>&lt;dir&gt;</c> entries of <c>fonts.conf</c> and of
/// the files that its <c>&lt;include&gt;</c> entries lead to. The files are read as data and nothing is executed: no fontconfig library,
/// no process, no DTD, no entity and no external resource (FR-LYT-041, FR-LYT-433).
/// </summary>
/// <remarks>
/// <para>
/// Only the children of the root <c>fontconfig</c> element count. A <c>&lt;dir&gt;</c> or <c>&lt;include&gt;</c> text may start with
/// <c>~</c>, which is the home directory. The attribute <c>prefix="xdg"</c> makes the path relative to <c>$XDG_DATA_HOME</c> (for a
/// directory) or <c>$XDG_CONFIG_HOME</c> (for an include), <c>prefix="relative"</c> relative to the directory of the file that holds the
/// element. An include without a prefix that is not absolute is relative to that directory too. A directory that is not absolute
/// after that, and any <c>prefix="cwd"</c> entry, is ignored, because the process directory would make the result depend on where the
/// process was started. An included directory contributes its <c>*.conf</c> files in ordinal order of their names; a missing,
/// unreadable or malformed file contributes nothing, like fontconfig itself.
/// </para>
/// <para>
/// The spec registers no limits for configuration files, so the reader bounds its own work: a file of at most
/// <see cref="MaxConfigFileSize"/> bytes, include chains of at most <see cref="MaxIncludeDepth"/> levels, at most
/// <see cref="MaxConfigFiles"/> files and at most <see cref="MaxDirectories"/> directories; a file that is included twice is read once.
/// </para>
/// </remarks>
internal static class FontconfigDirReader
{
    /// <summary>The largest configuration file that is read, in bytes: 1 MiB (real files are a few kilobytes).</summary>
    internal const long MaxConfigFileSize = 1024 * 1024;

    /// <summary>The deepest chain of <c>&lt;include&gt;</c> entries: 8.</summary>
    internal const int MaxIncludeDepth = 8;

    /// <summary>The most configuration files that one read opens: 512.</summary>
    internal const int MaxConfigFiles = 512;

    /// <summary>The most directories that one read returns: 4,096.</summary>
    internal const int MaxDirectories = 4096;

    /// <summary>Reads the font directories that configuration files name.</summary>
    /// <param name="configFiles">The files to start from, in order, normally <see cref="SystemFontFolders.GetFontconfigFiles"/>.</param>
    /// <param name="environment">The host, for the home directory and the XDG folders.</param>
    /// <param name="cancellationToken">A token that stops the read.</param>
    /// <returns>The absolute directories without trailing separators and duplicates, in the order that the files name them.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configFiles"/> or <paramref name="environment"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    internal static IReadOnlyList<string> ReadDirectories(IEnumerable<string> configFiles, SystemFontEnvironment environment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configFiles);
        ArgumentNullException.ThrowIfNull(environment);
        var walk = new Walk(environment, cancellationToken);
        foreach (string file in configFiles)
        {
            walk.ReadFile(file, 0);
        }

        return walk.Directories;
    }

    private sealed class Walk
    {
        private readonly SystemFontEnvironment _environment;
        private readonly CancellationToken _cancellationToken;
        private readonly HashSet<string> _readFiles = new(SystemFontFolders.PathComparer);
        private readonly HashSet<string> _seenDirectories = new(StringComparer.Ordinal);

        internal Walk(SystemFontEnvironment environment, CancellationToken cancellationToken)
        {
            _environment = environment;
            _cancellationToken = cancellationToken;
        }

        internal List<string> Directories { get; } = [];

        internal void ReadFile(string path, int depth)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            if (depth > MaxIncludeDepth || _readFiles.Count >= MaxConfigFiles)
            {
                return;
            }

            string full;
            try
            {
                full = Path.GetFullPath(path);
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return;
            }

            if (!_readFiles.Add(full))
            {
                return;
            }

            XDocument? document = Load(full);
            if (document?.Root is not { } root || !string.Equals(root.Name.LocalName, "fontconfig", StringComparison.Ordinal))
            {
                return;
            }

            string configDirectory = Path.GetDirectoryName(full) ?? string.Empty;
            foreach (XElement element in root.Elements())
            {
                _cancellationToken.ThrowIfCancellationRequested();
                string text = element.Value.Trim();
                string? prefix = (string?)element.Attribute("prefix");
                switch (element.Name.LocalName)
                {
                    case "dir":
                        AddDirectory(ResolveDirectory(text, prefix, configDirectory));
                        break;
                    case "include":
                        Include(ResolveInclude(text, prefix, configDirectory), depth);
                        break;
                    default:
                        break;
                }
            }
        }

        private static XDocument? Load(string path)
        {
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1, FileOptions.SequentialScan);
                if (stream.Length > MaxConfigFileSize)
                {
                    return null;
                }

                // PS-XML-DTD-IGNORE: every fonts.conf starts with a DOCTYPE (FR-LYT-042), which DtdProcessing.Prohibit would reject; the
                // declaration is skipped unprocessed, so the DTD it names is never loaded and no entity is declared or expanded.
                var settings = new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Ignore,
                    XmlResolver = null,
                    MaxCharactersInDocument = MaxConfigFileSize,
                    IgnoreComments = true,
                    IgnoreProcessingInstructions = true,
                };
                using var reader = XmlReader.Create(stream, settings);
                return XDocument.Load(reader, LoadOptions.None);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or XmlException or ArgumentException or NotSupportedException)
            {
                return null;
            }
        }

        private void Include(string? target, int depth)
        {
            if (target is null || target.Length == 0)
            {
                return;
            }

            if (Directory.Exists(target))
            {
                foreach (string file in ListConfigFiles(target))
                {
                    ReadFile(file, depth + 1);
                }
            }
            else
            {
                ReadFile(target, depth + 1);
            }
        }

        private static List<string> ListConfigFiles(string directory)
        {
            var files = new List<string>();
            try
            {
                foreach (string file in Directory.EnumerateFiles(directory, "*.conf"))
                {
                    if (!Path.GetFileName(file).StartsWith('.'))
                    {
                        files.Add(file);
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // An unreadable directory contributes what it yielded before the fault.
            }

            files.Sort(static (left, right) => string.CompareOrdinal(Path.GetFileName(left), Path.GetFileName(right)));
            return files;
        }

        private string? ResolveDirectory(string text, string? prefix, string configDirectory)
        {
            string? path = Resolve(text, prefix, configDirectory, SystemFontFolders.GetDataHome(_environment), relativeWithoutPrefix: false);
            return path is not null && Path.IsPathRooted(path) ? Normalize(path) : null;
        }

        private string? ResolveInclude(string text, string? prefix, string configDirectory)
        {
            return Resolve(text, prefix, configDirectory, SystemFontFolders.GetConfigHome(_environment), relativeWithoutPrefix: true);
        }

        private string? Resolve(string text, string? prefix, string configDirectory, string? xdgHome, bool relativeWithoutPrefix)
        {
            if (text.Length == 0)
            {
                return null;
            }

            switch (prefix)
            {
                case "xdg":
                    return xdgHome is null ? null : xdgHome + "/" + text.TrimStart('/');
                case "cwd":
                    return null;
                case "relative":
                    return Path.Combine(configDirectory, text);
                default:
                    break;
            }

            if (text == "~" || text.StartsWith("~/", StringComparison.Ordinal))
            {
                string home = _environment.Home.TrimEnd('/', '\\');
                return home.Length == 0 ? null : home + text[1..];
            }

            if (text[0] == '/')
            {
                return text;
            }

            return relativeWithoutPrefix ? Path.Combine(configDirectory, text) : null;
        }

        private static string Normalize(string path)
        {
            string root = Path.GetPathRoot(path) ?? string.Empty;
            return path.Length > root.Length ? path.TrimEnd('/', '\\') : path;
        }

        private void AddDirectory(string? directory)
        {
            if (directory is not null && Directories.Count < MaxDirectories && _seenDirectories.Add(directory))
            {
                Directories.Add(directory);
            }
        }
    }
}

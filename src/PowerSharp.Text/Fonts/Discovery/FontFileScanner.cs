// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Text.Diagnostics;

namespace PowerSharp.Text.Fonts.Discovery;

/// <summary>A font file that discovery found: where it is and what the file system says about it (FR-LYT-044), before anybody reads it.</summary>
/// <param name="Path">The full path of the file.</param>
/// <param name="Length">The size of the file in bytes, at most <c>Font.MaxFileSize</c>.</param>
/// <param name="LastWriteTimeUtc">The time of the last write in UTC.</param>
/// <param name="IsSystem"><see langword="true"/> when the file was found in a system font folder, <see langword="false"/> when the caller named its folder or the file.</param>
internal readonly record struct FontFileEntry(string Path, long Length, DateTime LastWriteTimeUtc, bool IsSystem);

/// <summary>
/// Finds the font files of a <see cref="FontSources"/> by enumerating folders (spec 12 section 4.2, FR-LYT-040 to FR-LYT-043, FR-LYT-050,
/// FR-LYT-434): the folders of the caller, recursively, then the files of the caller, then the system folders of section 6.2. It lists
/// files and reads none of them; the font index parses what it lists.
/// </summary>
/// <remarks>
/// <para>
/// A file is a candidate when its extension is <c>.ttf</c>, <c>.otf</c>, <c>.ttc</c>, <c>.otc</c>, <c>.woff</c> or <c>.woff2</c>,
/// whatever its case; a file that the caller names in <see cref="FontSources.Files"/> is a candidate whatever its extension. Only
/// candidates count towards <c>Font.MaxFilesScanned</c>. A directory is read in a fixed order, its files and then its subdirectories,
/// each in ordinal order of their names, so that the result does not depend on the order of the file system. A file that is reachable
/// twice is listed once. Hidden and system files are listed too: the fonts folder of Windows holds them.
/// </para>
/// <para>
/// The limits are the ones of <see cref="DirectoryTraversalGuard"/>: a file beyond the file limit ends the whole scan with one PS1209,
/// a file above the size limit is skipped with PS1201, and a directory that is a cycle or too deep is skipped. A folder or a file that
/// the caller names and that cannot be read is skipped with PS1201; a system folder that does not exist is no event, as most hosts miss
/// some of them. When the host has no readable system fonts and the sources ask for them, the scan reports PS1216 once and finds no
/// system file. Cancellation throws <see cref="OperationCanceledException"/>.
/// </para>
/// <para>This type uses the file system and nothing else: it starts no process, calls no platform font API and reads no registry (FR-LYT-041).</para>
/// </remarks>
internal sealed class FontFileScanner
{
    private static readonly string[] s_fontExtensions = [".ttf", ".otf", ".ttc", ".otc", ".woff", ".woff2"];

    private static readonly EnumerationOptions s_enumeration = new()
    {
        RecurseSubdirectories = false,
        IgnoreInaccessible = true,
        AttributesToSkip = 0,
        ReturnSpecialDirectories = false,
    };

    private readonly DiagnosticsReporter _reporter;
    private readonly DirectoryTraversalGuard _guard;
    private readonly Func<FileInfo, long> _measure;
    private readonly CancellationToken _cancellationToken;
    private readonly HashSet<string> _listedFiles = new(SystemFontFolders.PathComparer);
    private readonly List<FontFileEntry> _entries = [];

    private FontFileScanner(DiagnosticsReporter reporter, DirectoryTraversalGuard guard, Func<FileInfo, long> measure, CancellationToken cancellationToken)
    {
        _reporter = reporter;
        _guard = guard;
        _measure = measure;
        _cancellationToken = cancellationToken;
    }

    /// <summary>Finds the font files of the sources.</summary>
    /// <param name="sources">The folders, files and the system-fonts switch of the caller. Memory fonts and document fonts are not files and are ignored here.</param>
    /// <param name="reporter">The reporter for PS1201, PS1209 and PS1216.</param>
    /// <param name="environment">The host whose system folders are scanned; <see langword="null"/> is <see cref="SystemFontEnvironment.Current"/>. Tests pass a fake.</param>
    /// <param name="guard">The limits of the walk; <see langword="null"/> creates one for this scan. Tests pass a guard that is already near a limit.</param>
    /// <param name="measure">Returns the size of a file; <see langword="null"/> reads it from the file system. Tests pass a fake that reports huge files.</param>
    /// <param name="cancellationToken">A token that stops the scan.</param>
    /// <returns>The files in scan order: the folders of the caller, the files of the caller, the system folders.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sources"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    internal static IReadOnlyList<FontFileEntry> Scan(
        FontSources sources,
        DiagnosticsReporter reporter,
        SystemFontEnvironment? environment = null,
        DirectoryTraversalGuard? guard = null,
        Func<FileInfo, long>? measure = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(reporter);
        var scanner = new FontFileScanner(reporter, guard ?? new DirectoryTraversalGuard(reporter), measure ?? MeasureFile, cancellationToken);
        scanner.Run(sources, environment ?? SystemFontEnvironment.Current);
        return scanner._entries;
    }

    /// <summary>
    /// Gets the system font folders of a host: the defaults of spec 12 section 6.2 and, on Linux and the other Unix systems, the
    /// directories that the fontconfig files name (FR-LYT-042). It reads fontconfig files and nothing else.
    /// </summary>
    /// <param name="environment">The host.</param>
    /// <param name="cancellationToken">A token that stops the read of the fontconfig files.</param>
    /// <returns>The folders without duplicates, in scan order; they need not exist.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="environment"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    internal static IReadOnlyList<string> GetSystemFolders(SystemFontEnvironment environment, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(environment);
        List<string> folders = [.. SystemFontFolders.GetDefaultFolders(environment)];
        IReadOnlyList<string> configFiles = SystemFontFolders.GetFontconfigFiles(environment);
        if (configFiles.Count > 0)
        {
            var known = new HashSet<string>(folders, StringComparer.Ordinal);
            foreach (string directory in FontconfigDirReader.ReadDirectories(configFiles, environment, cancellationToken))
            {
                if (known.Add(directory))
                {
                    folders.Add(directory);
                }
            }
        }

        return folders;
    }

    private static long MeasureFile(FileInfo file)
    {
        return file.Length;
    }

    private static bool IsFontFile(string name)
    {
        string extension = Path.GetExtension(name);
        foreach (string candidate in s_fontExtensions)
        {
            if (string.Equals(extension, candidate, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private void Run(FontSources sources, SystemFontEnvironment environment)
    {
        foreach (string folder in sources.Folders)
        {
            if (_guard.IsStopped)
            {
                return;
            }

            ScanFolder(folder, isSystem: false, mustExist: true);
        }

        foreach (string file in sources.Files)
        {
            if (_guard.IsStopped)
            {
                return;
            }

            ScanNamedFile(file);
        }

        if (!sources.IncludeSystemFonts)
        {
            return;
        }

        if (environment.Platform == FontHostPlatform.None)
        {
            DiagnosticDescriptor none = DiagnosticDescriptors.NoSystemFontsCanBeRead;
            if (_reporter.IsEnabled(none))
            {
                _reporter.Report(none, deduplicationKey: "Font.NoSystemFonts");
            }

            return;
        }

        foreach (string folder in GetSystemFolders(environment, _cancellationToken))
        {
            if (_guard.IsStopped)
            {
                return;
            }

            ScanFolder(folder, isSystem: true, mustExist: false);
        }
    }

    private void ScanFolder(string folder, bool isSystem, bool mustExist)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        string full;
        try
        {
            full = Path.GetFullPath(folder);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            ReportUnusable(folder, "The font folder name is not a valid path.");
            return;
        }

        if (!Directory.Exists(full))
        {
            if (mustExist)
            {
                ReportUnusable(full, "The font folder does not exist or cannot be read.");
            }

            return;
        }

        Walk(full, 0, isSystem);
    }

    private void Walk(string directory, int depth, bool isSystem)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        if (_guard.IsStopped || _guard.Admit(directory, depth) != DirectoryAdmission.Enter)
        {
            return;
        }

        var files = new List<FileInfo>();
        var directories = new List<DirectoryInfo>();
        try
        {
            foreach (FileSystemInfo child in new DirectoryInfo(directory).EnumerateFileSystemInfos("*", s_enumeration))
            {
                if (child is DirectoryInfo subdirectory)
                {
                    directories.Add(subdirectory);
                }
                else if (child is FileInfo file && IsFontFile(file.Name))
                {
                    files.Add(file);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A directory that cannot be listed completely contributes what it yielded.
        }

        files.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));
        directories.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));
        foreach (FileInfo file in files)
        {
            if (!List(file, isSystem) && _guard.IsStopped)
            {
                return;
            }
        }

        foreach (DirectoryInfo subdirectory in directories)
        {
            Walk(subdirectory.FullName, depth + 1, isSystem);
            if (_guard.IsStopped)
            {
                return;
            }
        }
    }

    private void ScanNamedFile(string path)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        FileInfo file;
        try
        {
            file = new FileInfo(Path.GetFullPath(path));
            if (!file.Exists)
            {
                ReportUnusable(file.FullName, "The font file does not exist or cannot be read.");
                return;
            }
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException or IOException or UnauthorizedAccessException)
        {
            ReportUnusable(path, "The font file name is not a valid path.");
            return;
        }

        List(file, isSystem: false);
    }

    /// <summary>Lists one file when the limits allow it. Returns <see langword="true"/> when it was listed.</summary>
    private bool List(FileInfo file, bool isSystem)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        string full = file.FullName;
        if (_listedFiles.Contains(full))
        {
            return false;
        }

        long length;
        DateTime lastWrite;
        try
        {
            // The size and the time of a link are its own; those of the font are at its target.
            FileInfo content = file.LinkTarget is null ? file : new FileInfo(DirectoryTraversalGuard.ResolveRealPath(full));
            if (!content.Exists || (!ReferenceEquals(content, file) && content.LinkTarget is not null))
            {
                return false;
            }

            length = _measure(content);
            lastWrite = content.LastWriteTimeUtc;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A file that disappeared during the scan.
            return false;
        }

        if (!_guard.TryAdmitFile(full, length))
        {
            return false;
        }

        _listedFiles.Add(full);
        _entries.Add(new FontFileEntry(full, length, lastWrite, isSystem));
        return true;
    }

    private void ReportUnusable(string path, string reason)
    {
        DiagnosticDescriptor unusable = DiagnosticDescriptors.FontFileOrFaceUnusable;
        if (_reporter.IsEnabled(unusable))
        {
            _reporter.Report(unusable, new DiagnosticLocation(PartName: path), [new("reason", reason)], deduplicationKey: "Font.Discovery@" + path);
        }
    }
}

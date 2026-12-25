// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace PowerSharp.DeckAsCode;

/// <summary>
/// The folder of a deck as code (spec 40 FR-ENH-020, FR-ENH-406). Its names are untrusted: only the names of the layout are ever put together with the folder, nothing else may be in it, and no
/// link is followed.
/// </summary>
internal static class DeckCodeFolder
{
    private static readonly EnumerationOptions s_all = new() { AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = false, MatchType = MatchType.Simple };

    private static readonly string[] s_folders = [.. DeckCode.PageFolders, DeckCode.MediaFolder];

    /// <summary>Writes the files, and removes those of an earlier export that the deck does not have any more.</summary>
    public static void Write(DeckCode code, string folder)
    {
        string root = Path.GetFullPath(folder);
        _ = Directory.CreateDirectory(root);
        var files = new SortedDictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal)
        {
            [DeckCode.DeckFile] = CanonicalJsonWriter.Write(code.Deck, DeckAsCodeJsonContext.Default.DeckDocumentContract),
        };
        foreach ((string path, PageDocumentContract page) in code.Pages)
        {
            files.Add(path, CanonicalJsonWriter.Write(page, DeckAsCodeJsonContext.Default.PageDocumentContract));
        }

        foreach ((string name, ReadOnlyMemory<byte> media) in code.Media)
        {
            files.Add(DeckCode.MediaFolder + "/" + name, media);
        }

        foreach (string name in s_folders)
        {
            string path = Path.Combine(root, name);
            if (Directory.Exists(path) || File.Exists(path))
            {
                RefuseLink(new DirectoryInfo(path), name);
            }

            if (files.Keys.Any(file => file.StartsWith(name + "/", StringComparison.Ordinal)))
            {
                _ = Directory.CreateDirectory(path);
            }

            if (!Directory.Exists(path))
            {
                continue;
            }

            foreach (FileInfo old in new DirectoryInfo(path).EnumerateFiles("*", s_all).ToArray())
            {
                string relative = name + "/" + old.Name;
                RefuseLink(old, relative);
                if (!files.ContainsKey(relative) && IsOfLayout(name, old.Name))
                {
                    old.Delete();
                }
            }
        }

        RefuseLink(new FileInfo(Path.Combine(root, DeckCode.DeckFile)), DeckCode.DeckFile);
        foreach ((string path, ReadOnlyMemory<byte> content) in files)
        {
            using var stream = new FileStream(Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar)), FileMode.Create, FileAccess.Write, FileShare.None);
            stream.Write(content.Span);
        }
    }

    /// <summary>Reads the files.</summary>
    /// <exception cref="DeckAsCodeException">A file is missing, too large, a link or not of the layout, or does not pass the schema.</exception>
    public static DeckCode Read(string folder, DeckAsCodeLimits limits)
    {
        var root = new DirectoryInfo(Path.GetFullPath(folder));
        if (!root.Exists)
        {
            throw new DirectoryNotFoundException("There is no folder '" + folder + "'.");
        }

        List<(string Path, FileInfo File)> files = List(root, limits);
        if (files.Find(static file => file.Path == DeckCode.DeckFile).File is not { } deckFile)
        {
            throw DeckAsCodeException.Create(DeckCode.DeckFile, string.Empty, "The folder does not have this file.");
        }

        long total = 0;
        var documents = new List<JsonDocument>();
        try
        {
            JsonElement deck = Parse(DeckCode.DeckFile, deckFile);
            var pages = new SortedDictionary<string, JsonElement>(StringComparer.Ordinal);
            var media = new SortedDictionary<string, ReadOnlyMemory<byte>>(StringComparer.Ordinal);
            foreach ((string path, FileInfo file) in files)
            {
                if (DeckCode.IsPagePath(path))
                {
                    pages.Add(path, Parse(path, file));
                }
                else if (path != DeckCode.DeckFile)
                {
                    byte[] content = Load(path, file, limits.MaxTotalBytes);
                    DeckCodeJson.CheckHash(file.Name, content, path, string.Empty);
                    media.Add(file.Name, content);
                }
            }

            (DeckDocumentContract contract, SortedDictionary<string, PageDocumentContract> read) = DeckCodeJson.Read(deck, pages);
            return new DeckCode { Deck = contract, Pages = read, Media = media };
        }
        finally
        {
            documents.ForEach(static document => document.Dispose());
        }

        JsonElement Parse(string path, FileInfo file)
        {
            JsonDocument document = DeckCodeJson.Parse(Load(path, file, limits.MaxJsonBytes), path);
            documents.Add(document);
            return document.RootElement;
        }

        // A file can grow while it is read, so the bytes count and not only the length that the folder gives.
        byte[] Load(string path, FileInfo file, long most)
        {
            using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read);
            most = Math.Min(most, limits.MaxTotalBytes - total);
            if (stream.Length > most)
            {
                throw TooLarge(path);
            }

            using var content = new MemoryStream((int)Math.Min(stream.Length, 1 << 20));
            byte[] buffer = new byte[81_920];
            for (int read; (read = stream.Read(buffer)) > 0;)
            {
                if (content.Length + read > most)
                {
                    throw TooLarge(path);
                }

                content.Write(buffer, 0, read);
            }

            total += content.Length;
            return content.ToArray();
        }

        static DeckAsCodeException TooLarge(string path)
        {
            return DeckAsCodeException.Create(path, string.Empty, "The file is larger than an import reads.");
        }
    }

    private static List<(string Path, FileInfo File)> List(DirectoryInfo root, DeckAsCodeLimits limits)
    {
        var files = new List<(string Path, FileInfo File)>();
        foreach (FileSystemInfo entry in root.EnumerateFileSystemInfos("*", s_all))
        {
            if (entry.Name.StartsWith('.'))
            {
                // Version control keeps its own files beside the deck, such as ".git" and ".gitattributes". They are not opened.
                continue;
            }

            RefuseLink(entry, entry.Name);
            if (entry is FileInfo file && file.Name == DeckCode.DeckFile)
            {
                Add(file.Name, file);
            }
            else if (entry is DirectoryInfo folder && s_folders.Contains(folder.Name, StringComparer.Ordinal))
            {
                foreach (FileSystemInfo inside in folder.EnumerateFileSystemInfos("*", s_all))
                {
                    string path = folder.Name + "/" + inside.Name;
                    RefuseLink(inside, path);
                    Add(path, inside is FileInfo content && IsOfLayout(folder.Name, inside.Name) ? content : throw NotOfLayout(path));
                }
            }
            else
            {
                throw NotOfLayout(entry.Name);
            }
        }

        files.Sort(static (first, second) => string.CompareOrdinal(first.Path, second.Path));
        return files;

        void Add(string path, FileInfo file)
        {
            if (files.Count >= limits.MaxFiles)
            {
                throw DeckAsCodeException.Create(path, string.Empty, "The folder has more files than an import reads.");
            }

            files.Add((path, file));
        }

        static DeckAsCodeException NotOfLayout(string path)
        {
            return DeckAsCodeException.Create(path, string.Empty, "The layout of a deck as code has no such file. Names that start with a period are left alone.");
        }
    }

    private static bool IsOfLayout(string folder, string name)
    {
        return folder == DeckCode.MediaFolder ? DeckCode.IsMediaName(name) : DeckCode.IsPagePath(folder + "/" + name);
    }

    private static void RefuseLink(FileSystemInfo entry, string path)
    {
        if (entry.LinkTarget is not null || (entry.Exists && (entry.Attributes & FileAttributes.ReparsePoint) != 0))
        {
            throw DeckAsCodeException.Create(path, string.Empty, "It is a link, which is not followed.");
        }
    }
}

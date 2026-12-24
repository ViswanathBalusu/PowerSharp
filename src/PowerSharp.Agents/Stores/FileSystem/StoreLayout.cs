// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace PowerSharp.Agents.Stores.FileSystem;

/// <summary>
/// Where the files of the stores lie (spec 41 section 5.7). A path is made of fixed names, of IDs that have the form of <see cref="EntityId"/>, and of SHA-256
/// digests of what somebody else chose: the ID of a principal and the ID of a thread. Nothing else can get into one (SR-AGT-040).
/// </summary>
internal sealed class StoreLayout(string root)
{
    internal const string WorkspaceFile = "workspace.json";
    internal const string DeckFile = "deck.pptx";
    internal const string LogFile = "oplog.jsonl";
    internal const string ContentFile = "content";
    internal const string MetaFile = "meta.json";
    internal const string SnapshotDeckEnd = ".pptx";
    internal const string SnapshotInfoEnd = ".json";

    internal string Lock => Path.Combine(root, "lock");

    internal string Principals => Path.Combine(root, "principals");

    internal string PrincipalDirectory(Principal principal)
    {
        return Path.Combine(Principals, Digest(principal.Id));
    }

    internal string PrincipalFile(Principal principal)
    {
        return Path.Combine(PrincipalDirectory(principal), "principal.json");
    }

    internal string Workspaces(Principal principal)
    {
        return WorkspacesOf(PrincipalDirectory(principal));
    }

    internal static string WorkspacesOf(string principalDirectory)
    {
        return Path.Combine(principalDirectory, "workspaces");
    }

    internal string Workspace(Principal principal, string workspaceId)
    {
        return Path.Combine(Workspaces(principal), Require(workspaceId, EntityKind.Workspace));
    }

    internal static string Threads(string workspaceDirectory)
    {
        return Path.Combine(workspaceDirectory, "threads");
    }

    internal static string Thread(string workspaceDirectory, string threadId)
    {
        return Path.Combine(Threads(workspaceDirectory), Digest(threadId) + ".json");
    }

    internal static string Files(string workspaceDirectory, StoredFileKind kind)
    {
        return Path.Combine(workspaceDirectory, kind == StoredFileKind.Upload ? "uploads" : "artifacts");
    }

    internal static string FileDirectory(string workspaceDirectory, string fileId)
    {
        StoredFileKind kind = EntityId.Is(fileId, EntityKind.Upload) ? StoredFileKind.Upload : StoredFileKind.Artifact;
        return Path.Combine(Files(workspaceDirectory, kind), Require(fileId, EntityOf(kind)));
    }

    internal static string Snapshots(string workspaceDirectory)
    {
        return Path.Combine(workspaceDirectory, "snapshots");
    }

    /// <summary>The deck of a snapshot. It is there before the file of <see cref="SnapshotInfo"/>, which makes it one, and after it.</summary>
    internal static string SnapshotDeck(string workspaceDirectory, int number)
    {
        return Path.Combine(Snapshots(workspaceDirectory), Name(number) + SnapshotDeckEnd);
    }

    internal static string SnapshotInfo(string workspaceDirectory, int number)
    {
        return Path.Combine(Snapshots(workspaceDirectory), Name(number) + SnapshotInfoEnd);
    }

    /// <summary>Reads the number in the name of a file of a snapshot.</summary>
    /// <returns>The number, or <see langword="null"/> for any other name.</returns>
    internal static int? SnapshotNumber(string file, string end)
    {
        return file.EndsWith(end, StringComparison.Ordinal)
            && int.TryParse(file.AsSpan(0, file.Length - end.Length), NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            && number > 0
            && file == Name(number) + end
            ? number
            : null;
    }

    private static string Name(int number)
    {
        return number.ToString(CultureInfo.InvariantCulture);
    }

    internal static EntityKind EntityOf(StoredFileKind kind)
    {
        return kind == StoredFileKind.Upload ? EntityKind.Upload : EntityKind.Artifact;
    }

    internal static bool IsFileId(string fileId)
    {
        return EntityId.Is(fileId, EntityKind.Upload) || EntityId.Is(fileId, EntityKind.Artifact);
    }

    /// <summary>The digest of a text that has a UTF-8 form of its own; of any other, two could have the same.</summary>
    private static string Digest(string text)
    {
        return HostText.IsWellFormed(text)
            ? Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))
            : throw new ArgumentException("The text is not well-formed Unicode.", nameof(text));
    }

    private static string Require(string id, EntityKind kind)
    {
        return EntityId.Is(id, kind) ? id : throw new ArgumentException("The text is not an ID of the host.", nameof(id));
    }
}

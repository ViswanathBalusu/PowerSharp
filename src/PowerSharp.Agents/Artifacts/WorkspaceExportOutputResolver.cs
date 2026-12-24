// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai.Export;
using PowerSharp.Conversion;

namespace PowerSharp.Agents;

/// <summary>
/// The only place where an export of a workspace can go: its artifacts (FR-AGT-166). The target of a request is a name for people. It is refused when it looks like a path or an
/// address, and nothing in the store is ever found or written by it.
/// </summary>
/// <param name="service">What stores the files.</param>
/// <param name="workspace">The workspace, which stays in memory and is not deleted while the resolver is in use.</param>
/// <param name="onCreated">Is told of each new file after the shared state has it, or <see langword="null"/>.</param>
internal sealed class WorkspaceExportOutputResolver(ExportService service, Workspace workspace, Action<StoredFile>? onCreated) : IExportOutputResolver
{
    // The extensions that the exporter knows, with the default of a media type first.
    private static readonly Dictionary<string, string[]> s_extensions = ReadExtensions();

    /// <summary>Gets or sets the version of the deck that is exported, or <see langword="null"/> when it is not the deck of the workspace.</summary>
    internal long? DeckVersion { get; set; }

    /// <summary>Gets the last file that was made.</summary>
    internal StoredFile? Created { get; private set; }

    /// <summary>Gets why the host could not keep a file. The exporter tells it as a failed export only.</summary>
    internal AgentHostException? Failure { get; private set; }

    public ValueTask<ExportOutputTarget?> ResolveAsync(string target, bool overwrite, CancellationToken ct)
    {
        // Every export makes a new file with an ID of its own, so there is nothing to overwrite.
        return ValueTask.FromResult<ExportOutputTarget?>(IsFileName(target) ? new Target(this, target.Trim()) : null);
    }

    internal static bool IsFileName(string target)
    {
        string name = target.Trim();
        return name.Length is > 0 and <= HostText.MaxFileNameLength && name[0] != '.' && HostText.ToFileName(name) == name;
    }

    /// <summary>Makes sure that the extension of a name does not claim another type than the file has.</summary>
    internal static string NameFor(string name, string mediaType)
    {
        if (!s_extensions.TryGetValue(mediaType, out string[]? extensions)
            || extensions.Any(extension => name.Length > extension.Length && name.EndsWith(extension, StringComparison.OrdinalIgnoreCase)))
        {
            return name;
        }

        return HostText.Truncate(name, HostText.MaxFileNameLength - extensions[0].Length) + extensions[0];
    }

    private static Dictionary<string, string[]> ReadExtensions()
    {
        var extensions = new Dictionary<string, List<string>>(StringComparer.Ordinal)
        {
            ["image/jpeg"] = [".jpg", ".jpeg"],
            ["image/tiff"] = [".tiff", ".tif"],
            ["text/html"] = [".html", ".htm"],
            ["text/markdown"] = [".md", ".markdown"],
            ["application/zip"] = [".zip"],
        };
        foreach (JsonElement format in ExportOperations.Default.DescribeFormats().GetProperty("formats"u8).EnumerateArray())
        {
            string mediaType = format.GetProperty("mediaType"u8).GetString()!;
            string extension = format.GetProperty("extension"u8).GetString()!;
            if (!extensions.TryGetValue(mediaType, out List<string>? known))
            {
                extensions.Add(mediaType, known = []);
            }

            if (!known.Contains(extension))
            {
                known.Add(extension);
            }
        }

        return extensions.ToDictionary(static item => item.Key, static item => item.Value.ToArray(), StringComparer.Ordinal);
    }

    private async ValueTask KeepAsync(Func<ValueTask> call)
    {
        try
        {
            await call().ConfigureAwait(false);
        }
        catch (AgentHostException failure)
        {
            Failure = failure;
            throw;
        }
    }

    private async ValueTask<SpoolFile> OpenAsync(CancellationToken ct)
    {
        await KeepAsync(() => service.RequireRoomAsync(workspace, 1, ct)).ConfigureAwait(false);
        return SpoolFile.Create();
    }

    private async ValueTask StoreAsync(string name, string mediaType, SpoolFile content, CancellationToken ct)
    {
        await KeepAsync(async () => Created = await service.StoreAsync(workspace, NameFor(name, mediaType), mediaType, DeckVersion, content, ct).ConfigureAwait(false)).ConfigureAwait(false);
        onCreated?.Invoke(Created!);
    }

    // The file is written to a temporary one, because exporters go back in it, and it is in the store only when it is complete.
    private sealed class Target(WorkspaceExportOutputResolver owner, string name) : ExportOutputTarget
    {
        private SpoolFile? _file;
        private string _mediaType = string.Empty;

        public override async ValueTask<Stream> OpenAsync(string mediaType, CancellationToken ct)
        {
            _mediaType = mediaType;
            _file = await owner.OpenAsync(ct).ConfigureAwait(false);
            return _file.Rewind();
        }

        public override ValueTask CommitAsync(CancellationToken ct)
        {
            return owner.StoreAsync(name, _mediaType, _file ?? throw new InvalidOperationException("The target was not opened."), ct);
        }

        public override async ValueTask DisposeAsync()
        {
            if (_file is not null)
            {
                await _file.DisposeAsync().ConfigureAwait(false);
            }

            await base.DisposeAsync().ConfigureAwait(false);
        }
    }
}

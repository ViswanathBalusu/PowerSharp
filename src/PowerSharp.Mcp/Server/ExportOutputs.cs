// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;
using PowerSharp.Ai.Export;
using PowerSharp.Mcp.Sandbox;

namespace PowerSharp.Mcp.Server;

/// <summary>A file that an export wrote. The path is the one of the request; a read resolves it in the sandbox again.</summary>
internal sealed record ExportedFile(string Path, string MediaType, long Length, DateTime Written);

/// <summary>The files that one session exported, by the random names in their links (FR-AIS-106, FR-AIS-112). Another session does not find them.</summary>
internal sealed class ExportLinks
{
    internal const string Prefix = "powersharp://exports/";

    // The oldest link goes when there are more.
    private const int MaxLinks = 256;

    private readonly Lock _lock = new();
    private readonly Dictionary<string, ExportedFile> _files = new(StringComparer.Ordinal);
    private readonly Queue<string> _order = new();

    internal static string NewUri()
    {
        // 128 bits: a link is not guessed.
        return Prefix + RandomNumberGenerator.GetHexString(32, lowercase: true);
    }

    internal void Add(string uri, ExportedFile file)
    {
        lock (_lock)
        {
            _files.Add(uri, file);
            _order.Enqueue(uri);
            if (_order.Count > MaxLinks)
            {
                _ = _files.Remove(_order.Dequeue());
            }
        }
    }

    internal ExportedFile? Find(string uri)
    {
        lock (_lock)
        {
            return _files.GetValueOrDefault(uri);
        }
    }
}

/// <summary>Lets exports write into the allowed directories of the principal, and nowhere else (spec 39 sections 4.1 and 7.3, FR-PDF-484).</summary>
/// <param name="sandboxes">The allowed directories.</param>
/// <param name="approval">Who is asked when the client cannot ask, or <see langword="null"/>.</param>
/// <param name="links">Takes the links of the session.</param>
internal sealed class ExportOutputs(SandboxProvider sandboxes, IApprovalHandler? approval, ExportLinks links) : IExportOutputResolver
{
    private const string FileExists = "PSA3902";
    private const string Refused = "PSA2704";
    private const string Pointer = "/output/target";

    public async ValueTask<ExportOutputTarget?> ResolveAsync(string target, bool overwrite, CancellationToken ct)
    {
        ToolCallContext? call = PowerSharpToolFunction.CurrentCall;
        PathSandbox sandbox = sandboxes.For(call?.Principal);
        bool exists = await InSandboxAsync(async () => (await sandbox.ResolveOutputAsync(target, ct).ConfigureAwait(false)).Exists).ConfigureAwait(false);
        if (exists && !overwrite)
        {
            throw new ToolFailureException(ToolError.Of(FileExists) with { Pointer = Pointer });
        }

        if (exists && (call?.Approval ?? approval) is null && !sandboxes.MayOverwrite)
        {
            throw new ToolFailureException(ToolError.Of(ToolError.ApprovalRefused, "Replacing a file needs an approval, and there is nobody to ask.") with
            {
                Pointer = Pointer,
                Hint = "Export under another name.",
            });
        }

        return new Target(sandbox, target, exists, links);
    }

    // The errors of the sandbox speak of a path, which this tool has under another name.
    private static async ValueTask<TResult> InSandboxAsync<TResult>(Func<ValueTask<TResult>> use)
    {
        try
        {
            return await use().ConfigureAwait(false);
        }
        catch (ToolFailureException failure) when (failure.Error.Pointer == "/path")
        {
            throw new ToolFailureException(ToolError.Of(Refused, failure.Error.Message) with { Pointer = Pointer, Hint = failure.Error.Hint });
        }
    }

    private sealed class Target(PathSandbox sandbox, string path, bool exists, ExportLinks links) : ExportOutputTarget
    {
        private readonly string _uri = ExportLinks.NewUri();
        private OutputFile? _file;
        private string _mediaType = string.Empty;

        public override Uri Link => new(_uri);

        public override bool Replaces => exists;

        public override async ValueTask<Stream> OpenAsync(string mediaType, CancellationToken ct)
        {
            _mediaType = mediaType;
            _file = await WriteAsync(() => InSandboxAsync(() => sandbox.CreateOutputAsync(path, ct))).ConfigureAwait(false);
            return _file.Stream;
        }

        public override async ValueTask CommitAsync(CancellationToken ct)
        {
            long length = _file!.Stream.Length;

            // Only a file that was there when the target was resolved is replaced.
            links.Add(_uri, await WriteAsync(() => InSandboxAsync(async () =>
            {
                await _file.CommitAsync(replace: exists, ct).ConfigureAwait(false);
                (string full, _) = await sandbox.ResolveOutputAsync(path, ct).ConfigureAwait(false);
                return new ExportedFile(path, _mediaType, length, File.GetLastWriteTimeUtc(full));
            })).ConfigureAwait(false));
        }

        public override async ValueTask DisposeAsync()
        {
            if (_file is not null)
            {
                await _file.DisposeAsync().ConfigureAwait(false);
            }

            await base.DisposeAsync().ConfigureAwait(false);
        }

        private async ValueTask<TResult> WriteAsync<TResult>(Func<ValueTask<TResult>> write)
        {
            try
            {
                return await write().ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                bool taken = !exists && (await sandbox.ResolveOutputAsync(path, CancellationToken.None).ConfigureAwait(false)).Exists;
                throw new ToolFailureException(taken
                    ? ToolError.Of(FileExists) with { Pointer = Pointer }
                    : ToolError.Of(Refused, "The file cannot be written.") with { Pointer = Pointer, Hint = "Another program may be using it. Export under another name." });
            }
        }
    }
}

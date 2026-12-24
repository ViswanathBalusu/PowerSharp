// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Ai.Export;
using PowerSharp.Security;

namespace PowerSharp.Conversion.Tests.Export;

/// <summary>A host that keeps exports in memory: it refuses targets that begin with a slash, and knows one secret.</summary>
internal sealed class ExportHost : IExportOutputResolver, IExportSecretResolver
{
    internal const string SecretName = "vault:board";
    internal const string Secret = "tulip-42-harbour";

    internal Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

    internal List<string> Opened { get; } = [];

    internal int Disposed { get; private set; }

    internal ExportHostServices Services => new(this, this);

    internal static async Task<JsonElement> RunAsync(Presentation presentation, string request, ExportHostServices host, CancellationToken ct = default)
    {
        return await ExportOperations.Default.ExecuteAsync(presentation, JsonElement.Parse(request), host, ct);
    }

    internal static JsonElement Error(JsonElement result, string code, string pointer)
    {
        Assert.IsTrue(result.TryGetProperty("error", out JsonElement error), result.ToString());
        Assert.AreEqual(code, error.GetProperty("code").GetString(), result.ToString());
        Assert.AreEqual(pointer, error.GetProperty("jsonPointer").GetString(), result.ToString());
        return error;
    }

    public ValueTask<ExportOutputTarget?> ResolveAsync(string target, bool overwrite, CancellationToken ct)
    {
        return ValueTask.FromResult<ExportOutputTarget?>(target.StartsWith('/') ? null : new Target(this, target));
    }

    public SecretValue? Resolve(string reference)
    {
        return reference == SecretName ? SecretValue.FromChars(Secret) : null;
    }

    private sealed class Target(ExportHost host, string name) : ExportOutputTarget
    {
        private readonly MemoryStream _stream = new();

        public override Uri Link => new("https://host.test/files/1");

        public override ValueTask<Stream> OpenAsync(string mediaType, CancellationToken ct)
        {
            host.Opened.Add(mediaType);
            return ValueTask.FromResult<Stream>(_stream);
        }

        public override ValueTask CommitAsync(CancellationToken ct)
        {
            host.Files[name] = _stream.ToArray();
            return ValueTask.CompletedTask;
        }

        public override ValueTask DisposeAsync()
        {
            host.Disposed++;
            return base.DisposeAsync();
        }
    }
}

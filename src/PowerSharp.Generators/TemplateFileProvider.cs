// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using PowerSharp.Generators.Reading;

namespace PowerSharp.Generators;

/// <summary>A template of the project, with the namespace of its classes.</summary>
/// <remarks>Two are equal when path, namespace, limit and the hash of the content are, so an unchanged file does not run the steps after it again (T40.29.01).</remarks>
internal sealed class TemplateFile(string path, string classNamespace, long maxBytes, byte[]? content, TemplateError error) : IEquatable<TemplateFile>
{
    private readonly string _hash = content is null ? string.Empty : HashOf(content);

    public string Path { get; } = path;

    public string Namespace { get; } = classNamespace;

    public long MaxBytes { get; } = maxBytes;

    /// <summary>Gets the bytes, or <see langword="null"/> with the reason in <see cref="Error"/>.</summary>
    public byte[]? Content { get; } = content;

    public TemplateError Error { get; } = error;

    public bool Equals(TemplateFile? other)
    {
        return other is not null && Path == other.Path && Namespace == other.Namespace && MaxBytes == other.MaxBytes && Error == other.Error && _hash == other._hash;
    }

    public override bool Equals(object? obj)
    {
        return Equals(obj as TemplateFile);
    }

    public override int GetHashCode()
    {
        return StringComparer.Ordinal.GetHashCode(Path + "|" + Namespace + "|" + _hash);
    }

    private static string HashOf(byte[] content)
    {
        using var sha = SHA256.Create();
        return Convert.ToBase64String(sha.ComputeHash(content));
    }
}

/// <summary>Selects the additional files of a project that are templates and reads their bytes (T40.29.01).</summary>
internal static class TemplateFileProvider
{
    /// <summary>The largest template that is read when the project does not say otherwise.</summary>
    internal const long DefaultMaxBytes = 64L * 1024 * 1024;

    private const string Metadata = "build_metadata.AdditionalFiles.";

    /// <summary>Gets the templates: the additional files with the metadata <c>PowerSharpTemplate="true"</c>.</summary>
    public static IncrementalValuesProvider<TemplateFile> Create(IncrementalGeneratorInitializationContext context)
    {
        return context.AdditionalTextsProvider
            .Combine(context.AnalyzerConfigOptionsProvider)
            .Where(static pair => IsTemplate(pair.Right.GetOptions(pair.Left)))
            .Select(static (pair, cancellation) => Read(pair.Left.Path, pair.Right.GetOptions(pair.Left), pair.Right.GlobalOptions, cancellation));
    }

    private static bool IsTemplate(AnalyzerConfigOptions options)
    {
        return options.TryGetValue(Metadata + "PowerSharpTemplate", out string? value) && string.Equals(value.Trim(), "true", StringComparison.OrdinalIgnoreCase);
    }

    private static TemplateFile Read(string path, AnalyzerConfigOptions options, AnalyzerConfigOptions global, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        string classNamespace = NamespaceOf(path, options, global);
        long limit = global.TryGetValue("build_property.PowerSharpTemplateMaxBytes", out string? text) && long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out long bytes)
            ? bytes
            : DefaultMaxBytes;
        (byte[]? content, TemplateError error) = ReadBytes(path, limit);
        return new TemplateFile(path, classNamespace, limit, content, error);
    }

    private static string NamespaceOf(string path, AnalyzerConfigOptions options, AnalyzerConfigOptions global)
    {
        if (options.TryGetValue(Metadata + "PowerSharpTemplateNamespace", out string? given) && !string.IsNullOrWhiteSpace(given))
        {
            return Sanitized(given);
        }

        string name = Emit.IdentifierSanitizer.ToIdentifier(Path.GetFileNameWithoutExtension(path), "Template");
        return global.TryGetValue("build_property.RootNamespace", out string? root) && !string.IsNullOrWhiteSpace(root) ? Sanitized(root) + "." + name : name;
    }

    private static string Sanitized(string name)
    {
        return string.Join(".", name.Split('.').Select(static part => Emit.IdentifierSanitizer.ToIdentifier(part, "_", keepsCase: true)));
    }

    // AdditionalText offers only text, and a template is no text. The compiler watches the file, because it is an additional file, so nothing gets stale.
#pragma warning disable RS1035 // Do not use APIs banned for analyzers
    private static (byte[]? Content, TemplateError Error) ReadBytes(string path, long limit)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length > Math.Min(limit, int.MaxValue))
            {
                return (null, TemplateError.TooLarge);
            }

            byte[] content = new byte[(int)stream.Length];
            int read = 0;
            while (read < content.Length)
            {
                int count = stream.Read(content, read, content.Length - read);
                if (count == 0)
                {
                    return (null, TemplateError.Unreadable);
                }

                read += count;
            }

            return (content, TemplateError.None);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return (null, TemplateError.Unreadable);
        }
    }
#pragma warning restore RS1035
}

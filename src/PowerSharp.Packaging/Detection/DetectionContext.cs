// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Detection;

/// <summary>
/// What a container classifier gets from <see cref="FormatDetector"/>: the sniffed prefix, the input when it can seek, the extension
/// and the evidence so far (FR-PKG-401).
/// </summary>
internal sealed class DetectionContext
{
    private readonly byte[] _buffer;
    private readonly int _length;
    private readonly List<string> _evidence = [];

    internal DetectionContext(byte[] buffer, int length, Stream? source, long origin, string? fileName, OperationScope? scope)
    {
        _buffer = buffer;
        _length = length;
        Source = source;
        Origin = origin;
        FileName = fileName;
        Scope = scope;
        Extension = FormatDetector.GetExtension(fileName);
    }

    /// <summary>Gets the sniffed prefix: the first bytes of the input, at most 64 KiB (FR-PKG-401).</summary>
    internal ReadOnlySpan<byte> Prefix => _buffer.AsSpan(0, _length);

    /// <summary>Gets the sniffed prefix as memory, for a classifier that keeps it while it reads further (the span cannot be kept).</summary>
    internal ReadOnlyMemory<byte> PrefixMemory => _buffer.AsMemory(0, _length);

    /// <summary>
    /// Gets the input when it can seek, so that a classifier can read a directory structure (the ZIP central directory, the CFB
    /// directory) of at most 1 MiB; <see langword="null"/> for an input that cannot seek and for a span. A classifier may move the position;
    /// the detector restores it. The first byte of the input is at <see cref="Origin"/>.
    /// </summary>
    internal Stream? Source { get; }

    /// <summary>Gets the position of the first byte of the input in <see cref="Source"/>.</summary>
    internal long Origin { get; }

    /// <summary>Gets the file name that the caller gave, or <see langword="null"/>.</summary>
    internal string? FileName { get; }

    /// <summary>Gets the extension of <see cref="FileName"/> without the dot, in lower case; empty when there is none.</summary>
    internal string Extension { get; }

    /// <summary>Gets the operation scope that the caller gave, or <see langword="null"/>.</summary>
    internal OperationScope? Scope { get; }

    /// <summary>Gets the evidence that was recorded so far.</summary>
    internal IReadOnlyList<string> Evidence => _evidence;

    /// <summary>Records a fact that was looked at.</summary>
    /// <param name="fact">The fact, in words for people.</param>
    internal void AddEvidence(string fact)
    {
        _evidence.Add(fact);
    }

    /// <summary>Makes a result that carries the evidence recorded so far.</summary>
    /// <param name="format">The format.</param>
    /// <param name="container">The container.</param>
    /// <param name="confidence">The confidence.</param>
    /// <param name="isEncrypted">Whether the content is encrypted.</param>
    /// <param name="mainPartContentType">The content type of the main part of an OPC package.</param>
    /// <param name="mediaType">The media type of a media file.</param>
    /// <returns>The result.</returns>
    internal DetectionResult Result(
        DetectedFormat format,
        ContainerKind container,
        DetectionConfidence confidence,
        bool isEncrypted = false,
        string? mainPartContentType = null,
        string? mediaType = null)
    {
        return new DetectionResult(format, container, isEncrypted, confidence, mainPartContentType, mediaType, _evidence.ToArray());
    }
}

/// <summary>
/// Classifies the input of one container kind (ZIP, compound file, XML or text) once <see cref="FormatDetector"/> has recognized the
/// container by its signature. The ZIP, CFB and XML classifiers of spec 06 section 6.12 implement it and are registered in
/// the classifier table of <see cref="FormatDetector"/>.
/// </summary>
internal interface IContainerClassifier
{
    /// <summary>Gets the kind of container this classifier takes: <see cref="ContainerKind.Zip"/>, <see cref="ContainerKind.Cfb"/> or <see cref="ContainerKind.Xml"/> (text without a binary signature).</summary>
    ContainerKind Container { get; }

    /// <summary>
    /// Classifies the input. A classifier looks at the prefix and, for a seekable input, at the directory structures, and records what it
    /// looked at with <see cref="DetectionContext.AddEvidence"/>. It should not throw; the detector treats an exception as "no opinion".
    /// </summary>
    /// <param name="context">The facts about the input.</param>
    /// <returns>The classification, made with <see cref="DetectionContext.Result"/>, or <see langword="null"/> when the classifier has no opinion and the detector falls back to the generic format of the container.</returns>
    DetectionResult? Classify(DetectionContext context);
}

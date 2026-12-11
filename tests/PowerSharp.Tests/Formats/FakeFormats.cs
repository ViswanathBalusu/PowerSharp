// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Formats;

namespace PowerSharp.Tests.Formats;

/// <summary>
/// A fake <see cref="IPresentationReader"/> for the tests of the entry points (T01.09.02): it registers for the
/// formats it is given, records the calls it receives and returns a fresh empty presentation.
/// </summary>
internal sealed class FakePresentationReader : IPresentationReader
{
    private readonly List<ReadCall> _calls = [];

    public FakePresentationReader(params DocumentFormat[] formats)
    {
        Formats = formats;
    }

    public IReadOnlyList<DocumentFormat> Formats { get; }

    /// <summary>Gets the calls received so far, in order.</summary>
    public IReadOnlyList<ReadCall> Calls => _calls;

    /// <summary>Gets the presentation returned by the last call, or <see langword="null"/> when none was made.</summary>
    public Presentation? LastResult { get; private set; }

    public Presentation Read(Stream stream, DocumentFormat format, LoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        RequireFormat(format);

        _calls.Add(new ReadCall(format, options, ReadAll(stream), IsAsync: false));
        LastResult = new Presentation();
        return LastResult;
    }

    public ValueTask<Presentation> ReadAsync(Stream stream, DocumentFormat format, LoadOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        RequireFormat(format);

        _calls.Add(new ReadCall(format, options, ReadAll(stream), IsAsync: true));
        LastResult = new Presentation();
        return ValueTask.FromResult(LastResult);
    }

    private static string ReadAll(Stream stream)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 256, leaveOpen: true);
        return reader.ReadToEnd();
    }

    private void RequireFormat(DocumentFormat format)
    {
        if (!Formats.Contains(format))
        {
            throw new ArgumentException($"The fake reader does not read {format}.", nameof(format));
        }
    }

    /// <summary>One call a <see cref="FakePresentationReader"/> received.</summary>
    /// <param name="Format">The format passed by the caller.</param>
    /// <param name="Options">The load options passed by the caller.</param>
    /// <param name="Content">The text the stream held.</param>
    /// <param name="IsAsync"><see langword="true"/> for <see cref="ReadAsync"/>.</param>
    internal sealed record ReadCall(DocumentFormat Format, LoadOptions Options, string Content, bool IsAsync);
}

/// <summary>
/// A fake <see cref="IPresentationWriter"/> for the tests of the entry points (T01.09.02): it registers for the
/// formats it is given, records the calls it receives and writes the text <c>fake:{format}</c> to the stream.
/// </summary>
internal sealed class FakePresentationWriter : IPresentationWriter
{
    private readonly List<WriteCall> _calls = [];

    public FakePresentationWriter(params DocumentFormat[] formats)
    {
        Formats = formats;
    }

    public IReadOnlyList<DocumentFormat> Formats { get; }

    /// <summary>Gets the calls received so far, in order.</summary>
    public IReadOnlyList<WriteCall> Calls => _calls;

    public void Write(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        RequireFormat(format);

        _calls.Add(new WriteCall(presentation, format, options, IsAsync: false));
        byte[] bytes = Encoding.UTF8.GetBytes("fake:" + format);
        stream.Write(bytes);
    }

    public async ValueTask WriteAsync(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        RequireFormat(format);

        _calls.Add(new WriteCall(presentation, format, options, IsAsync: true));
        byte[] bytes = Encoding.UTF8.GetBytes("fake:" + format);
        await stream.WriteAsync(bytes, cancellationToken);
    }

    private void RequireFormat(DocumentFormat format)
    {
        if (!Formats.Contains(format))
        {
            throw new ArgumentException($"The fake writer does not write {format}.", nameof(format));
        }
    }

    /// <summary>One call a <see cref="FakePresentationWriter"/> received.</summary>
    /// <param name="Presentation">The presentation passed by the caller.</param>
    /// <param name="Format">The format passed by the caller.</param>
    /// <param name="Options">The save options passed by the caller.</param>
    /// <param name="IsAsync"><see langword="true"/> for <see cref="WriteAsync"/>.</param>
    internal sealed record WriteCall(Presentation Presentation, DocumentFormat Format, SaveOptions Options, bool IsAsync);
}

// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Detection;

/// <summary>
/// Recognizes the format of an input from its content (spec 06 sections 3.6 and 6.12, FR-PKG-400 to FR-PKG-410): the presentation
/// formats, the other Office and OpenDocument formats, PDF, HTML, RTF and the media files of <see cref="MediaSniffer"/>.
/// </summary>
/// <remarks>
/// <para>
/// Detection sniffs at most the first <see cref="MaxPrefixBytes"/> of the input and, for an input that can seek, may read the archive or
/// compound-file directory (FR-PKG-401). It never throws for the content of the input (FR-PKG-403): an input that is empty, unreadable or
/// unrecognized yields <see cref="DetectedFormat.Unknown"/> with the evidence that was gathered.
/// </para>
/// <para>
/// A stream that can seek is left at the position it had. A stream that cannot seek has lost its prefix to the detector, and the result
/// carries it back in <see cref="DetectionResult.Replay"/> (FR-PKG-402).
/// </para>
/// <para>
/// The file name only tells <see cref="DetectedFormat.Ppt"/>, <see cref="DetectedFormat.Pps"/> and <see cref="DetectedFormat.Pot"/> apart,
/// which share their structure. When the extension names another format than the content shows, the content wins and PS0680 is reported to
/// the scope (FR-PKG-409).
/// </para>
/// </remarks>
public static class FormatDetector
{
    /// <summary>The most bytes of the input that detection sniffs without a directory structure (64 KiB, FR-PKG-401).</summary>
    public const int MaxPrefixBytes = 64 * 1024;

    // The classifiers of the containers, in no particular order (each takes one container kind). The ZIP, CFB and XML classifiers of
    // T06.06.02 to T06.06.04 are listed here (the XML and CFB classifiers are); without one, the container falls back to the generic format
    // (OtherZip, OtherCfb) or Unknown.
    private static readonly IContainerClassifier[] s_classifiers = [new XmlClassifier(), new CfbClassifier()];

#pragma warning disable RS0026 // Both overloads are new and differ in the type of the first argument; the optional parameters are by spec 06 section 3.6.

    /// <summary>Detects the format of a stream.</summary>
    /// <param name="input">The stream, positioned at the first byte of the input.</param>
    /// <param name="fileName">The file name or path of the input for the extension rule (FR-PKG-409), or <see langword="null"/>.</param>
    /// <param name="scope">The operation scope that receives PS0680 and whose cancellation is honored, or <see langword="null"/>.</param>
    /// <returns>
    /// The result; for an input that cannot seek, <see cref="DetectionResult.Replay"/> is the stream to read the input from. The input
    /// stays open.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The scope's operation was cancelled.</exception>
    public static DetectionResult Detect(Stream input, string? fileName = null, OperationScope? scope = null)
    {
        return Detect(input, fileName, scope, s_classifiers);
    }

    /// <summary>Detects the format of bytes that are in memory.</summary>
    /// <param name="prefix">The first bytes of the input; bytes beyond <see cref="MaxPrefixBytes"/> are ignored.</param>
    /// <param name="fileName">The file name or path of the input for the extension rule (FR-PKG-409), or <see langword="null"/>.</param>
    /// <returns>
    /// The result. Without a stream there is no archive or compound-file directory to read, and an extension mismatch is recorded in the
    /// evidence only, because there is no scope to report PS0680 to.
    /// </returns>
    public static DetectionResult Detect(ReadOnlySpan<byte> prefix, string? fileName = null)
    {
        return Detect(prefix, fileName, s_classifiers);
    }

#pragma warning restore RS0026

    internal static DetectionResult Detect(ReadOnlySpan<byte> prefix, string? fileName, IReadOnlyList<IContainerClassifier> classifiers)
    {
        ReadOnlySpan<byte> limited = prefix.Length > MaxPrefixBytes ? prefix.Slice(0, MaxPrefixBytes) : prefix;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(Math.Max(limited.Length, 1));
        try
        {
            limited.CopyTo(buffer);
            DetectionContext context = new(buffer, limited.Length, null, 0, fileName, null);
            return DetectCore(context, classifiers);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    internal static DetectionResult Detect(Stream input, string? fileName, OperationScope? scope, IReadOnlyList<IContainerClassifier> classifiers)
    {
        ArgumentNullException.ThrowIfNull(input);
        scope?.Cancellation.ThrowIfCancellationRequested();

        byte[] buffer = ArrayPool<byte>.Shared.Rent(MaxPrefixBytes);
        bool handedOver = false;
        bool seekable = false;
        long origin = 0;
        try
        {
            int length = 0;
            string? failure = null;
            try
            {
                if (input.CanSeek)
                {
                    origin = input.Position;
                    seekable = true;
                }

                while (length < MaxPrefixBytes)
                {
                    int read = input.Read(buffer, length, MaxPrefixBytes - length);
                    if (read <= 0)
                    {
                        break;
                    }

                    length += read;
                }
            }
            catch (Exception exception) when (exception is IOException or NotSupportedException or ObjectDisposedException or UnauthorizedAccessException)
            {
                failure = "the stream could not be read (" + exception.GetType().Name + ")";
            }

            DetectionContext context = new(buffer, length, seekable ? input : null, origin, fileName, scope);
            if (failure is not null)
            {
                context.AddEvidence(failure);
            }

            DetectionResult result = DetectCore(context, classifiers);
            if (!seekable)
            {
                result = result with { Replay = new ReplayStream(buffer, length, input, pooled: true) };
                handedOver = true;
            }

            return result;
        }
        finally
        {
            if (seekable)
            {
                RestorePosition(input, origin);
            }

            if (!handedOver)
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }
    }

    // The extension of a file name or path in lower case, without the dot; empty when there is none or it is not plausible (over 8 characters).
    internal static string GetExtension(string? fileName)
    {
        if (string.IsNullOrEmpty(fileName))
        {
            return string.Empty;
        }

        int separator = fileName.AsSpan().LastIndexOfAny('/', '\\');
        int dot = fileName.LastIndexOf('.');
        if (dot <= separator || dot == fileName.Length - 1 || fileName.Length - dot - 1 > 8)
        {
            return string.Empty;
        }

        return fileName.Substring(dot + 1).ToLowerInvariant();
    }

    private static void RestorePosition(Stream input, long origin)
    {
        try
        {
            if (input.CanSeek && input.Position != origin)
            {
                input.Position = origin;
            }
        }
        catch (Exception exception) when (exception is IOException or NotSupportedException or ObjectDisposedException)
        {
            // A stream that was usable a moment ago and is not now: there is nothing left to restore, and detection must not throw.
        }
    }

    private static DetectionResult DetectCore(DetectionContext context, IReadOnlyList<IContainerClassifier> classifiers)
    {
        ReadOnlySpan<byte> prefix = context.Prefix;
        DetectionResult result;
        if (prefix.IsEmpty)
        {
            context.AddEvidence("the input is empty");
            result = context.Result(DetectedFormat.Unknown, ContainerKind.None, DetectionConfidence.None);
        }
        else
        {
            result = Classify(context, classifiers);
        }

        return ApplyExtension(context, result);
    }

    private static DetectionResult Classify(DetectionContext context, IReadOnlyList<IContainerClassifier> classifiers)
    {
        // Text with a byte order mark is XML or HTML before it is anything else: the first bytes of UTF-16 text can look like an MPEG frame.
        if (HasTextByteOrderMark(context.Prefix) && TryClassify(context, classifiers, ContainerKind.Xml, "text with a byte order mark") is { } text)
        {
            return text;
        }

        SniffResult sniff = MediaSniffer.Sniff(context.Prefix);
        if (!sniff.IsMatch)
        {
            context.AddEvidence("no known signature at the start");
            return TryClassify(context, classifiers, ContainerKind.Xml, "no signature, text") ?? context.Result(DetectedFormat.Unknown, ContainerKind.None, DetectionConfidence.Low);
        }

        string signature = "signature of " + sniff.MediaType + " (" + sniff.Confidence + ")";
        switch (sniff.MediaType)
        {
            case MediaSignatures.Zip:
                return TryClassify(context, classifiers, ContainerKind.Zip, signature)
                    ?? context.Result(DetectedFormat.OtherZip, ContainerKind.Zip, DetectionConfidence.Low);
            case MediaSignatures.Cfb:
                return TryClassify(context, classifiers, ContainerKind.Cfb, signature)
                    ?? context.Result(DetectedFormat.OtherCfb, ContainerKind.Cfb, DetectionConfidence.Low);
            case MediaSignatures.Pdf:
                context.AddEvidence(signature);
                return context.Result(DetectedFormat.Pdf, ContainerKind.Pdf, sniff.Confidence);
            case MediaSignatures.Rtf:
                context.AddEvidence(signature);
                return context.Result(DetectedFormat.Rtf, ContainerKind.Text, sniff.Confidence);
            default:
                context.AddEvidence(signature);
                return context.Result(DetectedFormat.Image, ContainerKind.Image, sniff.Confidence, mediaType: sniff.MediaType);
        }
    }

    // Runs the classifier of a container kind. The signature fact is recorded first so that the classifier's evidence follows it. Returns
    // null when there is no classifier or it has no opinion, or when it failed (an exception is "no opinion" and is recorded).
    private static DetectionResult? TryClassify(DetectionContext context, IReadOnlyList<IContainerClassifier> classifiers, ContainerKind container, string fact)
    {
        context.AddEvidence(fact);
        for (int i = 0; i < classifiers.Count; i++)
        {
            IContainerClassifier classifier = classifiers[i];
            if (classifier.Container != container)
            {
                continue;
            }

            try
            {
                DetectionResult? result = classifier.Classify(context);
                if (result is not null)
                {
                    return result;
                }
            }
            catch (Exception exception) when (exception is not (OperationCanceledException or OutOfMemoryException))
            {
                // Hostile structure inside a container must not escape the detector (FR-PKG-403); the generic result stays.
                context.AddEvidence("the " + container + " classifier failed (" + exception.GetType().Name + ")");
            }
        }

        return null;
    }

    private static bool HasTextByteOrderMark(ReadOnlySpan<byte> prefix)
    {
        return prefix.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF])
            || prefix.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE])
            || prefix.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]);
    }

    // FR-PKG-409: the extension separates Ppt, Pps and Pot (one structure), and otherwise only contradicts, in which case the content wins.
    private static DetectionResult ApplyExtension(DetectionContext context, DetectionResult result)
    {
        string extension = context.Extension;
        if (extension.Length == 0 || result.Format == DetectedFormat.Unknown)
        {
            return result;
        }

        List<string> evidence = [.. result.Evidence];
        DetectedFormat format = result.Format;
        if (format == DetectedFormat.Ppt && extension is "pps" or "pot")
        {
            format = extension == "pps" ? DetectedFormat.Pps : DetectedFormat.Pot;
            evidence.Add("the extension ." + extension + " selects " + format + " (the structure is the same as Ppt)");
        }

        DetectedFormat? named = FormatOfExtension(extension);
        if (named is { } expected && !AreCompatible(expected, format))
        {
            evidence.Add("the extension ." + extension + " names " + expected + " but the content is " + format + "; the content wins");
            context.Scope?.Diagnostics.Report(DiagnosticDescriptors.ExtensionMismatch);
        }

        return result with { Format = format, Evidence = evidence.ToArray() };
    }

    // The format that a file-name extension stands for; null for an extension that detection has no opinion on.
    private static DetectedFormat? FormatOfExtension(string extension)
    {
        return extension switch
        {
            "pptx" => DetectedFormat.Pptx,
            "pptm" => DetectedFormat.Pptm,
            "ppsx" => DetectedFormat.Ppsx,
            "ppsm" => DetectedFormat.Ppsm,
            "potx" => DetectedFormat.Potx,
            "potm" => DetectedFormat.Potm,
            "ppt" => DetectedFormat.Ppt,
            "pps" => DetectedFormat.Pps,
            "pot" => DetectedFormat.Pot,
            "odp" => DetectedFormat.Odp,
            "otp" => DetectedFormat.Otp,
            "fodp" => DetectedFormat.Fodp,
            "docx" => DetectedFormat.Docx,
            "xlsx" => DetectedFormat.Xlsx,
            "doc" => DetectedFormat.Doc,
            "xls" => DetectedFormat.Xls,
            "pdf" => DetectedFormat.Pdf,
            "rtf" => DetectedFormat.Rtf,
            "html" or "htm" => DetectedFormat.Html,
            "key" => DetectedFormat.Keynote,
            _ => null,
        };
    }

    // What an extension may stand for without being a contradiction: the same format, the binary PowerPoint family (one structure), and
    // an encrypted package under the extension of its plain format.
    private static bool AreCompatible(DetectedFormat named, DetectedFormat actual)
    {
        if (named == actual)
        {
            return true;
        }

        if (IsBinaryPowerPoint(named) && IsBinaryPowerPoint(actual))
        {
            return true;
        }

        return actual == DetectedFormat.EncryptedOoxml && named is >= DetectedFormat.Pptx and <= DetectedFormat.Potm or DetectedFormat.Docx or DetectedFormat.Xlsx;
    }

    private static bool IsBinaryPowerPoint(DetectedFormat format)
    {
        return format is DetectedFormat.Ppt or DetectedFormat.Pps or DetectedFormat.Pot or DetectedFormat.Ppt95 or DetectedFormat.EncryptedPpt;
    }
}

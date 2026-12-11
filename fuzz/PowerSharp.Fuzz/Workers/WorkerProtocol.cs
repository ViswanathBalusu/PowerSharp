// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Buffers.Binary;
using System.Text;

namespace PowerSharp.Fuzz.Workers;

/// <summary>
/// The messages between the parent and a worker process (FR-TST-217). Both directions carry frames: a 32-bit little-endian length and
/// that many bytes. The parent writes one frame per input to the worker's standard input and closes it to stop the worker; the worker
/// first writes a ready frame, then one result frame per input to its standard output. Standard error is free text that the parent keeps
/// for crash reports.
/// </summary>
internal static class WorkerProtocol
{
    /// <summary>The version of the messages; the ready frame carries it and the parent refuses a worker with another.</summary>
    public const int Version = 1;

    /// <summary>The longest frame either side accepts: a corrupt length must not make the reader allocate without bound.</summary>
    public const int MaxFrameLength = 256 * 1024 * 1024;

    private static readonly byte[] s_readyMagic = "PSFW"u8.ToArray();

    /// <summary>Writes one frame in one write (one system call on a pipe) and flushes the stream.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="payload">The payload.</param>
    public static void WriteFrame(Stream stream, ReadOnlySpan<byte> payload)
    {
        byte[] frame = ArrayPool<byte>.Shared.Rent(payload.Length + 4);
        try
        {
            BinaryPrimitives.WriteInt32LittleEndian(frame, payload.Length);
            payload.CopyTo(frame.AsSpan(4));
            stream.Write(frame, 0, payload.Length + 4);
            stream.Flush();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(frame);
        }
    }

    /// <summary>Reads one frame.</summary>
    /// <param name="stream">The stream.</param>
    /// <returns>The payload, or <see langword="null"/> when the stream ended (at a frame boundary or inside a frame).</returns>
    /// <exception cref="InvalidDataException">The length is negative or above <see cref="MaxFrameLength"/>.</exception>
    public static byte[]? ReadFrame(Stream stream)
    {
        Span<byte> header = stackalloc byte[4];
        if (stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length)
        {
            return null;
        }

        int length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length is < 0 or > MaxFrameLength)
        {
            throw new InvalidDataException($"A worker frame announced {length} bytes.");
        }

        byte[] payload = new byte[length];
        return stream.ReadAtLeast(payload, length, throwOnEndOfStream: false) < length ? null : payload;
    }

    /// <summary>Encodes the ready frame: a magic number, <see cref="Version"/>, the target name and the process ID.</summary>
    /// <param name="target">The target that the worker loaded.</param>
    /// <param name="processId">The worker's process ID.</param>
    /// <returns>The payload.</returns>
    public static byte[] EncodeReady(string target, int processId)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(s_readyMagic);
            writer.Write(Version);
            writer.Write(target);
            writer.Write(processId);
        }

        return stream.ToArray();
    }

    /// <summary>Decodes the ready frame.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns>The target name and the process ID.</returns>
    /// <exception cref="InvalidDataException">The frame is not a ready frame of this <see cref="Version"/>.</exception>
    public static (string Target, int ProcessId) DecodeReady(byte[] payload)
    {
        try
        {
            using var reader = new BinaryReader(new MemoryStream(payload), Encoding.UTF8);
            if (!reader.ReadBytes(s_readyMagic.Length).AsSpan().SequenceEqual(s_readyMagic) || reader.ReadInt32() != Version)
            {
                throw new InvalidDataException($"The worker did not answer with a ready frame of protocol version {Version}.");
            }

            return (reader.ReadString(), reader.ReadInt32());
        }
        catch (EndOfStreamException exception)
        {
            throw new InvalidDataException("The ready frame of the worker is truncated.", exception);
        }
    }

    /// <summary>
    /// Encodes what a worker observed for one input. An exception object cannot cross the process boundary, so the frame carries its
    /// type name, the text of the stack trace when the run failed, the oracle's verdict with the violations' signatures in their text form
    /// (<see cref="StackSignature.Text"/>), the result and the behaviour signature.
    /// </summary>
    /// <param name="execution">The execution.</param>
    /// <returns>The payload.</returns>
    public static byte[] EncodeExecution(FuzzExecution execution)
    {
        ArgumentNullException.ThrowIfNull(execution);
        RunObservation observation = execution.Observation;
        Exception? root = observation.Exception is { } thrown ? StackSignature.Unwrap(thrown) : null;

        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(observation.Elapsed.Ticks);
            writer.Write(observation.MemoryBytes);
            WriteOptional(writer, root is null ? observation.ExceptionTypeName : root.GetType().FullName ?? root.GetType().Name);
            WriteOptional(writer, observation.AssertionMessage);
            WriteOptional(writer, execution.Verdict.IsFailure ? root?.StackTrace ?? observation.StackTraceText : null);
            writer.Write(observation.Determinism is not null);
            if (observation.Determinism is { } determinism)
            {
                WriteOptional(writer, determinism.First);
                WriteOptional(writer, determinism.Second);
            }

            writer.Write(execution.Result.Elements);
            WriteOptional(writer, execution.Result.Outcome);
            WriteOptional(writer, execution.Result.Digest);
            writer.Write(execution.Behaviour);
            WriteOptional(writer, execution.Verdict.AcceptedExceptionType);
            writer.Write(execution.Verdict.Violations.Count);
            foreach (OracleViolation violation in execution.Verdict.Violations)
            {
                writer.Write((int)violation.Kind);
                writer.Write(violation.Message);
                writer.Write(violation.Signature.Text);
            }
        }

        return stream.ToArray();
    }

    /// <summary>Decodes what <see cref="EncodeExecution"/> wrote. The observation has no exception object but the exception's type name.</summary>
    /// <param name="payload">The payload.</param>
    /// <returns>The execution.</returns>
    /// <exception cref="InvalidDataException">The frame is not a valid result frame.</exception>
    public static FuzzExecution DecodeExecution(byte[] payload)
    {
        try
        {
            using var reader = new BinaryReader(new MemoryStream(payload), Encoding.UTF8);
            var elapsed = TimeSpan.FromTicks(reader.ReadInt64());
            long memory = reader.ReadInt64();
            string? exceptionType = ReadOptional(reader);
            string? assertion = ReadOptional(reader);
            string? stackTrace = ReadOptional(reader);
            DeterminismCheck? determinism = reader.ReadBoolean() ? new DeterminismCheck(ReadOptional(reader), ReadOptional(reader)) : null;
            var result = new FuzzRunResult(reader.ReadInt32(), ReadOptional(reader), ReadOptional(reader));
            string behaviour = reader.ReadString();
            string? accepted = ReadOptional(reader);
            int count = reader.ReadInt32();
            if (count is < 0 or > 64)
            {
                throw new InvalidDataException($"A result frame announced {count} violations.");
            }

            List<OracleViolation> violations = new(count);
            for (int i = 0; i < count; i++)
            {
                var kind = (FindingKind)reader.ReadInt32();
                if (!Enum.IsDefined(kind))
                {
                    throw new InvalidDataException($"A result frame names the unknown finding kind {(int)kind}.");
                }

                string message = reader.ReadString();
                violations.Add(new OracleViolation(kind, message, StackSignature.Parse(reader.ReadString())));
            }

            if (reader.BaseStream.Position != reader.BaseStream.Length)
            {
                throw new InvalidDataException("A result frame has trailing bytes.");
            }

            var observation = new RunObservation
            {
                ExceptionTypeName = exceptionType,
                AssertionMessage = assertion,
                StackTraceText = stackTrace,
                Elapsed = elapsed,
                MemoryBytes = memory,
                Determinism = determinism,
            };
            return new FuzzExecution(observation, new OracleVerdict(violations, violations.Count == 0 ? accepted : null), result, behaviour);
        }
        catch (Exception exception) when (exception is EndOfStreamException or FormatException)
        {
            throw new InvalidDataException("A result frame of the worker is not valid: " + exception.Message, exception);
        }
    }

    private static void WriteOptional(BinaryWriter writer, string? value)
    {
        writer.Write(value is not null);
        if (value is not null)
        {
            writer.Write(value);
        }
    }

    private static string? ReadOptional(BinaryReader reader)
    {
        return reader.ReadBoolean() ? reader.ReadString() : null;
    }
}

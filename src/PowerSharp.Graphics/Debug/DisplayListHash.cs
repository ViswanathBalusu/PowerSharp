// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Globalization;
using System.IO;
using System.IO.Hashing;
using System.Text;
using System.Threading;

namespace PowerSharp.Graphics.Debug;

/// <summary>
/// Computes the content hash of a display list (FR-DLS-095, docs/formats/psdl-text.md section 10): an <see cref="XxHash128"/> with seed 0 over
/// the UTF-8 bytes of the canonical PSDL text that <see cref="DisplayListTextWriter"/> writes, so the hash walks exactly the traversal of the
/// writer: the header, the commands in drawing order, resources defined on first use in the order of the definitions, floats rounded to
/// 1/4096, the element annotations, the <see cref="PowerSharp.Primitives.Blobs.BlobId"/> digests of images and the identities of fonts.
/// </summary>
/// <remarks>
/// <para>
/// Because the text is a one-to-one function of the quantized numbers and of the definition order, two lists have the same hash exactly when
/// they have the same text (up to the 2^-128 chance of a collision), whatever the numeric values of their resource IDs or the order in
/// which the builder was called. Command bounds, element bounds, the dropped-command count and resources that no command reaches are not part
/// of the text and so not part of the hash.
/// </para>
/// <para>
/// The text goes into the hash in chunks as the writer produces it; no string of the whole text is built. The result is the numeric value of
/// the hash as <see cref="XxHash128.GetCurrentHashAsUInt128"/> defines it, so it is the same on every platform and in every process.
/// </para>
/// </remarks>
internal static class DisplayListHash
{
    /// <summary>Computes the content hash of a display list.</summary>
    /// <param name="list">The display list.</param>
    /// <returns>The 128-bit hash of its canonical text.</returns>
    /// <exception cref="NotSupportedException">The list uses a construct that has no text form yet (see <see cref="DisplayListTextWriter"/>).</exception>
    /// <exception cref="InvalidOperationException">The list holds an entry that cannot be written.</exception>
    internal static UInt128 Compute(DisplayList list)
    {
        using HashingTextWriter hashing = new();
        using (PsdlTextSink sink = new(hashing))
        {
            new PsdlTextEmitter(list, sink).Write();
        }

        return hashing.Finish();
    }

    /// <summary>
    /// The place where a display list keeps its hash once it is computed. A display list has only readonly fields, so the state that changes
    /// once, from "not computed" to "computed", lives in this object, which the list holds in a readonly field.
    /// </summary>
    internal sealed class Cell
    {
        private readonly Lock _lock = new();
        private UInt128 _value;
        private bool _computed;

        /// <summary>Gets the hash of a list, computing it on the first call.</summary>
        /// <param name="list">The list that owns this cell.</param>
        /// <returns>The hash; the same value on every call.</returns>
        /// <exception cref="NotSupportedException">The list uses a construct that has no text form yet; the next call tries again.</exception>
        /// <exception cref="InvalidOperationException">The list holds an entry that cannot be written; the next call tries again.</exception>
        internal UInt128 GetOrCompute(DisplayList list)
        {
            // The flag is published after the value, so a reader that sees the flag sees the whole 128-bit value.
            if (Volatile.Read(ref _computed))
            {
                return _value;
            }

            lock (_lock)
            {
                if (!_computed)
                {
                    _value = Compute(list);
                    Volatile.Write(ref _computed, true);
                }

                return _value;
            }
        }
    }

    // A TextWriter that encodes what it receives as UTF-8 and feeds the bytes to the hash. The sink hands it text in chunks that end at a line
    // break, but the encoder keeps its state anyway, so a chunk that ended inside a surrogate pair would still hash as the pair.
    private sealed class HashingTextWriter : TextWriter
    {
        // At least four bytes for every character that the encoder can be asked to convert at once, so each call makes progress.
        private const int ByteBufferLength = 8192;

        private readonly XxHash128 _hash = new();
        private readonly Encoder _encoder = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetEncoder();
        private byte[]? _bytes = ArrayPool<byte>.Shared.Rent(ByteBufferLength);

        internal HashingTextWriter()
            : base(CultureInfo.InvariantCulture)
        {
        }

        public override Encoding Encoding => Encoding.UTF8;

        public override void Write(ReadOnlySpan<char> buffer)
        {
            Feed(buffer, flush: false);
        }

        public override void Write(char value)
        {
            Feed(new ReadOnlySpan<char>(in value), flush: false);
        }

        public override void Write(string? value)
        {
            Feed(value.AsSpan(), flush: false);
        }

        // Flushes the encoder and returns the hash.
        internal UInt128 Finish()
        {
            Feed([], flush: true);
            return _hash.GetCurrentHashAsUInt128();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _bytes is { } bytes)
            {
                _bytes = null;
                ArrayPool<byte>.Shared.Return(bytes);
            }

            base.Dispose(disposing);
        }

        private void Feed(ReadOnlySpan<char> chars, bool flush)
        {
            byte[] bytes = _bytes ?? throw new ObjectDisposedException(nameof(HashingTextWriter));
            bool completed;
            do
            {
                _encoder.Convert(chars, bytes, flush, out int charsUsed, out int bytesUsed, out completed);
                _hash.Append(bytes.AsSpan(0, bytesUsed));
                chars = chars[charsUsed..];
            }
            while (!chars.IsEmpty || (flush && !completed));
        }
    }
}

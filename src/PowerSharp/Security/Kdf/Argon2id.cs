// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using System.Security.Cryptography;

namespace PowerSharp.Security.Kdf;

/// <summary>The variant of Argon2 (RFC 9106 section 3.1, the type <c>y</c>).</summary>
internal enum Argon2Type
{
    /// <summary>Argon2d: data-dependent memory access.</summary>
    Argon2d = 0,

    /// <summary>Argon2i: data-independent memory access.</summary>
    Argon2i = 1,

    /// <summary>Argon2id: data-independent access in the first half of the first pass, data-dependent afterwards.</summary>
    Argon2id = 2,
}

/// <summary>The cost parameters of Argon2 (RFC 9106 section 3.1).</summary>
/// <param name="Iterations">The number of passes <c>t</c>: 1 or more.</param>
/// <param name="MemoryKiB">The memory size <c>m</c> in kibibytes: at least 8 times <paramref name="Lanes"/>.</param>
/// <param name="Lanes">The degree of parallelism <c>p</c>: 1 to 2^24 - 1.</param>
internal readonly record struct Argon2Parameters(int Iterations, int MemoryKiB, int Lanes)
{
    /// <summary>The largest degree of parallelism that RFC 9106 allows: 2^24 - 1.</summary>
    internal const int MaxLanes = 0xFFFFFF;

    /// <summary>Gets the number of 1,024-byte blocks that are filled: <c>m' = 4p * floor(m / 4p)</c> (RFC 9106 section 3.2, step 2).</summary>
    internal long BlockCount => 4L * Lanes * (MemoryKiB / (4L * Lanes));

    /// <summary>Gets the number of 64-bit words of the memory that <see cref="Argon2id.Compute"/> needs: 128 per block.</summary>
    internal long MemoryWords => BlockCount * Argon2id.BlockWords;

    /// <summary>Tells whether the parameters are within the ranges of RFC 9106 section 3.1.</summary>
    /// <returns><see langword="true"/> when the number of passes is at least 1, the lanes are 1 to 2^24 - 1 and the memory is at least 8 KiB per lane.</returns>
    internal bool IsValid()
    {
        return Iterations >= 1 && Lanes is >= 1 and <= MaxLanes && MemoryKiB >= 8L * Lanes;
    }
}

/// <summary>
/// Argon2 (RFC 9106), the memory-hard password hash that ODF 1.4 producers use with AES-256-GCM to derive the key of an encrypted entry
/// (FR-ODP-347). It is a managed implementation of the RFC, written from its text and checked against its test vectors (section 5); the .NET
/// shared framework has none. Argon2id is what the library uses; Argon2d and Argon2i share the code and are there because the RFC's vectors for
/// them check the parts that Argon2id uses.
/// </summary>
/// <remarks>
/// <para>
/// <b>Memory.</b> The memory matrix is a span of 64-bit words that the caller supplies (<see cref="Argon2Parameters.MemoryWords"/> long), so a
/// caller can rent it from a budgeted pool and bound what a document can demand; <see cref="DeriveKey(ReadOnlySpan{byte}, ReadOnlySpan{byte}, Argon2Parameters, Span{byte})"/>
/// allocates it. The filling loop allocates nothing: the compression function works on spans of the matrix and on a scratch array that is made
/// once per call.
/// </para>
/// <para>
/// <b>Secrets.</b> The matrix, the scratch words and every intermediate hash are cleared before the call returns, also when it fails. Lanes are
/// filled one after the other, in lane order within each slice, which RFC 9106 allows ("in an arbitrary order of lanes"); the output does not
/// depend on it.
/// </para>
/// </remarks>
internal static class Argon2id
{
    /// <summary>The version number <c>v</c> of RFC 9106: 0x13.</summary>
    internal const int Version = 0x13;

    /// <summary>The size of a memory block in bytes.</summary>
    internal const int BlockBytes = 1024;

    /// <summary>The size of a memory block in 64-bit words.</summary>
    internal const int BlockWords = BlockBytes / 8;

    /// <summary>The shortest tag that RFC 9106 allows, in bytes.</summary>
    internal const int MinTagBytes = 4;

    private const int SyncPoints = 4;
    private const int PreHashBytes = 64;

    /// <summary>Receives the matrix after a pass, for tests that compare the intermediate blocks of RFC 9106 section 5.</summary>
    /// <param name="pass">The number of the pass that was completed, from 0.</param>
    /// <param name="matrix">The matrix: block <c>B[i][j]</c> is at word <c>(i * q + j) * 128</c>.</param>
    internal delegate void PassObserver(int pass, ReadOnlySpan<ulong> matrix);

    /// <summary>For tests: computes the compression function without vector instructions on this thread, so that both paths can be compared.</summary>
    [ThreadStatic]
    private static bool t_scalar;

    /// <summary>For tests: gets or sets whether derivations of this thread use no vector instructions.</summary>
    internal static bool ScalarOnly
    {
        get => t_scalar;
        set => t_scalar = value;
    }

    /// <summary>Derives a key with Argon2id, allocating the memory matrix.</summary>
    /// <param name="password">The password <c>P</c>.</param>
    /// <param name="salt">The salt <c>S</c>.</param>
    /// <param name="parameters">The cost parameters.</param>
    /// <param name="key">Receives the tag; its length (4 or more) is the tag length <c>T</c>.</param>
    /// <exception cref="ArgumentException">The parameters are not valid (<see cref="Argon2Parameters.IsValid"/>), the key is shorter than 4 bytes, or the matrix would exceed the largest array.</exception>
    internal static void DeriveKey(ReadOnlySpan<byte> password, ReadOnlySpan<byte> salt, Argon2Parameters parameters, Span<byte> key)
    {
        long words = RequireWords(parameters);
        ulong[] memory = GC.AllocateUninitializedArray<ulong>((int)words);
        try
        {
            Compute(Argon2Type.Argon2id, password, salt, default, default, parameters, key, memory);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(memory.AsSpan()));
        }
    }

    /// <summary>Derives a key with Argon2id in memory that the caller supplies.</summary>
    /// <param name="password">The password <c>P</c>.</param>
    /// <param name="salt">The salt <c>S</c>.</param>
    /// <param name="parameters">The cost parameters.</param>
    /// <param name="key">Receives the tag; its length (4 or more) is the tag length <c>T</c>.</param>
    /// <param name="memory">The memory matrix: at least <see cref="Argon2Parameters.MemoryWords"/> words. Its contents are undefined before and zero after the call.</param>
    /// <param name="checkpoint">Called once per slice of every pass (four times per pass), so that the caller can cancel a long derivation by throwing; or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException">The parameters are not valid, the key is shorter than 4 bytes, or <paramref name="memory"/> is too short.</exception>
    internal static void DeriveKey(ReadOnlySpan<byte> password, ReadOnlySpan<byte> salt, Argon2Parameters parameters, Span<byte> key, Span<ulong> memory, Action? checkpoint = null)
    {
        Compute(Argon2Type.Argon2id, password, salt, default, default, parameters, key, memory, checkpoint);
    }

    /// <summary>
    /// Computes Argon2 of any type with all of its inputs (RFC 9106 section 3.2): the tag of a password, a salt, an optional secret <c>K</c> and
    /// optional associated data <c>X</c>.
    /// </summary>
    /// <param name="type">The variant.</param>
    /// <param name="password">The password <c>P</c>.</param>
    /// <param name="salt">The salt <c>S</c>.</param>
    /// <param name="secret">The secret <c>K</c>; empty when not used.</param>
    /// <param name="associatedData">The associated data <c>X</c>; empty when not used.</param>
    /// <param name="parameters">The cost parameters.</param>
    /// <param name="tag">Receives the tag; its length (4 or more) is the tag length <c>T</c>.</param>
    /// <param name="memory">The memory matrix: at least <see cref="Argon2Parameters.MemoryWords"/> words; cleared before the call returns.</param>
    /// <param name="checkpoint">Called after every slice of every pass, or <see langword="null"/>.</param>
    /// <param name="passCompleted">For tests: called after every pass with its number and the matrix (lane-major blocks of 128 words), or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a member of <see cref="Argon2Type"/>.</exception>
    /// <exception cref="ArgumentException">The parameters are not valid, the tag is shorter than 4 bytes, or <paramref name="memory"/> is too short.</exception>
    internal static void Compute(
        Argon2Type type,
        ReadOnlySpan<byte> password,
        ReadOnlySpan<byte> salt,
        ReadOnlySpan<byte> secret,
        ReadOnlySpan<byte> associatedData,
        Argon2Parameters parameters,
        Span<byte> tag,
        Span<ulong> memory,
        Action? checkpoint = null,
        PassObserver? passCompleted = null)
    {
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "The Argon2 type is not defined.");
        }

        long words = RequireWords(parameters);
        if (tag.Length < MinTagBytes)
        {
            throw new ArgumentException("The Argon2 tag must be at least 4 bytes long.", nameof(tag));
        }

        if (memory.Length < words)
        {
            throw new ArgumentException("The memory is shorter than the parameters need.", nameof(memory));
        }

        Span<ulong> matrix = memory[..(int)words];
        var filler = new Filler(type, parameters);
        using var hash = new Blake2b();
        Span<byte> preHash = stackalloc byte[PreHashBytes + 8];
        try
        {
            ComputePreHash(hash, type, password, salt, secret, associatedData, parameters, tag.Length, preHash[..PreHashBytes]);
            filler.FillFirstBlocks(hash, preHash, matrix);
            for (int pass = 0; pass < parameters.Iterations; pass++)
            {
                for (int slice = 0; slice < SyncPoints; slice++)
                {
                    for (int lane = 0; lane < parameters.Lanes; lane++)
                    {
                        filler.FillSegment(matrix, pass, slice, lane);
                    }

                    checkpoint?.Invoke();
                }

                passCompleted?.Invoke(pass, matrix);
            }

            filler.Finish(hash, matrix, tag);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(preHash);
            filler.Clear();
            CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(matrix));
        }
    }

    /// <summary>
    /// Computes the pre-hashing digest <c>H_0</c> (RFC 9106 section 3.2, step 1): BLAKE2b-512 of the parameters and of the lengths and contents
    /// of the password, the salt, the secret and the associated data.
    /// </summary>
    /// <param name="hash">The BLAKE2b instance to use.</param>
    /// <param name="type">The variant.</param>
    /// <param name="password">The password.</param>
    /// <param name="salt">The salt.</param>
    /// <param name="secret">The secret, or empty.</param>
    /// <param name="associatedData">The associated data, or empty.</param>
    /// <param name="parameters">The cost parameters.</param>
    /// <param name="tagBytes">The tag length <c>T</c>.</param>
    /// <param name="digest">Receives the 64 bytes of <c>H_0</c>.</param>
    internal static void ComputePreHash(
        Blake2b hash,
        Argon2Type type,
        ReadOnlySpan<byte> password,
        ReadOnlySpan<byte> salt,
        ReadOnlySpan<byte> secret,
        ReadOnlySpan<byte> associatedData,
        Argon2Parameters parameters,
        int tagBytes,
        Span<byte> digest)
    {
        hash.Initialize(PreHashBytes);
        UpdateLe32(hash, (uint)parameters.Lanes);
        UpdateLe32(hash, (uint)tagBytes);
        UpdateLe32(hash, (uint)parameters.MemoryKiB);
        UpdateLe32(hash, (uint)parameters.Iterations);
        UpdateLe32(hash, Version);
        UpdateLe32(hash, (uint)type);
        UpdateLe32(hash, (uint)password.Length);
        hash.Update(password);
        UpdateLe32(hash, (uint)salt.Length);
        hash.Update(salt);
        UpdateLe32(hash, (uint)secret.Length);
        hash.Update(secret);
        UpdateLe32(hash, (uint)associatedData.Length);
        hash.Update(associatedData);
        hash.Finish(digest);
    }

    /// <summary>
    /// The variable-length hash <c>H'</c> (RFC 9106 section 3.3): BLAKE2b of the output length and the input for outputs of up to 64 bytes, and a
    /// chain of BLAKE2b-512 hashes, of which the first 32 bytes each are kept, for longer outputs.
    /// </summary>
    /// <param name="hash">The BLAKE2b instance to use.</param>
    /// <param name="input">The input <c>A</c>.</param>
    /// <param name="output">Receives the hash; its length is <c>T</c>.</param>
    internal static void VariableLengthHash(Blake2b hash, ReadOnlySpan<byte> input, Span<byte> output)
    {
        int length = output.Length;
        if (length <= Blake2b.MaxDigestBytes)
        {
            hash.Initialize(length);
            UpdateLe32(hash, (uint)length);
            hash.Update(input);
            hash.Finish(output);
            return;
        }

        Span<byte> v = stackalloc byte[Blake2b.MaxDigestBytes];
        try
        {
            int r = ((length + 31) / 32) - 2;
            hash.Initialize(Blake2b.MaxDigestBytes);
            UpdateLe32(hash, (uint)length);
            hash.Update(input);
            hash.Finish(v);
            v[..32].CopyTo(output);
            for (int index = 2; index <= r; index++)
            {
                hash.Initialize(Blake2b.MaxDigestBytes);
                hash.Update(v);
                hash.Finish(v);
                v[..32].CopyTo(output[((index - 1) * 32)..]);
            }

            int last = length - (32 * r);
            hash.Initialize(last);
            hash.Update(v);
            hash.Finish(output.Slice(32 * r, last));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(v);
        }
    }

    private static long RequireWords(Argon2Parameters parameters)
    {
        if (!parameters.IsValid())
        {
            throw new ArgumentException("The Argon2 parameters are outside the ranges of RFC 9106.", nameof(parameters));
        }

        long words = parameters.MemoryWords;
        if (words > Array.MaxLength)
        {
            throw new ArgumentException("The Argon2 memory is larger than the largest array.", nameof(parameters));
        }

        return words;
    }

    private static void UpdateLe32(Blake2b hash, uint value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        hash.Update(bytes);
    }

    // The permutation P (RFC 9106 section 3.6) on sixteen words v_0 to v_15 laid out as a 4x4 matrix: GB on the columns, then on the diagonals.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Permute(
        ref ulong v0, ref ulong v1, ref ulong v2, ref ulong v3, ref ulong v4, ref ulong v5, ref ulong v6, ref ulong v7,
        ref ulong v8, ref ulong v9, ref ulong v10, ref ulong v11, ref ulong v12, ref ulong v13, ref ulong v14, ref ulong v15)
    {
        Mix(ref v0, ref v4, ref v8, ref v12);
        Mix(ref v1, ref v5, ref v9, ref v13);
        Mix(ref v2, ref v6, ref v10, ref v14);
        Mix(ref v3, ref v7, ref v11, ref v15);
        Mix(ref v0, ref v5, ref v10, ref v15);
        Mix(ref v1, ref v6, ref v11, ref v12);
        Mix(ref v2, ref v7, ref v8, ref v13);
        Mix(ref v3, ref v4, ref v9, ref v14);
    }

    // GB (RFC 9106 section 3.6): the BLAKE2b mixing function without message words, whose additions also add twice the product of the low halves.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Mix(ref ulong a, ref ulong b, ref ulong c, ref ulong d)
    {
        a = a + b + (((ulong)(uint)a * (uint)b) << 1);
        d = BitOperations.RotateRight(d ^ a, 32);
        c = c + d + (((ulong)(uint)c * (uint)d) << 1);
        b = BitOperations.RotateRight(b ^ c, 24);
        a = a + b + (((ulong)(uint)a * (uint)b) << 1);
        d = BitOperations.RotateRight(d ^ a, 16);
        c = c + d + (((ulong)(uint)c * (uint)d) << 1);
        b = BitOperations.RotateRight(b ^ c, 63);
    }

    // P on four registers: GB on the columns, which are the lanes of the registers, then on the diagonals.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Permute(ref Vector256<ulong> a, ref Vector256<ulong> b, ref Vector256<ulong> c, ref Vector256<ulong> d)
    {
        Mix(ref a, ref b, ref c, ref d);
        b = Avx2.Permute4x64(b, 0b00_11_10_01);
        c = Avx2.Permute4x64(c, 0b01_00_11_10);
        d = Avx2.Permute4x64(d, 0b10_01_00_11);
        Mix(ref a, ref b, ref c, ref d);
        b = Avx2.Permute4x64(b, 0b10_01_00_11);
        c = Avx2.Permute4x64(c, 0b01_00_11_10);
        d = Avx2.Permute4x64(d, 0b00_11_10_01);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Mix(ref Vector256<ulong> a, ref Vector256<ulong> b, ref Vector256<ulong> c, ref Vector256<ulong> d)
    {
        a = AddProduct(a, b);
        d = Avx2.Shuffle((d ^ a).AsUInt32(), 0b10_11_00_01).AsUInt64();
        c = AddProduct(c, d);
        b = RotateRight(b ^ c, 24);
        a = AddProduct(a, b);
        d = RotateRight(d ^ a, 16);
        c = AddProduct(c, d);
        b = RotateRight(b ^ c, 63);
    }

    // x + y + 2 * low(x) * low(y) in every word.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<ulong> AddProduct(Vector256<ulong> x, Vector256<ulong> y)
    {
        Vector256<ulong> product = Avx2.Multiply(x.AsUInt32(), y.AsUInt32());
        return x + y + product + product;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<ulong> RotateRight(Vector256<ulong> value, int bits)
    {
        return Vector256.ShiftRightLogical(value, bits) | Vector256.ShiftLeft(value, 64 - bits);
    }

    // The state of one computation: the shape of the matrix and the scratch words of the compression function and of the address generator.
    private sealed class Filler
    {
        private readonly Argon2Type _type;
        private readonly int _passes;
        private readonly int _lanes;
        private readonly int _laneLength;
        private readonly int _segmentLength;
        private readonly long _blockCount;
        private readonly bool _vectors = Avx2.IsSupported && !t_scalar;

        // Scratch: R, Z, the zero block, the address input block, an intermediate block and the addresses: six blocks.
        private readonly ulong[] _scratch = new ulong[6 * BlockWords];

        internal Filler(Argon2Type type, Argon2Parameters parameters)
        {
            _type = type;
            _passes = parameters.Iterations;
            _lanes = parameters.Lanes;
            _blockCount = parameters.BlockCount;
            _laneLength = (int)(_blockCount / _lanes);
            _segmentLength = _laneLength / SyncPoints;
        }

        // B[i][0] = H'(H_0 || LE32(0) || LE32(i)) and B[i][1] = H'(H_0 || LE32(1) || LE32(i)) (RFC 9106 section 3.2, steps 3 and 4).
        internal void FillFirstBlocks(Blake2b hash, Span<byte> seed, Span<ulong> matrix)
        {
            Span<byte> block = stackalloc byte[BlockBytes];
            try
            {
                for (int lane = 0; lane < _lanes; lane++)
                {
                    for (int column = 0; column < 2; column++)
                    {
                        BinaryPrimitives.WriteUInt32LittleEndian(seed[PreHashBytes..], (uint)column);
                        BinaryPrimitives.WriteUInt32LittleEndian(seed[(PreHashBytes + 4)..], (uint)lane);
                        VariableLengthHash(hash, seed, block);
                        Span<ulong> target = Block(matrix, lane, column);
                        for (int word = 0; word < BlockWords; word++)
                        {
                            target[word] = BinaryPrimitives.ReadUInt64LittleEndian(block[(word * 8)..]);
                        }
                    }
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(block);
            }
        }

        // Computes the blocks of one segment (RFC 9106 sections 3.2 step 5 and 6, and 3.4).
        internal void FillSegment(Span<ulong> matrix, int pass, int slice, int lane)
        {
            bool dataIndependent = _type == Argon2Type.Argon2i || (_type == Argon2Type.Argon2id && pass == 0 && slice < 2);
            int startIndex = pass == 0 && slice == 0 ? 2 : 0;
            Span<ulong> addresses = _scratch.AsSpan(5 * BlockWords, BlockWords);
            int addressBlock = -1;
            for (int index = startIndex; index < _segmentLength; index++)
            {
                int column = (slice * _segmentLength) + index;
                int previousColumn = column == 0 ? _laneLength - 1 : column - 1;
                Span<ulong> previous = Block(matrix, lane, previousColumn);
                ulong pseudoRandom;
                if (dataIndependent)
                {
                    int number = index / BlockWords;
                    if (number != addressBlock)
                    {
                        GenerateAddresses(pass, lane, slice, number + 1, addresses);
                        addressBlock = number;
                    }

                    pseudoRandom = addresses[index % BlockWords];
                }
                else
                {
                    pseudoRandom = previous[0];
                }

                int referenceLane = pass == 0 && slice == 0 ? lane : (int)((uint)(pseudoRandom >> 32) % (uint)_lanes);
                int referenceColumn = ReferenceColumn(pass, slice, index, (uint)pseudoRandom, referenceLane == lane);
                Compress(previous, Block(matrix, referenceLane, referenceColumn), Block(matrix, lane, column), xorInto: pass > 0);
            }
        }

        // C is the XOR of the last column; the tag is H'^T(C) (RFC 9106 section 3.2, steps 7 and 8).
        internal void Finish(Blake2b hash, Span<ulong> matrix, Span<byte> tag)
        {
            Span<ulong> final = _scratch.AsSpan(0, BlockWords);
            Block(matrix, 0, _laneLength - 1).CopyTo(final);
            for (int lane = 1; lane < _lanes; lane++)
            {
                Span<ulong> last = Block(matrix, lane, _laneLength - 1);
                for (int word = 0; word < BlockWords; word++)
                {
                    final[word] ^= last[word];
                }
            }

            Span<byte> bytes = stackalloc byte[BlockBytes];
            try
            {
                for (int word = 0; word < BlockWords; word++)
                {
                    BinaryPrimitives.WriteUInt64LittleEndian(bytes[(word * 8)..], final[word]);
                }

                VariableLengthHash(hash, bytes, tag);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }

        internal void Clear()
        {
            Array.Clear(_scratch);
        }

        // The size of the reference set W and the mapping of J_1 into it (RFC 9106 section 3.4.2). W starts after the current segment in later
        // passes (the oldest of the three finished segments) and at the start of the lane in the first pass.
        private int ReferenceColumn(int pass, int slice, int index, uint j1, bool sameLane)
        {
            long areaSize;
            if (pass == 0)
            {
                areaSize = sameLane ? (slice * _segmentLength) + index - 1 : (slice * _segmentLength) - (index == 0 ? 1 : 0);
            }
            else
            {
                areaSize = sameLane ? _laneLength - _segmentLength + index - 1 : _laneLength - _segmentLength - (index == 0 ? 1 : 0);
            }

            ulong x = ((ulong)j1 * j1) >> 32;
            ulong y = ((ulong)areaSize * x) >> 32;
            ulong relative = (ulong)areaSize - 1 - y;
            ulong start = pass == 0 || slice == SyncPoints - 1 ? 0UL : (ulong)((slice + 1) * _segmentLength);
            return (int)((start + relative) % (ulong)_laneLength);
        }

        // The addresses of data-independent indexing (RFC 9106 section 3.4.1.2): G(0, G(0, Z || LE64(counter) || 0...)).
        private void GenerateAddresses(int pass, int lane, int slice, int counter, Span<ulong> addresses)
        {
            Span<ulong> zero = _scratch.AsSpan(2 * BlockWords, BlockWords);
            Span<ulong> input = _scratch.AsSpan(3 * BlockWords, BlockWords);
            Span<ulong> middle = _scratch.AsSpan(4 * BlockWords, BlockWords);
            zero.Clear();
            input.Clear();
            input[0] = (ulong)pass;
            input[1] = (ulong)lane;
            input[2] = (ulong)slice;
            input[3] = (ulong)_blockCount;
            input[4] = (ulong)_passes;
            input[5] = (ulong)_type;
            input[6] = (ulong)counter;
            Compress(zero, input, middle, xorInto: false);
            Compress(zero, middle, addresses, xorInto: false);
        }

        // The compression function G (RFC 9106 section 3.5): R = X xor Y, P on the rows and then on the columns of R gives Z, and the result is
        // Z xor R, or that xor the old block in the passes after the first (section 3.2, step 6).
        private void Compress(ReadOnlySpan<ulong> x, ReadOnlySpan<ulong> y, Span<ulong> destination, bool xorInto)
        {
            if (_vectors)
            {
                CompressAvx2(x, y, destination, xorInto);
                return;
            }

            Span<ulong> r = _scratch.AsSpan(0, BlockWords);
            Span<ulong> z = _scratch.AsSpan(BlockWords, BlockWords);
            for (int word = 0; word < BlockWords; word++)
            {
                r[word] = x[word] ^ y[word];
            }

            r.CopyTo(z);
            for (int row = 0; row < 8; row++)
            {
                int o = row * 16;
                Permute(
                    ref z[o], ref z[o + 1], ref z[o + 2], ref z[o + 3], ref z[o + 4], ref z[o + 5], ref z[o + 6], ref z[o + 7],
                    ref z[o + 8], ref z[o + 9], ref z[o + 10], ref z[o + 11], ref z[o + 12], ref z[o + 13], ref z[o + 14], ref z[o + 15]);
            }

            for (int column = 0; column < 8; column++)
            {
                int o = column * 2;
                Permute(
                    ref z[o], ref z[o + 1], ref z[o + 16], ref z[o + 17], ref z[o + 32], ref z[o + 33], ref z[o + 48], ref z[o + 49],
                    ref z[o + 64], ref z[o + 65], ref z[o + 80], ref z[o + 81], ref z[o + 96], ref z[o + 97], ref z[o + 112], ref z[o + 113]);
            }

            if (xorInto)
            {
                for (int word = 0; word < BlockWords; word++)
                {
                    destination[word] ^= z[word] ^ r[word];
                }
            }
            else
            {
                for (int word = 0; word < BlockWords; word++)
                {
                    destination[word] = z[word] ^ r[word];
                }
            }
        }

        // The same function with four words in a register. A row of the block is the four registers of a 4x4 matrix as it lies in memory; a column is
        // made of two neighbouring words of every second row, loaded in halves. The diagonals are reached by rotating the words of three registers.
        private void CompressAvx2(ReadOnlySpan<ulong> x, ReadOnlySpan<ulong> y, Span<ulong> destination, bool xorInto)
        {
            ref ulong first = ref MemoryMarshal.GetReference(x[..BlockWords]);
            ref ulong second = ref MemoryMarshal.GetReference(y[..BlockWords]);
            ref ulong r = ref MemoryMarshal.GetReference(_scratch.AsSpan(0, BlockWords));
            ref ulong z = ref MemoryMarshal.GetReference(_scratch.AsSpan(BlockWords, BlockWords));
            ref ulong result = ref MemoryMarshal.GetReference(destination[..BlockWords]);
            for (nuint word = 0; word < BlockWords; word += 4)
            {
                Vector256<ulong> mixed = Vector256.LoadUnsafe(ref first, word) ^ Vector256.LoadUnsafe(ref second, word);
                mixed.StoreUnsafe(ref r, word);
                mixed.StoreUnsafe(ref z, word);
            }

            for (nuint o = 0; o < BlockWords; o += 16)
            {
                var a = Vector256.LoadUnsafe(ref z, o);
                var b = Vector256.LoadUnsafe(ref z, o + 4);
                var c = Vector256.LoadUnsafe(ref z, o + 8);
                var d = Vector256.LoadUnsafe(ref z, o + 12);
                Permute(ref a, ref b, ref c, ref d);
                a.StoreUnsafe(ref z, o);
                b.StoreUnsafe(ref z, o + 4);
                c.StoreUnsafe(ref z, o + 8);
                d.StoreUnsafe(ref z, o + 12);
            }

            for (nuint o = 0; o < 16; o += 2)
            {
                var a = Vector256.Create(Vector128.LoadUnsafe(ref z, o), Vector128.LoadUnsafe(ref z, o + 16));
                var b = Vector256.Create(Vector128.LoadUnsafe(ref z, o + 32), Vector128.LoadUnsafe(ref z, o + 48));
                var c = Vector256.Create(Vector128.LoadUnsafe(ref z, o + 64), Vector128.LoadUnsafe(ref z, o + 80));
                var d = Vector256.Create(Vector128.LoadUnsafe(ref z, o + 96), Vector128.LoadUnsafe(ref z, o + 112));
                Permute(ref a, ref b, ref c, ref d);
                a.GetLower().StoreUnsafe(ref z, o);
                a.GetUpper().StoreUnsafe(ref z, o + 16);
                b.GetLower().StoreUnsafe(ref z, o + 32);
                b.GetUpper().StoreUnsafe(ref z, o + 48);
                c.GetLower().StoreUnsafe(ref z, o + 64);
                c.GetUpper().StoreUnsafe(ref z, o + 80);
                d.GetLower().StoreUnsafe(ref z, o + 96);
                d.GetUpper().StoreUnsafe(ref z, o + 112);
            }

            for (nuint word = 0; word < BlockWords; word += 4)
            {
                Vector256<ulong> value = Vector256.LoadUnsafe(ref z, word) ^ Vector256.LoadUnsafe(ref r, word);
                if (xorInto)
                {
                    value ^= Vector256.LoadUnsafe(ref result, word);
                }

                value.StoreUnsafe(ref result, word);
            }
        }

        private Span<ulong> Block(Span<ulong> matrix, int lane, int column)
        {
            return matrix.Slice(((lane * _laneLength) + column) * BlockWords, BlockWords);
        }
    }
}

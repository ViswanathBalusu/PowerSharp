// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Blobs;

/// <summary>
/// Tests of <see cref="BlobId"/> and <see cref="IBlobSource"/> (T01.07.01, spec 01 section 6.5, FR-ARC-040): SHA-256 identity,
/// hexadecimal formatting and parsing, the 8-digit short form, equality and ordering, and the contract of blob sources.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class BlobIdTests
{
    private const string EmptyDigest = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
    private const string AbcDigest = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    private static BlobId OfText(string text)
    {
        return BlobId.Compute(Encoding.ASCII.GetBytes(text));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void Compute_KnownVectors_MatchSha256()
    {
        Assert.AreEqual(EmptyDigest, BlobId.Compute([]).ToString());
        Assert.AreEqual(AbcDigest, OfText("abc").ToString());
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void Compute_Stream_MatchesSpanAndReadsFromCurrentPosition()
    {
        byte[] data = Encoding.ASCII.GetBytes("xxabc");
        using MemoryStream stream = new(data) { Position = 2 };

        Assert.AreEqual(OfText("abc"), BlobId.Compute(stream));
        Assert.AreEqual(5, stream.Position);
        Assert.IsTrue(stream.CanRead, "The stream stays open.");
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public async Task ComputeAsync_Stream_MatchesSpan()
    {
        using MemoryStream stream = new(Encoding.ASCII.GetBytes("abc"));

        BlobId id = await BlobId.ComputeAsync(stream);

        Assert.AreEqual(OfText("abc"), id);
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public async Task ComputeAsync_CanceledToken_Throws()
    {
        using MemoryStream stream = new(new byte[16]);
        using CancellationTokenSource cts = new();
        await cts.CancelAsync();

        await Assert.ThrowsAsync<OperationCanceledException>(async () => await BlobId.ComputeAsync(stream, cts.Token));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void Compute_InvalidStreams_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => BlobId.Compute((Stream)null!));

        using WriteOnlyStream writeOnly = new();
        Assert.ThrowsExactly<ArgumentException>(() => BlobId.Compute(writeOnly));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public async Task ComputeAsync_InvalidStreams_Throw()
    {
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(async () => await BlobId.ComputeAsync(null!));

        using WriteOnlyStream writeOnly = new();
        await Assert.ThrowsExactlyAsync<ArgumentException>(async () => await BlobId.ComputeAsync(writeOnly));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void Constructor_WrongLength_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new BlobId(new byte[31]));
        Assert.ThrowsExactly<ArgumentException>(() => new BlobId(new byte[33]));
        Assert.ThrowsExactly<ArgumentException>(() => new BlobId([]));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void DigestBytes_RoundTripThroughConstructor()
    {
        byte[] digest = new byte[BlobId.ByteLength];
        for (int i = 0; i < digest.Length; i++)
        {
            digest[i] = (byte)(i * 7 + 1);
        }

        BlobId id = new(digest);

        CollectionAssert.AreEqual(digest, id.ToByteArray());
        byte[] copy = new byte[40];
        id.CopyTo(copy);
        CollectionAssert.AreEqual(digest, copy[..BlobId.ByteLength]);
        Assert.AreEqual(Convert.ToHexStringLower(digest), id.ToString());
        Assert.ThrowsExactly<ArgumentException>(() => id.CopyTo(new byte[31]));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void Default_IsDefaultAndAllZero()
    {
        BlobId id = default;

        Assert.IsTrue(id.IsDefault);
        Assert.AreEqual(new string('0', BlobId.HexLength), id.ToString());
        Assert.IsFalse(BlobId.Compute([]).IsDefault);
        Assert.AreNotEqual(id, BlobId.Compute([]));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void ToString_IsSixtyFourLowercaseDigits()
    {
        string text = OfText("abc").ToString();

        Assert.AreEqual(64, text.Length);
        Assert.AreEqual(text.ToLowerInvariant(), text);
        Assert.AreEqual(text, OfText("abc").ToString("N", null));
        Assert.AreEqual(text, OfText("abc").ToString(null, null));
        Assert.AreEqual(text, OfText("abc").ToString(string.Empty, CultureInfo.InvariantCulture));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void ShortForm_IsFirstEightLowercaseDigits()
    {
        BlobId id = Parse(EmptyDigest);

        Assert.AreEqual("e3b0c442", id.ToShortString());
        Assert.AreEqual("e3b0c442", id.ToString("S", null));
        Assert.AreEqual("e3b0c442", id.ToString("s", CultureInfo.InvariantCulture));
        Assert.AreEqual("e3b0c442", $"{id:S}");
        Assert.AreEqual(BlobId.ShortLength, id.ToShortString().Length);
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void ToString_UnknownFormat_ThrowsFormatException()
    {
        BlobId id = OfText("abc");

        Assert.ThrowsExactly<FormatException>(() => id.ToString("X", null));
        Assert.ThrowsExactly<FormatException>(() => id.ToString("SS", null));
        Assert.ThrowsExactly<FormatException>(() => id.TryFormat(new char[64], out _, "x"));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void TryFormat_FitsOrReportsTooSmall()
    {
        BlobId id = Parse(AbcDigest);
        char[] big = new char[70];

        Assert.IsTrue(id.TryFormat(big, out int written));
        Assert.AreEqual(64, written);
        Assert.AreEqual(AbcDigest, new string(big, 0, written));

        Assert.IsTrue(id.TryFormat(big, out written, "S"));
        Assert.AreEqual(8, written);
        Assert.AreEqual("ba7816bf", new string(big, 0, written));

        Assert.IsFalse(id.TryFormat(new char[63], out written));
        Assert.AreEqual(0, written);
        Assert.IsFalse(id.TryFormat(new char[7], out written, "S"));
        Assert.AreEqual(0, written);
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void ToHexPrefix_ReturnsLeadingDigitsAndValidatesLength()
    {
        BlobId id = Parse(AbcDigest);

        Assert.AreEqual("b", id.ToHexPrefix(1));
        Assert.AreEqual("ba7816bf8f01", id.ToHexPrefix(12));
        Assert.AreEqual(AbcDigest, id.ToHexPrefix(64));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => id.ToHexPrefix(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => id.ToHexPrefix(65));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void HasHexPrefix_IgnoresCaseAndRejectsLongOrDifferentPrefixes()
    {
        BlobId id = Parse(AbcDigest);

        Assert.IsTrue(id.HasHexPrefix("BA78"));
        Assert.IsTrue(id.HasHexPrefix("ba7816bf"));
        Assert.IsTrue(id.HasHexPrefix(AbcDigest.ToUpperInvariant()));
        Assert.IsTrue(id.HasHexPrefix(string.Empty));
        Assert.IsFalse(id.HasHexPrefix("ba79"));
        Assert.IsFalse(id.HasHexPrefix(AbcDigest + "0"));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void Parse_AcceptsEitherCaseAndRoundTrips()
    {
        var lower = BlobId.Parse(AbcDigest);
        var upper = BlobId.Parse(AbcDigest.ToUpperInvariant());

        Assert.AreEqual(lower, upper);
        Assert.AreEqual(AbcDigest, lower.ToString());
        Assert.AreEqual(OfText("abc"), lower);
        Assert.AreEqual(lower, BlobId.Parse(AbcDigest, CultureInfo.InvariantCulture));
        Assert.AreEqual(lower, BlobId.Parse(AbcDigest.AsSpan(), null));
        Assert.IsTrue(BlobId.TryParse(AbcDigest, null, out BlobId viaString));
        Assert.AreEqual(lower, viaString);
        Assert.IsTrue(BlobId.TryParse(AbcDigest.AsSpan(), null, out BlobId viaSpan));
        Assert.AreEqual(lower, viaSpan);
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    [DataRow("")]
    [DataRow("ba7816bf")]
    [DataRow("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015a")]
    [DataRow("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad0")]
    [DataRow("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ag")]
    [DataRow(" ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015a")]
    [DataRow("0xba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015")]
    [DataRow("ba7816bf-8f01-cfea-4141-40de5dae2223-b00361a396177a9cb410ff61f200")]
    public void Parse_Malformed_IsRejected(string text)
    {
        Assert.IsFalse(BlobId.TryParse(text.AsSpan(), out BlobId id));
        Assert.IsTrue(id.IsDefault);
        Assert.IsFalse(BlobId.TryParse(text, null, out _));
        Assert.ThrowsExactly<FormatException>(() => BlobId.Parse(text));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void Parse_NullString_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => BlobId.Parse(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => BlobId.Parse(null!, null));
        Assert.IsFalse(BlobId.TryParse((string?)null, null, out _));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void Equality_FollowsTheDigest()
    {
        BlobId a1 = OfText("a");
        BlobId a2 = OfText("a");
        BlobId b = OfText("b");

        Assert.AreEqual(a1, a2);
        Assert.IsTrue(a1 == a2);
        Assert.IsFalse(a1 != a2);
        Assert.IsTrue(a1 != b);
        Assert.AreEqual(a1.GetHashCode(), a2.GetHashCode());
        Assert.IsTrue(a1.Equals((object)a2));
        Assert.IsFalse(a1.Equals((object)b));
        Assert.IsFalse(a1.Equals("a"));
        Assert.IsFalse(a1.Equals(null));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void Equality_DiffersInAnyPartOfTheDigest()
    {
        for (int position = 0; position < BlobId.ByteLength; position++)
        {
            byte[] digest = new byte[BlobId.ByteLength];
            byte[] changed = new byte[BlobId.ByteLength];
            changed[position] = 1;

            Assert.AreNotEqual(new BlobId(digest), new BlobId(changed), "Byte " + position.ToString(CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void Ordering_FollowsTheHexText()
    {
        BlobId[] ids = new[] { "a", "b", "c", "d", "e", "f", "abc", string.Empty }.Select(OfText).ToArray();

        BlobId[] byId = ids.Order().ToArray();
        BlobId[] byText = ids.OrderBy(id => id.ToString(), StringComparer.Ordinal).ToArray();

        CollectionAssert.AreEqual(byText, byId);
        Assert.IsTrue(byId[0] < byId[1]);
        Assert.IsTrue(byId[0] <= byId[1]);
        Assert.IsTrue(byId[1] > byId[0]);
        Assert.IsTrue(byId[1] >= byId[0]);
        Assert.IsTrue(byId[0] <= byId[0]);
        Assert.IsTrue(byId[0] >= byId[0]);
        Assert.AreEqual(0, byId[0].CompareTo(byId[0]));
        Assert.IsTrue(default(BlobId) < byId[0]);
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void Ordering_DecidedByEachPart()
    {
        for (int position = 0; position < BlobId.ByteLength; position += 8)
        {
            byte[] low = new byte[BlobId.ByteLength];
            byte[] high = new byte[BlobId.ByteLength];
            high[position] = 0x80;

            Assert.IsTrue(new BlobId(low) < new BlobId(high), "Part at byte " + position.ToString(CultureInfo.InvariantCulture));
            Assert.IsTrue(new BlobId(high) > new BlobId(low));
        }
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void UsableAsDictionaryKey()
    {
        Dictionary<BlobId, string> map = new() { [OfText("a")] = "first" };

        map[OfText("a")] = "second";

        Assert.AreEqual(1, map.Count);
        Assert.AreEqual("second", map[OfText("a")]);
        Assert.IsFalse(map.ContainsKey(OfText("b")));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void BlobSource_DefaultTryGetMemory_ReturnsFalse()
    {
        IBlobSource source = new StreamOnlySource(Encoding.ASCII.GetBytes("abc"));

        Assert.IsFalse(source.TryGetMemory(out ReadOnlyMemory<byte> memory));
        Assert.IsTrue(memory.IsEmpty);
        Assert.AreEqual(3, source.Length);
        using Stream stream = source.OpenRead();
        Assert.AreEqual(OfText("abc"), BlobId.Compute(stream));
    }

    [TestMethod]
    [Requirement("FR-ARC-040")]
    public void BlobSource_ImplementationMayExposeMemory()
    {
        byte[] data = Encoding.ASCII.GetBytes("abc");
        IBlobSource source = new ResidentSource(data);

        Assert.IsTrue(source.TryGetMemory(out ReadOnlyMemory<byte> memory));
        Assert.AreEqual(source.Length, memory.Length);
        Assert.AreEqual(BlobId.Compute(memory.Span), BlobId.Compute(source.OpenRead()));
    }

    private static BlobId Parse(string text)
    {
        return BlobId.Parse(text);
    }

    private class StreamOnlySource(byte[] data) : IBlobSource
    {
        public long Length => data.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(data, writable: false);
        }
    }

    private sealed class ResidentSource(byte[] data) : StreamOnlySource(data), IBlobSource
    {
        private readonly byte[] _data = data;

        public bool TryGetMemory(out ReadOnlyMemory<byte> memory)
        {
            memory = _data;
            return true;
        }
    }

    private sealed class WriteOnlyStream : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
        }
    }
}

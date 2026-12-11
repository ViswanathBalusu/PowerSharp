// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Codecs.Ccitt;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Ccitt;

/// <summary>
/// Tests of the CCITT code tables (T14.21.01, FR-IMG-345, TR-IMG-025): every white and black run length code of ITU-T T.4 decodes to its
/// run length from crafted bit strings in both fill orders, the tables are prefix free, invalid prefixes are rejected, and the mode and
/// EOL codes of T.4 and T.6 decode.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-345")]
public sealed class CcittCodeTests
{
    // Bits that follow a code in the streams below. They are chosen so that no code can be completed by them alone from the end of the
    // tested code (a decode must stop at the length of the code and not read on).
    private const string Trailer = "1011001";

    private static IReadOnlyList<(int Run, string Bits)> Table(bool black)
    {
        return black ? CcittTestTables.Black : CcittTestTables.White;
    }

    private static CcittCodeStatus ReadCode(string bits, bool lsb, bool black, out int run, out long position)
    {
        CcittBitReader reader = new(CcittTestBits.Pack(bits, lsb), lsb);
        CcittCodeStatus status = CcittCodes.TryReadCode(ref reader, black, out run);
        position = reader.Position;
        return status;
    }

    // ------------------------------------------------------------------ the tables as a whole

    [TestMethod]
    public void Tables_HaveTheCodesOfT4_ForBothColours()
    {
        foreach (bool black in new[] { false, true })
        {
            IReadOnlyList<(int Run, string Bits)> codes = Table(black);

            Assert.HasCount(CcittCodes.CodesPerColor, codes);
            int[] runs = [.. Enumerable.Range(0, 64), .. Enumerable.Range(1, 40).Select(static i => i * 64)];
            CollectionAssert.AreEquivalent(runs, codes.Select(static c => c.Run).ToArray(), black ? "black runs" : "white runs");
        }

        // The extended make-up codes 1792 to 2560 are the same for both colours.
        CollectionAssert.AreEqual(
            CcittTestTables.White.Where(static c => c.Run >= 1792).ToList(),
            CcittTestTables.Black.Where(static c => c.Run >= 1792).ToList());
    }

    [TestMethod]
    public void Tables_ArePrefixFree_AndDoNotCollideWithTheEolOrTheModeCodes()
    {
        foreach (bool black in new[] { false, true })
        {
            List<string> codes = [.. Table(black).Select(static c => c.Bits)];
            foreach (string a in codes)
            {
                foreach (string b in codes)
                {
                    Assert.IsTrue(ReferenceEquals(a, b) || !b.StartsWith(a, StringComparison.Ordinal), $"{a} is a prefix of {b}");
                }

                // The EOL starts with eleven zeros, which no run length code does.
                Assert.IsLessThan(CcittCodes.EolZeroBits, a.Length - a.TrimStart('0').Length, "No run length code may start with the zeros of an EOL.");
            }
        }
    }

    [TestMethod]
    public void Tables_UseOnlyTheLengthsOfT4()
    {
        // Terminating white codes are 4 to 8 bits, white make-up codes 5 to 9, black terminating 2 to 12, black make-up 10 to 13,
        // and the extended make-up codes 11 or 12 bits.
        foreach ((int run, string bits) in CcittTestTables.White)
        {
            Assert.IsTrue(bits.Length is >= 4 and <= 12, $"white {run}");
        }

        foreach ((int run, string bits) in CcittTestTables.Black)
        {
            Assert.IsTrue(bits.Length is >= 2 and <= 13, $"black {run}");
        }

        Assert.AreEqual(13, CcittTestTables.Black.Max(static c => c.Bits.Length));
        Assert.AreEqual(CcittCodes.MaxRunCodeLength, CcittTestTables.Black.Max(static c => c.Bits.Length));
    }

    [TestMethod]
    public void WellKnownCodes_AreWhereT4PutsThem()
    {
        // A few codes that every T.4 implementation knows by heart, written down here once more apart from the tables.
        Assert.AreEqual("00110101", Code(white: true, 0));
        Assert.AreEqual("000111", Code(white: true, 1));
        Assert.AreEqual("0111", Code(white: true, 2));
        Assert.AreEqual("11011", Code(white: true, 64));
        Assert.AreEqual("010011011", Code(white: true, 1728));
        Assert.AreEqual("0000110111", Code(white: false, 0));
        Assert.AreEqual("010", Code(white: false, 1));
        Assert.AreEqual("11", Code(white: false, 2));
        Assert.AreEqual("0000001111", Code(white: false, 64));
        Assert.AreEqual("0000001100101", Code(white: false, 1728));
        Assert.AreEqual("00000001000", Code(white: true, 1792));
        Assert.AreEqual("000000011111", Code(white: false, 2560));

        static string Code(bool white, int run)
        {
            return (white ? CcittTestTables.White : CcittTestTables.Black).Single(c => c.Run == run).Bits;
        }
    }

    // ------------------------------------------------------------------ run length codes

    [TestMethod]
    public void EveryCode_DecodesToItsRunLength_FromTheEndOfTheStream_AndBeforeTrailingBits()
    {
        foreach (bool lsb in new[] { false, true })
        {
            foreach (bool black in new[] { false, true })
            {
                foreach ((int run, string bits) in Table(black))
                {
                    // The code alone: it ends the data when the length is a multiple of eight, else zero padding follows.
                    CcittCodeStatus status = ReadCode(bits, lsb, black, out int decoded, out long position);
                    string name = $"{(black ? "black" : "white")} {run} lsb={lsb}";
                    Assert.AreEqual(CcittCodeStatus.Ok, status, name);
                    Assert.AreEqual(run, decoded, name);
                    Assert.AreEqual(bits.Length, position, name);

                    // With bits behind it: the read stops at the end of the code.
                    status = ReadCode(bits + Trailer, lsb, black, out decoded, out position);
                    Assert.AreEqual(CcittCodeStatus.Ok, status, name + " with trailer");
                    Assert.AreEqual(run, decoded, name + " with trailer");
                    Assert.AreEqual(bits.Length, position, name + " with trailer");

                    // At a bit offset inside the byte, as in a real stream.
                    for (int offset = 1; offset < 8; offset++)
                    {
                        CcittBitReader reader = new(CcittTestBits.Pack(new string('1', offset) + bits + Trailer, lsb), lsb);
                        Assert.IsTrue(reader.TrySkip(offset));
                        Assert.AreEqual(CcittCodeStatus.Ok, CcittCodes.TryReadCode(ref reader, black, out decoded), name + $" offset {offset}");
                        Assert.AreEqual(run, decoded, name + $" offset {offset}");
                        Assert.AreEqual(offset + bits.Length, reader.Position, name + $" offset {offset}");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void EveryCode_StringedTogether_DecodesBackToTheSameRuns()
    {
        // All codes of a colour in one stream, in table order, then the same in reverse; a long stream crosses every byte alignment.
        foreach (bool lsb in new[] { false, true })
        {
            foreach (bool black in new[] { false, true })
            {
                List<(int Run, string Bits)> codes = [.. Table(black), .. Table(black).Reverse()];
                CcittBitReader reader = new(CcittTestBits.Pack(string.Concat(codes.Select(static c => c.Bits)), lsb), lsb);
                foreach ((int run, string _) in codes)
                {
                    Assert.AreEqual(CcittCodeStatus.Ok, CcittCodes.TryReadCode(ref reader, black, out int decoded));
                    Assert.AreEqual(run, decoded);
                }

                Assert.IsLessThan(8L, reader.BitsRemaining, "Only the padding of the last byte is left.");
            }
        }
    }

    [TestMethod]
    public void EveryPrefixOf13Bits_DecodesLikeANaiveSearchOfTheTable()
    {
        foreach (bool black in new[] { false, true })
        {
            IReadOnlyList<(int Run, string Bits)> codes = Table(black);
            for (int pattern = 0; pattern < (1 << 13); pattern++)
            {
                string bits = Convert.ToString(pattern, 2).PadLeft(13, '0');
                (int Run, string Bits)? expected = null;
                foreach ((int Run, string Bits) code in codes)
                {
                    if (bits.StartsWith(code.Bits, StringComparison.Ordinal))
                    {
                        Assert.IsNull(expected, "Two codes match one prefix.");
                        expected = code;
                    }
                }

                CcittCodeStatus status = ReadCode(bits + "000", lsb: false, black, out int run, out long position);
                if (expected is { } match)
                {
                    Assert.AreEqual(CcittCodeStatus.Ok, status, bits);
                    Assert.AreEqual(match.Run, run, bits);
                    Assert.AreEqual(match.Bits.Length, position, bits);
                }
                else
                {
                    Assert.AreEqual(CcittCodeStatus.Invalid, status, bits);
                    Assert.AreEqual(0, run, bits);
                    Assert.AreEqual(0L, position, "A rejected code consumes nothing.");
                }
            }
        }
    }

    [TestMethod]
    [DataRow("0000000", DisplayName = "seven zeros (EOL)")]
    [DataRow("000000000001", DisplayName = "EOL")]
    [DataRow("0000000011111", DisplayName = "eight zeros then ones")]
    [DataRow("0000000001000", DisplayName = "nine zeros then 1000")]
    [DataRow("0000000000000000", DisplayName = "all zero")]
    public void InvalidPrefixes_AreRejected_WithoutMoving(string bits)
    {
        foreach (bool black in new[] { false, true })
        {
            foreach (bool lsb in new[] { false, true })
            {
                CcittCodeStatus status = ReadCode(bits + "0000000000", lsb, black, out int run, out long position);

                Assert.AreEqual(CcittCodeStatus.Invalid, status);
                Assert.AreEqual(0, run);
                Assert.AreEqual(0L, position);
            }
        }
    }

    [TestMethod]
    public void WhiteAndBlackTables_AreNotInterchangeable()
    {
        // White 0 (00110101) starts with black 5 (0011); black 0 (0000110111) starts with white 13 (000011).
        Assert.AreEqual(CcittCodeStatus.Ok, ReadCode("00110101", lsb: false, black: true, out int run, out long position));
        Assert.AreEqual(5, run);
        Assert.AreEqual(4L, position);
        Assert.AreEqual(CcittCodeStatus.Ok, ReadCode("00110101", lsb: false, black: false, out run, out _));
        Assert.AreEqual(0, run);
        Assert.AreEqual(CcittCodeStatus.Ok, ReadCode("0000110111", lsb: false, black: true, out run, out _));
        Assert.AreEqual(0, run);
        Assert.AreEqual(CcittCodeStatus.Ok, ReadCode("0000110111", lsb: false, black: false, out run, out position));
        Assert.AreEqual(13, run);
        Assert.AreEqual(6L, position);
    }
    // ------------------------------------------------------------------ the end of the data

    [TestMethod]
    public void NoBitsLeft_IsEndOfData()
    {
        CcittBitReader reader = new([]);
        Assert.AreEqual(CcittCodeStatus.EndOfData, CcittCodes.TryReadCode(ref reader, black: false, out int run));
        Assert.AreEqual(0, run);
        Assert.AreEqual(CcittCodeStatus.EndOfData, CcittCodes.TryReadMode(ref reader, out CcittMode mode));
        Assert.AreEqual(CcittMode.Invalid, mode);
    }

    [TestMethod]
    public void ACodeCutOffAtTheEnd_IsEndOfData_AndNeverReadsPastIt()
    {
        foreach (bool lsb in new[] { false, true })
        {
            foreach (bool black in new[] { false, true })
            {
                foreach ((int run, string bits) in Table(black))
                {
                    // The data ends one bit before the code does: bits in front fill the stream up to a whole number of bytes.
                    int cut = bits.Length - 1;
                    int front = (8 - (cut % 8)) % 8;
                    string stream = new string('1', front) + bits[..cut];
                    CcittBitReader reader = new(CcittTestBits.Pack(stream, lsb), lsb);
                    Assert.IsTrue(reader.TrySkip(front));

                    CcittCodeStatus status = CcittCodes.TryReadCode(ref reader, black, out int decoded);

                    string name = $"{(black ? "black" : "white")} {run} lsb={lsb}";
                    // A shorter code can be a prefix of the cut code (white 1 "000111" cut to "00011" holds no shorter code, but black 4
                    // "011" cut from "0110" does); the read must then be a complete code that fits in the data.
                    if (status == CcittCodeStatus.Ok)
                    {
                        Assert.IsLessThanOrEqualTo(cut, reader.Position - front, name);
                        Assert.IsTrue(Table(black).Any(c => c.Run == decoded && bits[..cut].StartsWith(c.Bits, StringComparison.Ordinal)), name);
                    }
                    else
                    {
                        Assert.AreEqual(CcittCodeStatus.EndOfData, status, name);
                        Assert.AreEqual(front, reader.Position, name);
                    }
                }
            }
        }
    }

    [TestMethod]
    public void ZeroBitsAtTheEnd_AreEndOfData_WhenACodeCouldStillStartWithThem_AndInvalidWhenNot()
    {
        // Six zeros can be the start of white 29 (00000010) or of black 18 (0000001000): the data may just have stopped.
        CcittBitReader reader = new(CcittTestBits.Pack("11111111 11111111 00000000"));
        Assert.IsTrue(reader.TrySkip(16 + 2));
        Assert.AreEqual(CcittCodeStatus.EndOfData, CcittCodes.TryReadCode(ref reader, black: false, out _));
        Assert.AreEqual(18L, reader.Position);

        // Eight zero bits are no start of a white code; the nine bits of the byte pair could be (EOL region), but not a run code.
        reader = new CcittBitReader(CcittTestBits.Pack("11111111 00000000 00000000"));
        Assert.IsTrue(reader.TrySkip(8));
        Assert.AreEqual(CcittCodeStatus.Invalid, CcittCodes.TryReadCode(ref reader, black: false, out _));
        Assert.AreEqual(8L, reader.Position);
    }

    // ------------------------------------------------------------------ runs

    [TestMethod]
    public void TryReadRun_AddsMakeUpCodesToTheTerminatingCode()
    {
        foreach (bool lsb in new[] { false, true })
        {
            // white: 2560 + 1728 + 100 (make-up 64, terminating 36) = 4388; black: 1792 + 63
            string white = Bits(white: true, 2560) + Bits(white: true, 1728) + Bits(white: true, 64) + Bits(white: true, 36);
            CcittBitReader reader = new(CcittTestBits.Pack(white + Trailer, lsb), lsb);
            Assert.AreEqual(CcittCodeStatus.Ok, CcittCodes.TryReadRun(ref reader, black: false, limit: 5000, out int run));
            Assert.AreEqual(4388, run);
            Assert.AreEqual(white.Length, reader.Position);

            string black = Bits(white: false, 1792) + Bits(white: false, 63);
            reader = new CcittBitReader(CcittTestBits.Pack(black + Trailer, lsb), lsb);
            Assert.AreEqual(CcittCodeStatus.Ok, CcittCodes.TryReadRun(ref reader, black: true, limit: 5000, out run));
            Assert.AreEqual(1855, run);
            Assert.AreEqual(black.Length, reader.Position);
        }
    }

    [TestMethod]
    public void TryReadRun_ATerminatingCodeAlone_IsTheRun_AndZeroIsARun()
    {
        CcittBitReader reader = new(CcittTestBits.Pack(Bits(white: true, 0) + Bits(white: true, 63)));

        Assert.AreEqual(CcittCodeStatus.Ok, CcittCodes.TryReadRun(ref reader, black: false, limit: 0, out int run));
        Assert.AreEqual(0, run);
        Assert.AreEqual(CcittCodeStatus.Ok, CcittCodes.TryReadRun(ref reader, black: false, limit: 63, out run));
        Assert.AreEqual(63, run);
    }

    [TestMethod]
    public void TryReadRun_PastTheLimit_IsInvalid_AndRestoresThePosition()
    {
        string bits = Bits(white: true, 2560) + Bits(white: true, 2560) + Bits(white: true, 5);
        CcittBitReader reader = new(CcittTestBits.Pack("101 " + bits));
        Assert.IsTrue(reader.TrySkip(3));

        Assert.AreEqual(CcittCodeStatus.Invalid, CcittCodes.TryReadRun(ref reader, black: false, limit: 5119, out int run));
        Assert.AreEqual(0, run);
        Assert.AreEqual(3L, reader.Position);
        Assert.AreEqual(CcittCodeStatus.Ok, CcittCodes.TryReadRun(ref reader, black: false, limit: 5125, out run));
        Assert.AreEqual(5125, run);
    }

    [TestMethod]
    public void TryReadRun_WithoutATerminatingCode_IsEndOfData_AndRestoresThePosition()
    {
        // Two make-up codes and then the data ends in the zero padding of the last byte, which is the start of a code, not a code.
        string bits = Bits(white: true, 128) + Bits(white: true, 64);
        CcittBitReader reader = new(CcittTestBits.Pack(bits));

        CcittCodeStatus status = CcittCodes.TryReadRun(ref reader, black: false, limit: 10000, out int run);

        Assert.AreEqual(CcittCodeStatus.EndOfData, status);
        Assert.AreEqual(0, run);
        Assert.AreEqual(0L, reader.Position);
    }

    [TestMethod]
    public void TryReadRun_AnInvalidCodeAfterMakeUp_IsInvalid_AndRestoresThePosition()
    {
        string bits = Bits(white: false, 640) + "0000000000000001";
        CcittBitReader reader = new(CcittTestBits.Pack(bits));

        Assert.AreEqual(CcittCodeStatus.Invalid, CcittCodes.TryReadRun(ref reader, black: true, limit: 10000, out int run));
        Assert.AreEqual(0, run);
        Assert.AreEqual(0L, reader.Position);
    }

    // ------------------------------------------------------------------ the encoder side

    [TestMethod]
    public void TryGetCode_GivesTheTableCode_ForEveryRunWithASingleCode()
    {
        foreach (bool black in new[] { false, true })
        {
            foreach ((int run, string bits) in Table(black))
            {
                Assert.IsTrue(CcittCodes.TryGetCode(black, run, out uint value, out int length), $"run {run}");
                Assert.AreEqual(bits.Length, length, $"run {run}");
                Assert.AreEqual(Convert.ToUInt32(bits, 2), value, $"run {run}");
            }
        }
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(65)]
    [DataRow(100)]
    [DataRow(1729)]
    [DataRow(1730)]
    [DataRow(2561)]
    [DataRow(2624)]
    [DataRow(int.MaxValue)]
    [DataRow(int.MinValue)]
    public void TryGetCode_RefusesARunWithoutASingleCode(int run)
    {
        Assert.IsFalse(CcittCodes.TryGetCode(black: false, run, out uint bits, out int length));
        Assert.AreEqual(0u, bits);
        Assert.AreEqual(0, length);
        Assert.IsFalse(CcittCodes.TryGetCode(black: true, run, out _, out _));
    }

    [TestMethod]
    public void GetRunLength_MapsTheTableIndexToTheRun()
    {
        Assert.AreEqual(0, CcittCodes.GetRunLength(0));
        Assert.AreEqual(63, CcittCodes.GetRunLength(63));
        Assert.AreEqual(64, CcittCodes.GetRunLength(64));
        Assert.AreEqual(1728, CcittCodes.GetRunLength(90));
        Assert.AreEqual(1792, CcittCodes.GetRunLength(91));
        Assert.AreEqual(CcittCodes.MaxMakeUpRun, CcittCodes.GetRunLength(CcittCodes.CodesPerColor - 1));
    }

    // ------------------------------------------------------------------ two-dimensional modes

    [TestMethod]
    [DataRow("0001", "Pass", 0)]
    [DataRow("001", "Horizontal", 0)]
    [DataRow("1", "Vertical0", 0)]
    [DataRow("011", "VerticalRight1", 1)]
    [DataRow("000011", "VerticalRight2", 2)]
    [DataRow("0000011", "VerticalRight3", 3)]
    [DataRow("010", "VerticalLeft1", -1)]
    [DataRow("000010", "VerticalLeft2", -2)]
    [DataRow("0000010", "VerticalLeft3", -3)]
    [DataRow("0000001", "Extension", 0)]
    public void ModeCodes_DecodeToTheirModes_InBothFillOrders(string bits, string modeName, int offset)
    {
        CcittMode expected = Enum.Parse<CcittMode>(modeName);
        foreach (bool lsb in new[] { false, true })
        {
            foreach (string tail in new[] { string.Empty, "0", "1", "10110", "0000000" })
            {
                CcittBitReader reader = new(CcittTestBits.Pack(bits + tail, lsb), lsb);

                Assert.AreEqual(CcittCodeStatus.Ok, CcittCodes.TryReadMode(ref reader, out CcittMode mode), bits + tail);
                Assert.AreEqual(expected, mode);
                Assert.AreEqual(bits.Length, reader.Position);
                Assert.AreEqual(offset, CcittCodes.GetVerticalOffset(mode));
                Assert.AreEqual(expected is not (CcittMode.Pass or CcittMode.Horizontal or CcittMode.Extension), CcittCodes.IsVertical(mode));
            }
        }
    }

    [TestMethod]
    public void ModeCodes_CoverEverySevenBitPrefixExceptTheEolStart()
    {
        // The nine codes and the extension prefix are a complete prefix code over seven bits except the all-zero prefix.
        for (int pattern = 0; pattern < 128; pattern++)
        {
            string bits = Convert.ToString(pattern, 2).PadLeft(7, '0');
            CcittBitReader reader = new(CcittTestBits.Pack(bits + "1"));
            CcittCodeStatus status = CcittCodes.TryReadMode(ref reader, out CcittMode mode);

            if (pattern == 0)
            {
                Assert.AreEqual(CcittCodeStatus.Invalid, status, bits);
                Assert.AreEqual(CcittMode.Invalid, mode);
                Assert.AreEqual(0L, reader.Position);
            }
            else
            {
                Assert.AreEqual(CcittCodeStatus.Ok, status, bits);
                Assert.AreNotEqual(CcittMode.Invalid, mode, bits);
            }
        }
    }

    [TestMethod]
    public void ModeCodes_ExtensionLeavesTheThreeExtensionBitsToTheCaller()
    {
        // 0000001 followed by 111 is the uncompressed mode entry of T.6.
        CcittBitReader reader = new(CcittTestBits.Pack("0000001 111 1"));

        Assert.AreEqual(CcittCodeStatus.Ok, CcittCodes.TryReadMode(ref reader, out CcittMode mode));
        Assert.AreEqual(CcittMode.Extension, mode);
        Assert.IsTrue(reader.TryRead(3, out uint extension));
        Assert.AreEqual(0b111u, extension);
    }

    [TestMethod]
    public void ModeCodes_CutOffAtTheEnd_AreEndOfData()
    {
        // 000 is the start of pass, VR2, VL2, VR3, VL3 and the extension: the data stopped inside a code.
        CcittBitReader reader = new(CcittTestBits.Pack("11111 000"));
        Assert.IsTrue(reader.TrySkip(5));

        Assert.AreEqual(CcittCodeStatus.EndOfData, CcittCodes.TryReadMode(ref reader, out CcittMode mode));
        Assert.AreEqual(CcittMode.Invalid, mode);
        Assert.AreEqual(5L, reader.Position);

        // The same bits with seven zeros of padding behind: the data holds the all-zero prefix, which is no mode code.
        reader = new CcittBitReader(CcittTestBits.Pack("00000000"));
        Assert.AreEqual(CcittCodeStatus.Invalid, CcittCodes.TryReadMode(ref reader, out mode));
    }

    [TestMethod]
    public void NonVerticalModes_HaveNoVerticalOffset()
    {
        Assert.AreEqual(0, CcittCodes.GetVerticalOffset(CcittMode.Pass));
        Assert.AreEqual(0, CcittCodes.GetVerticalOffset(CcittMode.Horizontal));
        Assert.AreEqual(0, CcittCodes.GetVerticalOffset(CcittMode.Extension));
        Assert.AreEqual(0, CcittCodes.GetVerticalOffset(CcittMode.Invalid));
        Assert.IsFalse(CcittCodes.IsVertical(CcittMode.Invalid));
    }

    // ------------------------------------------------------------------ EOL

    [TestMethod]
    public void Eol_IsElevenZerosAndAOne()
    {
        foreach (bool lsb in new[] { false, true })
        {
            CcittBitReader reader = new(CcittTestBits.Pack("000000000001" + Trailer, lsb), lsb);

            Assert.IsTrue(CcittCodes.TryReadEol(ref reader, out int fill));
            Assert.AreEqual(0, fill);
            Assert.AreEqual(CcittCodes.EolLength, reader.Position);
        }
    }

    [TestMethod]
    public void Eol_AcceptsFillBitsBeforeIt_AndCountsThem()
    {
        foreach (bool lsb in new[] { false, true })
        {
            foreach (int fillBits in new[] { 1, 4, 7, 20, 33, 70 })
            {
                CcittBitReader reader = new(CcittTestBits.Pack(new string('0', fillBits) + "000000000001" + Trailer, lsb), lsb);

                Assert.IsTrue(CcittCodes.TryReadEol(ref reader, out int fill), $"fill {fillBits}");
                Assert.AreEqual(fillBits, fill);
                Assert.AreEqual(fillBits + CcittCodes.EolLength, reader.Position);
            }
        }
    }

    [TestMethod]
    [DataRow("00000000001", DisplayName = "ten zeros and a one")]
    [DataRow("0000000000", DisplayName = "ten zeros then the end")]
    [DataRow("00000000000000000000", DisplayName = "only zeros")]
    [DataRow("0011010100000", DisplayName = "a run code")]
    [DataRow("1", DisplayName = "a one")]
    public void NotAnEol_IsRefused_WithoutMoving(string bits)
    {
        CcittBitReader reader = new(CcittTestBits.Pack("111 " + bits));
        Assert.IsTrue(reader.TrySkip(3));

        Assert.IsFalse(CcittCodes.TryReadEol(ref reader, out int fill));
        Assert.AreEqual(0, fill);
        Assert.AreEqual(3L, reader.Position);
    }

    [TestMethod]
    public void Eol_AtTheEndOfTheData_OrInAnEmptyStream_IsRefused()
    {
        CcittBitReader empty = new([]);
        Assert.IsFalse(CcittCodes.TryReadEol(ref empty, out _));

        // Eleven zeros that run out before the one bit.
        CcittBitReader zeros = new(CcittTestBits.Pack("11111 000000000000"));
        Assert.IsTrue(zeros.TrySkip(5));
        Assert.IsFalse(CcittCodes.TryReadEol(ref zeros, out _));
        Assert.AreEqual(5L, zeros.Position);
    }

    // ------------------------------------------------------------------ helpers

    private static string Bits(bool white, int run)
    {
        return (white ? CcittTestTables.White : CcittTestTables.Black).Single(c => c.Run == run).Bits;
    }
}

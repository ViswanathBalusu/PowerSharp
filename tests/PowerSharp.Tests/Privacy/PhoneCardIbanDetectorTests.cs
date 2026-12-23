// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Privacy;
using PowerSharp.Privacy.Detectors;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Privacy;

/// <summary>Phone numbers, card numbers and IBANs (T40.13.03). The numbers are test numbers of the schemes, examples of the IBAN registry, or lie in ranges kept free for fiction where a country has one.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-083")]
public sealed class PhoneCardIbanDetectorTests
{
    [TestMethod]
    [DataRow("Call +1 212-555-0100 now", "+1 212-555-0100")]
    [DataRow("+442079460000", "+442079460000")]
    [DataRow("+49 (0)30 23125 000.", "+49 (0)30 23125 000")]
    [DataRow("tel:+12125550100", "+12125550100")]
    [DataRow("0044 20 7946 0000", "0044 20 7946 0000")]
    [DataRow("(212) 555-0100", "(212) 555-0100")]
    [DataRow("1-212-555-0100", "1-212-555-0100")]
    [DataRow("212.555.0100, 212 555 0101", "212.555.0100|212 555 0101")]
    [DataRow("020 7946 0000", "020 7946 0000")]
    [DataRow("(020) 7946 0000", "(020) 7946 0000")]
    [DataRow("07700 900123", "07700 900123")]
    [DataRow("030 23125 000", "030 23125 000")]
    [DataRow("030/23125-000", "030/23125-000")]
    [DataRow("01 99 00 12 34", "01 99 00 12 34")]
    [DataRow("0199001234", "0199001234")]
    [DataRow("99999 00000", "99999 00000")]
    [DataRow("03-0000-0000", "03-0000-0000")]
    [DataRow("(11) 90000-0000", "(11) 90000-0000")]
    public void Phone_IsFound(string text, string expected)
    {
        EmailIpDetectorTests.Check(new PhoneDetector(PhoneDetector.KnownRegions), PiiCategories.PhoneNumber, text, expected);
    }

    [TestMethod]
    [DataRow("2125550100")]
    [DataRow("112-555-0100")]
    [DataRow("555-0100")]
    [DataRow("31.12.2026")]
    [DataRow("01.02.2026 10:30")]
    [DataRow("2026-01-02 2026-01-03")]
    [DataRow("0.25 0.50 0.75")]
    [DataRow("1,234,567,890")]
    [DataRow("a0199001234")]
    [DataRow("1 2 3 4 5 6 7 8 9 10")]
    [DataRow("{3F2504E0-4F89-0123-9A0C-0305E82C3301}")]
    public void Phone_IsNotFound(string text)
    {
        EmailIpDetectorTests.Check(new PhoneDetector(PhoneDetector.KnownRegions), PiiCategories.PhoneNumber, text, string.Empty);
    }

    [TestMethod]
    public void Phone_NationalFormatsFollowTheRegions()
    {
        EmailIpDetectorTests.Check(new PhoneDetector(["US"]), PiiCategories.PhoneNumber, "020 7946 0000 or 212-555-0100 or +44 20 7946 0000", "212-555-0100|+44 20 7946 0000");
        EmailIpDetectorTests.Check(new PhoneDetector([]), PiiCategories.PhoneNumber, "212-555-0100", string.Empty);
    }

    [TestMethod]
    [DataRow("4111 1111 1111 1111", "4111 1111 1111 1111")]
    [DataRow("Card 4111111111111111.", "4111111111111111")]
    [DataRow("5555-5555-5555-4444", "5555-5555-5555-4444")]
    [DataRow("3782 822463 10005", "3782 822463 10005")]
    [DataRow("6011111111111117", "6011111111111117")]
    [DataRow("4222222222222", "4222222222222")]
    public void Card_IsFound(string text, string expected)
    {
        EmailIpDetectorTests.Check(new PaymentCardDetector(), PiiCategories.PaymentCardNumber, text, expected);
    }

    [TestMethod]
    [DataRow("4111 1111 1111 1112")]
    [DataRow("4111  1111  1111  1111")]
    [DataRow("x4111111111111111")]
    [DataRow("41111111111111110000")]
    [DataRow("0000000000000000")]
    [DataRow("1.4111111111111111")]
    public void Card_IsNotFound(string text)
    {
        EmailIpDetectorTests.Check(new PaymentCardDetector(), PiiCategories.PaymentCardNumber, text, string.Empty);
    }

    [TestMethod]
    [DataRow("GB29 NWBK 6016 1331 9268 19", "GB29 NWBK 6016 1331 9268 19")]
    [DataRow("DE89370400440532013000!", "DE89370400440532013000")]
    [DataRow("iban: fr14 2004 1010 0505 0001 3m02 606", "fr14 2004 1010 0505 0001 3m02 606")]
    [DataRow("NO9386011117947", "NO9386011117947")]
    public void Iban_IsFound(string text, string expected)
    {
        EmailIpDetectorTests.Check(new IbanDetector(), PiiCategories.Iban, text, expected);
    }

    [TestMethod]
    [DataRow("GB28 NWBK 6016 1331 9268 19")]
    [DataRow("DE8937040044053201300")]
    [DataRow("DE893704004405320130001")]
    [DataRow("ZZ89370400440532013000")]
    [DataRow("DE89")]
    public void Iban_IsNotFound(string text)
    {
        EmailIpDetectorTests.Check(new IbanDetector(), PiiCategories.Iban, text, string.Empty);
    }

    [TestMethod]
    public void AMatchInsideAnotherOne_IsLeftOut()
    {
        var scanner = new PiiScanner(new RedactionOptions(), CancellationToken.None);

        Assert.AreEqual(PiiCategories.Iban, scanner.Scan("DE89370400440532013000").Single().Category);
        Assert.AreEqual(PiiCategories.PaymentCardNumber, scanner.Scan("4111 1111 1111 1111").Single().Category);
        Assert.AreEqual(PiiCategories.EmailAddress, scanner.Scan("jane@[192.0.2.1]").Single().Category);
    }
}

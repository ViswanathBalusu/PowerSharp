// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Formats.Odf;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Merging;

/// <summary>What a merge and a conversion do with a presentation that was opened with an OpenPGP key (FR-ODP-349): its copy in memory is as protected as it is.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-349")]
public sealed class OpenPgpSourceTests
{
    // An OpenPGP key for P-256 after RFC 9580 sections 4.2, 5.2.3 and 5.5.2: a primary key that is only named, and a subkey that encrypts.
    private static byte[] PublicKey(ECDiffieHellman key)
    {
        ECPoint point = key.ExportParameters(includePrivateParameters: false).Q;
        byte[] created = [0x69, 0x55, 0xB9, 0x00];
        byte[] curve = [8, 0x2A, 0x86, 0x48, 0xCE, 0x3D, 3, 1, 7, 0x02, 0x03, 4, .. point.X!, .. point.Y!];
        return
        [
            .. Packet(6, [4, .. created, 19, .. curve]),
            .. Packet(14, [4, .. created, 18, .. curve, 3, 1, 8, 7]),
            .. Packet(2, [4, 0x18, 19, 8, 0, 9, 5, 2, .. created, 2, 27, 0x0C, 0, 0, 0, 0]),
        ];

        static byte[] Packet(byte type, byte[] body)
        {
            return [(byte)(0xC0 | type), (byte)body.Length, .. body];
        }
    }

    private static Presentation Opened(string name, int slides)
    {
        using var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        byte[] publicKey = PublicKey(key);
        using Presentation deck = MergeDecks.Deck(name, slides);
        var file = new MemoryStream();
        deck.Save(file, DocumentFormat.Odp, new SaveOptions { Odp = new OdpSaveOptions { Encryption = new OdfEncryptionOptions { OpenPgpRecipients = [OpenPgpRecipient.FromPublicKey(publicKey)] } } });
        file.Position = 0;
        return Presentation.Load(file, new LoadOptions { Odp = new OdpLoadOptions { OpenPgpKeys = [new OpenPgpPrivateKey(publicKey, key)] } });
    }

    [TestMethod]
    public void AsTheFirstSource_TheResultIsAsProtected()
    {
        using Presentation first = Opened("Locked", 2);
        using Presentation second = MergeDecks.Deck("Open", 1);

        using Presentation merged = PresentationMerger.MergeToPresentation([new MergeSource(Presentation: first), new MergeSource(Presentation: second)]);

        Assert.HasCount(3, merged.Slides);
        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => MergeDecks.Save(merged));
        merged.Security.RemovePassword();
        Assert.IsNotEmpty(MergeDecks.Save(merged));
        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => MergeDecks.Save(first), "The merge leaves its source as it was.");
    }

    [TestMethod]
    public void AsALaterSourceThatIsScaled_ItsSlidesAreTakenAsWithAPassword()
    {
        using Presentation first = MergeDecks.Deck("Open", 1, SlideSizePreset.Screen4x3);
        using Presentation locked = Opened("Locked", 1);
        using Presentation withPassword = MergeDecks.Deck("Password", 1);
        using var password = SecretValue.FromChars("tulip-42");
        withPassword.Security.SetPassword(password);

        using Presentation merged = PresentationMerger.MergeToPresentation(
            [new MergeSource(Presentation: first), new MergeSource(Presentation: locked), new MergeSource(Presentation: withPassword)]);

        Assert.HasCount(3, merged.Slides);
        Assert.IsNotEmpty(MergeDecks.Save(merged));
    }

    [TestMethod]
    [DataRow(ExportFormat.Pptx)]
    [DataRow(ExportFormat.Ppt)]
    [DataRow(ExportFormat.Odp)]
    [DataRow(ExportFormat.Fodp)]
    public void AConversionToADocument_IsRefused_AndToTextIsNot(ExportFormat format)
    {
        using Presentation locked = Opened("Locked", 1);
        using var output = new MemoryStream();

        _ = Assert.Throws<FeatureNotSupportedException>(() => Converter.Convert(locked, output, format));
        Assert.AreEqual(0L, output.Length);

        _ = Converter.Convert(locked, output, ExportFormat.Markdown);
        Assert.IsGreaterThan(0L, output.Length);
    }
}

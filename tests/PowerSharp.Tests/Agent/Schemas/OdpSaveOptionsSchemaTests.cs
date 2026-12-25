// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Ppt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Schemas;

/// <summary>Tests of <c>odpSaveOptions</c> (T23.24.02): its schema, its values and its errors.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-502")]
public sealed class OdpSaveOptionsSchemaTests
{
    public static IEnumerable<(string Json, OdpSaveOptions Expected)> Values()
    {
        yield return ("{}", new OdpSaveOptions());
        yield return ("""{"version":"odf12"}""", new OdpSaveOptions { Version = OdfVersion.Odf12 });
        yield return ("""{"version":"odf13"}""", new OdpSaveOptions { Version = OdfVersion.Odf13 });
        yield return ("""{"version":"odf14"}""", new OdpSaveOptions { Version = OdfVersion.Odf14 });
        yield return ("""{"extensions":[]}""", new OdpSaveOptions { Extensions = OdfExtensions.None });
        yield return ("""{"extensions":["libreOffice"]}""", new OdpSaveOptions { Extensions = OdfExtensions.LibreOffice });
        yield return ("""{"extensions":["powerSharpRoundTrip"]}""", new OdpSaveOptions { Extensions = OdfExtensions.PowerSharpRoundTrip });
        yield return ("""{"extensions":["powerSharpRoundTrip","libreOffice"]}""", new OdpSaveOptions());
        yield return ("""{"flat":false}""", new OdpSaveOptions());
        yield return ("""{"template":false}""", new OdpSaveOptions());
        yield return ("""{"tableStyles":"templateAndDirect"}""", new OdpSaveOptions { TableStyles = TableStyleOutput.TemplateAndDirect });
        yield return ("""{"tableStyles":"directOnly"}""", new OdpSaveOptions { TableStyles = TableStyleOutput.DirectOnly });
        yield return ("""{"writeThumbnail":false}""", new OdpSaveOptions { WriteThumbnail = false });
        yield return ("""{"writeObjectReplacements":false}""", new OdpSaveOptions { WriteObjectReplacements = false });
        yield return ("""{"writeSvgRasterFallback":false}""", new OdpSaveOptions { WriteSvgRasterFallback = false });
        yield return ("""{"embedFonts":true}""", new OdpSaveOptions { EmbedFonts = true });
        yield return ("""{"encryption":{}}""", new OdpSaveOptions());
        yield return ("""{"encryption":{"cipher":"aes256Cbc","pbkdf2Iterations":10000,"encryptThumbnail":true}}""", new OdpSaveOptions { Encryption = new OdfEncryptionOptions { Pbkdf2Iterations = 10_000, EncryptThumbnail = true } });
        yield return ("""{"version":"odf14","encryption":{"cipher":"aes256Gcm","pbkdf2Iterations":10000000}}""", new OdpSaveOptions { Version = OdfVersion.Odf14, Encryption = new OdfEncryptionOptions { Cipher = OdfCipher.Aes256Gcm, Pbkdf2Iterations = 10_000_000 } });
        yield return ("""{"lossPolicy":"approximateAndReport"}""", new OdpSaveOptions { LossPolicy = ConversionLossPolicy.ApproximateAndReport });
        yield return ("""{"lossPolicy":"dropAndReport"}""", new OdpSaveOptions { LossPolicy = ConversionLossPolicy.DropAndReport });
        yield return ("""{"lossPolicy":"fail"}""", new OdpSaveOptions { LossPolicy = ConversionLossPolicy.Fail });
    }

    [TestMethod]
    [DynamicData(nameof(Values))]
    public void EachValue_IsTheOption(string json, OdpSaveOptions expected)
    {
        OdpSaveOptionsJson options = Read(json);

        Assert.IsEmpty(options.Validate(DocumentFormat.Odp));
        Assert.AreEqual(expected, options.ToOptions());
        options.ToOptions().Validate();
    }

    [TestMethod]
    [DataRow("""{"flat":true}""", DocumentFormat.Fodp)]
    [DataRow("""{"template":true}""", DocumentFormat.Otp)]
    [DataRow("""{"flat":false,"template":false}""", DocumentFormat.Odp)]
    public void FlatAndTemplate_HaveToAgreeWithTheFormat(string json, DocumentFormat format)
    {
        OdpSaveOptionsJson options = Read(json);

        Assert.IsEmpty(options.Validate(format));
        Assert.AreEqual(options.Flat ?? false, options.ToOptions().Flat);
        Assert.AreEqual(options.Template ?? false, options.ToOptions().Template);
        Assert.IsNotEmpty(options.Validate(format == DocumentFormat.Odp ? DocumentFormat.Fodp : DocumentFormat.Odp));
    }

    [TestMethod]
    public void Members_AreThoseOfTheOptionsButTheHostOnlyOne()
    {
        CollectionAssert.AreEqual(Names(typeof(OdpSaveOptions)).Where(static name => name != nameof(OdpSaveOptions.ReportCollector)).ToArray(), Names(typeof(OdpSaveOptionsJson)));
        CollectionAssert.AreEqual(Names(typeof(OdfEncryptionOptions)), Names(typeof(OdfEncryptionOptionsJson)));
        CollectionAssert.AreEqual(Camel<OdfVersion>(), OdpSaveOptionsJson.VersionNames);
        CollectionAssert.AreEqual(Camel<OdfExtensions>()[1..], OdpSaveOptionsJson.ExtensionNames);
        CollectionAssert.AreEqual(Camel<TableStyleOutput>(), OdpSaveOptionsJson.TableStyleNames);
        CollectionAssert.AreEqual(Camel<OdfCipher>(), OdpSaveOptionsJson.CipherNames);
        CollectionAssert.AreEquivalent(Camel<ConversionLossPolicy>(), OdpSaveOptionsJson.PolicyNames);

        static string[] Names(Type type)
        {
            return [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(static property => property.Name).Order(StringComparer.Ordinal)];
        }

        static string[] Camel<T>()
            where T : struct, Enum
        {
            return [.. Enum.GetNames<T>().Select(JsonNamingPolicy.CamelCase.ConvertName)];
        }
    }

    [TestMethod]
    [Requirement("FR-ODP-349")]
    public void Recipients_AreReadAndChecked()
    {
        const string Key = PowerSharp.Tests.Security.OpenPgp.OpenPgpVectors.PublicKey;
        static OdpSaveOptionsJson With(string? version, params string[] keys)
        {
            return new() { Version = version, Encryption = new OdfEncryptionOptionsJson { OpenPgpRecipients = keys } };
        }

        OdpSaveOptionsJson options = With(null, Key);
        Assert.IsEmpty(options.Validate(DocumentFormat.Odp));
        Assert.AreEqual("4932CDF0A7B734C3", options.ToOptions().Encryption.OpenPgpRecipients.Single().KeyId);
        Assert.IsEmpty(With("odf12").Validate(DocumentFormat.Fodp));

        OpError wrong = With(null, Key, "AAAA", "*").Validate(DocumentFormat.Odp)[0];
        Assert.AreEqual("PSA2301", wrong.Code);
        Assert.AreEqual("/encryption/openPgpRecipients/1", wrong.JsonPointer);
        Assert.AreEqual("/encryption/openPgpRecipients/2", With(null, Key, Key, "*").Validate(DocumentFormat.Odp).Single().JsonPointer);
        Assert.AreEqual("/encryption/openPgpRecipients", With("odf12", Key).Validate(DocumentFormat.Odp).Single().JsonPointer);
        Assert.AreEqual("/encryption/openPgpRecipients", With(null, Key).Validate(DocumentFormat.Fodp).Single().JsonPointer);
        Assert.AreEqual("/encryption/openPgpRecipients", With(null, new string[1025]).Validate(DocumentFormat.Odp).Single().JsonPointer);
    }

    [TestMethod]
    [DataRow("""{"version":"1.3"}""", "/version", "1.3")]
    [DataRow("""{"version":"ODF13"}""", "/version", "ODF13")]
    [DataRow("""{"extensions":["libreOffice","calligra"]}""", "/extensions/1", "calligra")]
    [DataRow("""{"flat":true}""", "/flat", "true")]
    [DataRow("""{"template":true}""", "/template", "true")]
    [DataRow("""{"tableStyles":"both"}""", "/tableStyles", "both")]
    [DataRow("""{"encryption":{"cipher":"blowfish"}}""", "/encryption/cipher", "blowfish")]
    [DataRow("""{"encryption":{"cipher":"aes256Gcm"}}""", "/encryption/cipher", "aes256Gcm")]
    [DataRow("""{"encryption":{"pbkdf2Iterations":9999}}""", "/encryption/pbkdf2Iterations", "9999")]
    [DataRow("""{"encryption":{"pbkdf2Iterations":10000001}}""", "/encryption/pbkdf2Iterations", "10000001")]
    [DataRow("""{"lossPolicy":"ignore"}""", "/lossPolicy", "ignore")]
    public void AWrongValue_IsPSA2301_AtItsPlace(string json, string place, string found)
    {
        OpError error = Read(json).Validate(DocumentFormat.Odp).Single();

        Assert.AreEqual("PSA2301", error.Code);
        Assert.AreEqual(place, error.JsonPointer);
        Assert.AreEqual(found, error.Found);
        Assert.IsNotEmpty(error.Expected);

        using Presentation deck = Deck(sections: false);
        ApplyResult result = deck.Apply([new PreviewConversionOperation { Format = "odp", OdpSaveOptions = Read(json) }]);
        OpError applied = result.Errors.Single();
        Assert.AreEqual("PSA2301", applied.Code);
        Assert.AreEqual("/ops/0/odpSaveOptions" + place, applied.JsonPointer);
    }

    [TestMethod]
    [DataRow("""{"writeThumbnail":"yes"}""")]
    [DataRow("""{"password":"x"}""")]
    [DataRow("""{"reportCollector":{}}""")]
    [DataRow("""{"encryption":{"password":"x"}}""")]
    [DataRow("[]")]
    public void WhatTheSchemaDoesNotHave_IsRefused(string json)
    {
        Assert.IsFalse(OdpSaveOptionsJson.TryRead(JsonElement.Parse(json), out _, out IReadOnlyList<OpError> errors));
        Assert.IsNotEmpty(errors);
        Assert.IsTrue(errors.All(static error => error.Code.StartsWith("PSA38", StringComparison.Ordinal)));
    }

    [TestMethod]
    [Requirement("FR-ODP-501")]
    [DataRow("odp", DocumentFormat.Odp)]
    [DataRow("otp", DocumentFormat.Otp)]
    [DataRow("fodp", DocumentFormat.Fodp)]
    public void PreviewConversion_TakesTheOptions(string name, DocumentFormat format)
    {
        using Presentation deck = Deck(sections: true);
        long version = deck.Version;
        const string Json = """{"extensions":[],"version":"odf12"}""";

        ApplyResult result = deck.Apply([new PreviewConversionOperation { Format = name, OdpSaveOptions = Read(Json) }]);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join('\n', result.Errors));
        Assert.AreEqual(version, deck.Version);
        var expected = new SaveOptions { Odp = new OdpSaveOptions { Extensions = OdfExtensions.None, Version = OdfVersion.Odf12 } };
        string report = ConversionReport.FromJson(result.Operations[0].Data!.Value.GetRawText()).ToJson();
        Assert.AreEqual(PptConversion.Preview(deck, expected, format, CancellationToken.None).ToJson(), report);
        Assert.AreNotEqual(PptConversion.Preview(deck, format).ToJson(), report, "Without the extensions more is lost.");
    }

    [TestMethod]
    [DataRow("ppt", null, "PSA2202", "/ops/0/odpSaveOptions")]
    [DataRow("odp", "fail", "PSA2301", "/ops/0/options/lossPolicy")]
    public void OptionsThatDoNotFitTogether_AreRefused(string format, string? policy, string code, string place)
    {
        using Presentation deck = Deck(sections: false);

        ApplyResult result = deck.Apply(
            [new PreviewConversionOperation { Format = format, Options = policy is null ? null : new PreviewConversionOptions { LossPolicy = policy }, OdpSaveOptions = new OdpSaveOptionsJson { LossPolicy = "fail" } }]);

        OpError error = result.Errors.Single();
        Assert.AreEqual(code, error.Code);
        Assert.AreEqual(place, error.JsonPointer);
    }

    private static OdpSaveOptionsJson Read(string json)
    {
        Assert.IsTrue(OdpSaveOptionsJson.TryRead(JsonElement.Parse(json), out OdpSaveOptionsJson? options, out IReadOnlyList<OpError> errors), string.Join('\n', errors));
        return options;
    }

    private static Presentation Deck(bool sections)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        if (sections)
        {
            _ = presentation.Sections.Add("Part one", slide);
        }

        return presentation;
    }
}

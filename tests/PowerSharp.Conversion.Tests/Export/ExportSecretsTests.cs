// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.Ai.Export;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Export;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-483")]
public sealed class ExportSecretsTests
{
    private const string Inline = "{\"format\":\"pdf\",\"pdf\":{\"encryption\":{\"userPassword\":\"" + ExportHost.Secret + "\"}},\"output\":{\"target\":\"a.pdf\"}}";
    private const string Reference = "{\"format\":\"pdf\",\"pdf\":{\"encryption\":{\"userPasswordRef\":\"" + ExportHost.SecretName + "\",\"permissions\":[\"print\"]}},\"output\":{\"target\":\"a.pdf\"}}";

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public async Task Reference_IsResolvedByTheHost_AndTheSecretIsNowhere()
    {
        var host = new ExportHost();
        JsonElement result = await RunAsync(Reference, host.Services);
        Assert.IsTrue(result.TryGetProperty("written", out JsonElement written) && written.GetBoolean(), result.ToString());
        Assert.Contains("/Encrypt", Encoding.Latin1.GetString(host.Files["a.pdf"]));
        Assert.DoesNotContain(ExportHost.Secret, Encoding.Latin1.GetString(host.Files["a.pdf"]));
        AssertRedacted(result);
    }

    [TestMethod]
    public async Task PasswordInTheRequest_IsRefusedWithoutRepeatingIt()
    {
        var host = new ExportHost();
        JsonElement result = await RunAsync(Inline, host.Services);
        JsonElement error = ExportHost.Error(result, "PSA2705", "/pdf/encryption/userPassword");
        StringAssert.Contains(error.GetProperty("hint").GetString(), "userPasswordRef");
        AssertRedacted(result);
        Assert.IsEmpty(host.Opened);
    }

    [TestMethod]
    public async Task PasswordInTheRequest_WorksWhenTheHostAllowsIt()
    {
        var host = new ExportHost();
        JsonElement result = await RunAsync(Inline, host.Services with { AllowInlineSecrets = true });
        Assert.IsTrue(result.TryGetProperty("written", out _), result.ToString());
        Assert.Contains("/Encrypt", Encoding.Latin1.GetString(host.Files["a.pdf"]));
        AssertRedacted(result);

        // Another mistake in the same request does not bring the password up either.
        AssertRedacted(await RunAsync(Inline.Replace("\"userPassword\"", "\"other\":1,\"userPassword\"", StringComparison.Ordinal), host.Services with { AllowInlineSecrets = true }));
        AssertRedacted(await RunAsync(Inline.Replace("\"format\":\"pdf\"", "\"format\":\"png\"", StringComparison.Ordinal), host.Services with { AllowInlineSecrets = true }));
    }

    [TestMethod]
    public async Task UnknownReference_IsNotRepeated()
    {
        // A model that puts the password where the reference belongs must not see it come back.
        JsonElement result = await RunAsync(Reference.Replace(ExportHost.SecretName, ExportHost.Secret, StringComparison.Ordinal), new ExportHost().Services);
        ExportHost.Error(result, "PSA2705", "/pdf/encryption/userPasswordRef");
        AssertRedacted(result);

        result = await RunAsync(Reference, new ExportHostServices(new ExportHost(), ExportSecretResolvers.None));
        ExportHost.Error(result, "PSA2705", "/pdf/encryption/userPasswordRef");
    }

    private static void AssertRedacted(JsonElement result)
    {
        Assert.DoesNotContain(ExportHost.Secret, result.GetRawText());
    }

    private async Task<JsonElement> RunAsync(string request, ExportHostServices host)
    {
        using Presentation presentation = FormatDispatchTests.Deck(1);
        return await ExportHost.RunAsync(presentation, request, host, TestContext.CancellationToken);
    }
}

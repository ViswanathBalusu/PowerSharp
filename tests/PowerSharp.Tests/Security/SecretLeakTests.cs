// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security;

/// <summary>
/// The secret-leak test (T32.13.03, FR-SEC-233, TR-SEC-006): the security operations run with canary passwords and a canary plaintext while the
/// diagnostics, the activities, the measurements, every exception thrown and the text of the objects involved are recorded, and no password,
/// package key or decrypted byte appears in any of it in any usual encoding.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-233")]
[Requirement("TR-SEC-006")]
public sealed class SecretLeakTests
{
    private const string Password = "Canary-Pw-7f3Qz\u00E9";
    private const string WrongPassword = "Wrong-Canary-9kLm";
    private const string Plaintext = "PLAINTEXT-CANARY-4417";

    private sealed class Recorder : IDisposable
    {
        private readonly List<string> _records = [];
        private readonly ActivityListener _activities;
        private readonly MeterListener _meters = new();

        public Recorder()
        {
            AppDomain.CurrentDomain.FirstChanceException += OnException;
            _activities = new ActivityListener
            {
                ShouldListenTo = static _ => true,
                Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
                ActivityStopped = activity => Add(activity.DisplayName + " " + string.Join(";", activity.TagObjects.Select(static t => t.Key + "=" + t.Value))
                    + " " + string.Join(";", activity.Events.Select(static e => e.Name + ":" + string.Join(",", e.Tags.Select(static t => t.Value))))
                    + " " + activity.StatusDescription),
            };
            ActivitySource.AddActivityListener(_activities);
            _meters.InstrumentPublished = static (instrument, listener) => listener.EnableMeasurementEvents(instrument);
            _meters.SetMeasurementEventCallback<long>((instrument, _, tags, _) => AddTags(instrument.Name, tags));
            _meters.SetMeasurementEventCallback<double>((instrument, _, tags, _) => AddTags(instrument.Name, tags));
            _meters.Start();
        }

        public CollectingDiagnosticsSink Sink { get; } = new();

        public void Add(string? text)
        {
            lock (_records)
            {
                _records.Add(text ?? string.Empty);
            }
        }

        public List<string> All()
        {
            foreach (Diagnostic diagnostic in Sink.Diagnostics)
            {
                Add(diagnostic.ToString() + " " + diagnostic.Message);
            }

            lock (_records)
            {
                return [.. _records];
            }
        }

        public void Dispose()
        {
            AppDomain.CurrentDomain.FirstChanceException -= OnException;
            _activities.Dispose();
            _meters.Dispose();
        }

        private void AddTags(string name, ReadOnlySpan<KeyValuePair<string, object?>> tags)
        {
            var text = new StringBuilder(name);
            foreach (KeyValuePair<string, object?> tag in tags)
            {
                text.Append(';').Append(tag.Key).Append('=').Append(Convert.ToString(tag.Value, CultureInfo.InvariantCulture));
            }

            Add(text.ToString());
        }

        private void OnException(object? sender, FirstChanceExceptionEventArgs e)
        {
            // Text only: nothing that could throw again inside the handler.
            Add(e.Exception.Message + " " + e.Exception.StackTrace);
            foreach (object? value in e.Exception.Data.Values)
            {
                Add(Convert.ToString(value, CultureInfo.InvariantCulture));
            }
        }
    }

    private static List<string> Needles(params byte[][] secrets)
    {
        List<string> needles = [];
        foreach (string text in new[] { Password, WrongPassword, Plaintext })
        {
            needles.Add(text);
            foreach (byte[] bytes in new[] { Encoding.UTF8.GetBytes(text), Encoding.Unicode.GetBytes(text) })
            {
                needles.Add(Convert.ToHexString(bytes));
                needles.Add(Convert.ToBase64String(bytes));
            }
        }

        foreach (byte[] secret in secrets)
        {
            needles.Add(Convert.ToHexString(secret));
            needles.Add(Convert.ToBase64String(secret));
            needles.Add(BitConverter.ToString(secret));
            needles.Add(string.Join(", ", secret));
        }

        return needles;
    }

    private static List<string> Leaks(IEnumerable<string> records, List<string> needles)
    {
        return [.. records.SelectMany(record => needles.Where(needle => record.Contains(needle, StringComparison.OrdinalIgnoreCase)).Select(needle => needle + " in: " + record))];
    }

    [TestMethod]
    public void SecurityOperations_LeakNoSecret()
    {
        using var recorder = new Recorder();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(recorder.Sink));
        using var blobs = new BlobStore();
        using var password = SecretValue.FromChars(Password);
        using var wrong = SecretValue.FromChars(WrongPassword);
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=PowerSharp Test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using X509Certificate2 certificate = request.CreateSelfSigned(new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero));
        using var otherRsa = RSA.Create(2048);
        using X509Certificate2 other = new CertificateRequest("CN=Other", otherRsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
            .CreateSelfSigned(new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero));
        BlobId plain = blobs.Add(new MemoryStream(Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat(Plaintext, 500)))));
        var parameters = new AgileEncryptionParameters(EncryptionCipherAlgorithm.Aes, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha512, 256, 20);
        var agile = new MemoryStream();
        EncryptedContainerWriter.WriteAgile(blobs.Get(plain), parameters, Password, agile, scope, RandomSource.System, [certificate]);
        var standard = new MemoryStream();
        EncryptedContainerWriter.WriteStandard(blobs.Get(plain), Password, standard, scope, RandomSource.System);

        List<byte[]> keys = [];
        AgileEncryptionInfo info = ReadInfo(agile, scope).Agile!;
        using (var verifier = new AgilePasswordVerifier(info, scope))
        {
            recorder.Add(verifier.Verify(wrong).ToString());
            Assert.IsTrue(verifier.Verify(password));
            keys.Add(verifier.PackageKey.ToArray());
            recorder.Add(verifier.ToString());
        }

        using (var verifier = new StandardPasswordVerifier(ReadInfo(standard, scope).Standard!, scope))
        {
            Assert.IsFalse(verifier.Verify(wrong));
            Assert.IsTrue(verifier.Verify(password));
            recorder.Add(verifier.ToString());
        }

        _ = CertificateKeyEncryptor.Decrypt(new MemoryStream(agile.ToArray()), certificate, blobs, scope);
        Record(recorder, () => CertificateKeyEncryptor.Decrypt(new MemoryStream(agile.ToArray()), other, blobs, scope));

        // Damaged containers: every byte of the last kilobyte of the file changed one at a time, and cut files.
        byte[] good = agile.ToArray();
        for (int at = good.Length - 1; at > good.Length - 1024; at -= 101)
        {
            byte[] changed = (byte[])good.Clone();
            changed[at] ^= 0x55;
            Record(recorder, () => CertificateKeyEncryptor.Decrypt(new MemoryStream(changed), certificate, blobs, scope));
        }

        Record(recorder, () => CertificateKeyEncryptor.Decrypt(new MemoryStream(good[..(good.Length / 2)]), certificate, blobs, scope));

        var presentation = Presentation.Create();
        presentation.Security.SetPassword(password);
        presentation.Security.SetWriteProtection(password);
        Assert.IsTrue(presentation.Security.VerifyWriteProtectionPassword(password));
        Assert.IsFalse(presentation.Security.VerifyWriteProtectionPassword(wrong));
        Record(recorder, () => presentation.Security.SetPassword(SecretValue.FromChars(new string('x', 256) + Password)));

        // A password put where the reference belongs.
        var resolver = new SecretReferenceResolver(null, null);
        var context = new ValidationContext(presentation, 0);
        Assert.IsNull(resolver.ResolveSecret(context, "/secretRef", Password));
        Assert.IsNull(resolver.ResolveCertificate(context, "/certificateRef", Password, requirePrivateKey: true));
        foreach (ValidationError error in context.Errors)
        {
            recorder.Add(error.ToString() + error.Message + error.Found + error.Hint + string.Join(",", error.Expected));
        }

        foreach (object? item in new object?[] { password, wrong, presentation.Security, presentation.Security.Encryption, presentation.Security.WriteProtection, info, info.PasswordKeyEncryptor, parameters })
        {
            recorder.Add(item?.ToString());
        }

        List<string> records = recorder.All();
        Assert.IsNotEmpty(records);
        List<string> leaks = Leaks(records, Needles([.. keys]));
        Assert.IsEmpty(leaks, Environment.NewLine + string.Join(Environment.NewLine, leaks.Take(10)));
    }

    [TestMethod]
    public void TheRecorder_SeesAPlantedSecretInEveryChannel()
    {
        using var recorder = new Recorder();
        using var source = new ActivitySource("PowerSharp.Tests.SecretLeak");
        using (Activity? activity = source.StartActivity("plant"))
        {
            _ = activity?.SetTag("password", Password);
        }

        Record(recorder, () => throw new InvalidOperationException(Convert.ToBase64String(Encoding.UTF8.GetBytes(Plaintext))));
        recorder.Add(Convert.ToHexString(Encoding.Unicode.GetBytes(WrongPassword)));

        List<string> leaks = Leaks(recorder.All(), Needles());

        Assert.IsTrue(leaks.Any(static l => l.Contains("plant", StringComparison.Ordinal)));
        Assert.IsGreaterThanOrEqualTo(3, leaks.Count);
    }

    private static EncryptionInfoReadResult ReadInfo(MemoryStream file, OperationScope scope)
    {
        using var compound = CompoundFile.Open(new MemoryStream(file.ToArray()), scope);
        using Stream stream = compound.Root.GetStream("EncryptionInfo")!.OpenRead();
        var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return EncryptionInfoReader.Read(bytes.ToArray(), scope);
    }

    private static void Record(Recorder recorder, Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception) when (exception is PowerSharpException or ArgumentException or InvalidOperationException or IOException)
        {
            recorder.Add(exception.ToString());
        }
    }
}

using System.Buffers.Binary;
using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Diagnostics.Tracing;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.Win32.SafeHandles;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;

namespace PowerSharp.Provenance.Tests;

/// <summary>
/// The private-key handling review of C2PA signing (T40.37.07, FR-ENH-403, FR-ENH-166, with FR-SEC-233 and TR-SEC-006 applied
/// to provenance keys) as executable checks: the public API takes no key bytes, PEM text or passwords; signing goes only
/// through <see cref="IProvenanceSigner"/>; library code never generates, imports, exports or keeps a private key; and nothing
/// a signing run emits (activities, metrics, events, diagnostic-source payloads, trace output, exceptions, <c>ToString</c>
/// text, outputs, data handed to caller code) contains private key material. The review record is
/// docs/security/provenance-keys.md.
/// </summary>
[TestClass]
[TestCategory("Unit")]
[DoNotParallelize] // Resource: process-wide listeners (Trace.Listeners and every ActivitySource, Meter, EventSource and DiagnosticListener).
public sealed class KeyHandlingTests
{
    private const BindingFlags AllDeclared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    private const string ProbeName = "PowerSharp.Provenance.Tests.KeyProbe";
    private const string ProbeEventSourceName = "PowerSharp-Provenance-Tests-KeyProbe";

    private static readonly Assembly s_library = typeof(IProvenanceSigner).Assembly;

    // The names of the public parameters that carry bytes. Each one was classified by the review (docs/security/provenance-keys.md,
    // K1): they carry document data, CBOR or JSON content, digests, claims, payloads to sign or outputs to hash, never key material.
    // A new byte-carrying parameter with another name fails the API check until the review classifies it.
    private static readonly HashSet<string> s_reviewedByteParameterNames =
    [
        "asset", "cbor", "claim", "contentHash", "data", "hash", "manifestStore", "output", "payload", "sha256", "utf8Json", "value",
    ];

    // Parameters whose name contains a key word but that are not key material: the key of a CBOR map entry.
    private static readonly HashSet<string> s_reviewedKeyWordParameters = ["CborValue.TryGetValue(key)"];

    private static readonly HashSet<string> s_keyWords =
    [
        "key", "keys", "pem", "password", "passwords", "passphrase", "secret", "secrets", "pfx", "pkcs", "pkcs8", "pkcs12", "pin",
    ];

    private static readonly string[] s_expectedProbeOperations =
    [
        "Create", "ExportPkcs8PrivateKey", "ImportFromPem", "ExportParameters", "ExportParameters", "CopyWithPrivateKey", "Export",
    ];

    [TestMethod]
    public void PublicApi_EveryMember_TakesAndExposesNoKeyBytesPemTextOrPasswords()
    {
        List<string> violations = [];
        int byteParameters = 0;
        foreach ((string where, string id, ParameterInfo parameter) in GetPublicParameters())
        {
            Type type = parameter.ParameterType;
            string name = parameter.Name ?? string.Empty;
            if (IsKeyObjectType(type))
            {
                violations.Add(where + ": takes a key object or a password");
            }

            if (HasKeyWord(name) && !s_reviewedKeyWordParameters.Contains(id))
            {
                violations.Add(where + ": the name says key, PEM, password or secret");
            }

            if (IsTextType(type) && SplitWords(name).Any(static w => w is "certificate" or "certificates" or "cert"))
            {
                violations.Add(where + ": takes certificate or key text");
            }

            if (IsByteCarrying(type))
            {
                byteParameters++;
                if (!s_reviewedByteParameterNames.Contains(name))
                {
                    violations.Add(where + ": a byte-carrying parameter that the key-handling review has not classified");
                }
            }
        }

        foreach (Type type in GetPublicTypes())
        {
            if (HasKeyWord(type.Name))
            {
                violations.Add(type.Name + ": the type name says key, PEM, password or secret");
            }

            foreach (MemberInfo member in GetPublicMembers(type))
            {
                if (member is not MethodBase { IsSpecialName: true } && HasKeyWord(member.Name))
                {
                    violations.Add($"{type.Name}.{member.Name}: the member name says key, PEM, password or secret");
                }

                if (GetExposedType(member) is { } exposed && (IsKeyObjectType(exposed) || IsCertificateType(exposed)))
                {
                    violations.Add($"{type.Name}.{member.Name}: exposes a key or certificate object");
                }
            }
        }

        // The walk saw the API: the CBOR, JUMBF, manifest, binding and signing members take bytes.
        Assert.IsGreaterThanOrEqualTo(20, byteParameters);
        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void LibraryCode_Signing_GoesOnlyThroughIProvenanceSigner()
    {
        // The library's only signer is the X.509 adapter; a hardware module or a vault is the caller's own implementation.
        Type[] implementations = [.. s_library.GetTypes().Where(static t => t != typeof(IProvenanceSigner) && typeof(IProvenanceSigner).IsAssignableFrom(t))];
        CollectionAssert.AreEqual(new[] { typeof(X509ProvenanceSigner) }, implementations);
        Assert.IsTrue(typeof(X509ProvenanceSigner).IsSealed);

        // Certificates, which can carry a private key, enter only through the adapter's constructor; byte callbacks only as the
        // finished-signature ClaimSigner of ManifestStoreWriter (which CoseSign1.CreateClaimSigner builds from an IProvenanceSigner).
        List<string> violations = [];
        foreach ((string where, _, ParameterInfo parameter) in GetPublicParameters())
        {
            Type type = parameter.ParameterType;
            bool inSignerConstructor = parameter.Member is ConstructorInfo && parameter.Member.DeclaringType == typeof(X509ProvenanceSigner);
            if (IsCertificateType(type) && !inSignerConstructor)
            {
                violations.Add(where + ": takes a certificate outside the X509ProvenanceSigner constructor");
            }

            bool claimSignerOfWriter = type == typeof(ClaimSigner)
                && parameter.Member is ConstructorInfo
                && parameter.Member.DeclaringType == typeof(ManifestStoreWriter);
            if (IsByteCallback(type) && !claimSignerOfWriter)
            {
                violations.Add(where + ": a byte callback that is not IProvenanceSigner");
            }
        }

        // Inside the library only CoseSign1 calls IProvenanceSigner.Sign, and only the adapter touches a private key.
        int signCalls = 0;
        int keyUses = 0;
        foreach (CallSite call in GetLibraryCalls())
        {
            if (call.Callee.DeclaringType == typeof(IProvenanceSigner) && call.Callee.Name == nameof(IProvenanceSigner.Sign))
            {
                signCalls++;
                if (call.Owner != typeof(CoseSign1))
                {
                    violations.Add($"{call.Describe()}: signs outside CoseSign1");
                }
            }

            if (IsPrivateKeyAccess(call.Callee) || IsPrivateKeyOperation(call.Callee))
            {
                keyUses++;
                if (call.Owner != typeof(X509ProvenanceSigner))
                {
                    violations.Add($"{call.Describe()}: uses a private key outside X509ProvenanceSigner");
                }
            }
        }

        Assert.IsGreaterThanOrEqualTo(1, signCalls);

        // GetECDsaPrivateKey and GetRSAPrivateKey in the constructor and in Sign, and the two SignData calls.
        Assert.IsGreaterThanOrEqualTo(6, keyUses);
        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void LibraryCode_PrivateKeys_AreNeverGeneratedImportedExportedOrKept()
    {
        List<string> violations = [];
        int calls = 0;
        foreach (CallSite call in GetLibraryCalls())
        {
            calls++;
            if (GetForbiddenKeyOperation(call) is { } reason)
            {
                violations.Add($"{call.Describe()}: {reason}");
            }
        }

        foreach (Type type in s_library.GetTypes())
        {
            foreach (FieldInfo field in type.GetFields(AllDeclared))
            {
                if (IsKeyObjectType(field.FieldType))
                {
                    violations.Add($"{type.FullName}.{field.Name}: keeps a key object");
                }

                if (IsCertificateType(field.FieldType) && GetOwner(type) != typeof(X509ProvenanceSigner))
                {
                    violations.Add($"{type.FullName}.{field.Name}: keeps a certificate, which can carry a private key");
                }
            }
        }

        // The scanner decoded the method bodies of the library.
        Assert.IsGreaterThan(200, calls);
        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void LibraryCode_Logging_UsesNoConsoleTraceOrAdHocEventSource()
    {
        // Telemetry goes through PowerSharpTelemetry and diagnostics through a reporter, both of which the signing-run test
        // listens to; writes to the console, to trace listeners or to an event source of the library's own would bypass them.
        string[] violations =
        [
            .. GetLibraryCalls()
                .Select(static call => GetAdHocLogging(call.Callee) is { } reason ? $"{call.Describe()}: {reason}" : null)
                .OfType<string>(),
        ];

        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    [DataRow("ES256")]
    [DataRow("PS256")]
    public void SigningRun_EveryCapturedChannel_HoldsNoPrivateKeyMaterial(string family)
    {
        using AsymmetricAlgorithm key = CreateKey(family);
        var secret = KeyMaterial.From(key);
        using X509Certificate2 certificate = CreateCertificate(key);
        using X509Certificate2 publicOnly = X509CertificateLoader.LoadCertificate(certificate.RawData);
        List<byte[]> outputs = [];
        List<string> errors = [];
        IReadOnlyList<string> leaks;
        int captured;
        RecordingSigner recording;
        RecordingTimestampClient timestamps = new();

        using (var capture = new DiagnosticsCapture())
        {
            // The successful paths: a bare signature, a detached COSE_Sign1, a signed manifest store with a time-stamp, and a
            // hard-bound store written in two passes.
            var signer = new X509ProvenanceSigner(certificate);
            recording = new RecordingSigner(signer);
            outputs.Add(signer.Sign("data to sign"u8));
            outputs.Add(CoseSign1.SignDetached(recording, "payload"u8));

            ClaimSigner claimSigner = CoseSign1.CreateClaimSigner(recording, timestamps);
            var writer = new ManifestStoreWriter(new FixedTimeProvider(), claimSigner);
            ProvenanceManifest manifest = CreateManifest();
            byte[] store = writer.Write(manifest);
            outputs.Add(store);

            const int Offset = 16;
            const int Reserved = 16384;
            var binding = new DataHashBinding(
                manifest,
                recording,
                Offset,
                Reserved,
                new DataHashBindingOptions { TimeProvider = new FixedTimeProvider(), TimestampClient = timestamps });
            byte[] asset = new byte[Offset + Reserved + 32];
            byte[] placeholder = binding.CreatePlaceholder();
            placeholder.CopyTo(asset, Offset);
            byte[] bound = binding.Complete(asset);
            bound.CopyTo(asset, Offset);
            outputs.Add(placeholder);
            outputs.Add(asset);

            // The failure paths: unusable certificates, and a signer, claim signer or time-stamp client that misbehaves. A signer
            // that returns its own key instead of a signature is rejected without the key being echoed (an RSA-PSS signature
            // has no fixed length, so the PS row returns nothing instead).
            byte[] wrongSignature = family == "ES256" ? secret.Pkcs8 : [];
            ProvenanceSigningAlgorithm wrongAlgorithm = family == "ES256" ? ProvenanceSigningAlgorithm.ES384 : ProvenanceSigningAlgorithm.ES256;
            errors.Add(Describe(Assert.Throws<Exception>(() => new X509ProvenanceSigner(publicOnly))));
            errors.Add(Describe(Assert.Throws<Exception>(() => new X509ProvenanceSigner(certificate, algorithm: wrongAlgorithm))));
            errors.Add(Describe(Assert.Throws<Exception>(() => CoseSign1.SignDetached(new ReturningSigner(signer, wrongSignature), "payload"u8))));
            errors.Add(Describe(Assert.Throws<Exception>(() => new ManifestStoreWriter(new FixedTimeProvider(), _ => secret.Pkcs8).Write(manifest))));
            errors.Add(Describe(Assert.Throws<Exception>(() => CoseSign1.CreateClaimSigner(signer, new JunkTimestampClient())("claim"u8))));
            errors.Add(Describe(Assert.Throws<Exception>(() => new DataHashBinding(manifest, signer, 0, 64).CreatePlaceholder())));

            foreach (string error in errors)
            {
                capture.RecordText("exception", error);
            }

            // The text forms of every object of the run.
            object[] objects = [signer, recording, writer, claimSigner, manifest, binding, binding.Exclusion, timestamps.Requests[0], JumbfReader.ReadSingle(store)];
            foreach (object item in objects)
            {
                capture.RecordText("ToString", item.ToString());
            }

            foreach (byte[] output in outputs)
            {
                capture.RecordBytes("output", output);
            }

            // What the library hands to caller code: the Sig_structure to the signer, a digest to the time-stamp client.
            foreach (byte[] signed in recording.Signed)
            {
                capture.RecordBytes("data passed to the signer", signed);
            }

            foreach (TimestampRequest request in timestamps.Requests)
            {
                capture.RecordBytes("data passed to the time-stamp client", request.MessageImprint.Span);
                capture.RecordText("data passed to the time-stamp client", request.HashAlgorithmOid);
            }

            leaks = capture.FindLeaks(secret);
            captured = capture.Count;
        }

        // The run happened: the signer and the time-stamp client were called and the public certificate is in the signature.
        Assert.IsNotEmpty(recording.Signed);
        Assert.IsNotEmpty(timestamps.Requests);
        Assert.IsGreaterThanOrEqualTo(0, outputs[1].AsSpan().IndexOf(certificate.RawData));
        Assert.HasCount(6, errors);
        Assert.IsGreaterThan(outputs.Count + errors.Count, captured);
        Assert.AreEqual(string.Empty, string.Join(", ", leaks), "channels that carried private key material");
    }

    [TestMethod]
    public void DiagnosticsCapture_KeyMaterialOnEveryChannel_IsFound()
    {
        // The signing-run test is only worth something if the capture sees what reaches each channel and recognizes the key in
        // each of the forms it can take.
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var secret = KeyMaterial.From(key);
        byte[] d = secret.Components[0];
        IReadOnlyList<string> leaks;
        using (var capture = new DiagnosticsCapture())
        {
            using (var source = new ActivitySource(ProbeName))
            using (Activity? activity = source.StartActivity("probe"))
            {
                Assert.IsNotNull(activity);
                activity.SetTag("value", Convert.ToHexString(d));
            }

            using (var meter = new Meter(ProbeName))
            {
                meter.CreateCounter<long>("probe").Add(1, new KeyValuePair<string, object?>("value", Convert.ToBase64String(d, 1, 30)));
            }

            ProbeEventSource.Log.Text(Convert.ToHexStringLower(d));
            ProbeEventSource.Log.Bytes(secret.Pkcs8);
            using (var listener = new DiagnosticListener(ProbeName))
            {
                Assert.IsTrue(listener.IsEnabled("probe"));
                listener.Write("probe", BitConverter.ToString(d));
            }

            Trace.WriteLine(PemEncoding.WriteString("PRIVATE KEY", secret.Pkcs8));
            capture.RecordText("exception", new InvalidOperationException(Convert.ToBase64String(d, 2, 30)).ToString());
            capture.RecordBytes("output", [1, 2, .. Enumerable.Reverse(d), 3]);
            capture.RecordText("clean", "The certificate has no private key that this process can use.");
            capture.RecordBytes("clean", key.ExportSubjectPublicKeyInfo());
            leaks = capture.FindLeaks(secret);
        }

        string[] expected =
        [
            "Activity " + ProbeName,
            "DiagnosticListener " + ProbeName,
            "EventSource " + ProbeEventSourceName,
            "Meter " + ProbeName,
            "Trace",
            "exception",
            "output",
        ];
        CollectionAssert.IsSubsetOf(expected, leaks.ToArray(), string.Join(", ", leaks));
        CollectionAssert.DoesNotContain(leaks.ToArray(), "clean");
    }

    [TestMethod]
    public void ReviewChecks_KnownViolations_AreRecognized()
    {
        // Names.
        Assert.AreEqual("private key", string.Join(" ", SplitWords("privateKey")));
        Assert.AreEqual("pkcs8 key bytes", string.Join(" ", SplitWords("PKCS8KeyBytes")));
        Assert.AreEqual("utf8 json", string.Join(" ", SplitWords("utf8Json")));
        foreach (string name in new[] { "privateKey", "pemText", "Password", "clientSecret", "pfxPath", "keys", "Pkcs8", "smartCardPin" })
        {
            Assert.IsTrue(HasKeyWord(name), name);
        }

        foreach (string name in new[] { "privateBox", "keyword", "monkey", "signer", "certificate", "data", "TryGetValue" })
        {
            Assert.IsFalse(HasKeyWord(name), name);
        }

        // Types.
        foreach (Type type in new[] { typeof(ECDsa), typeof(RSA), typeof(Aes), typeof(ECParameters?), typeof(RSAParameters), typeof(CngKey), typeof(SecureString), typeof(IEnumerable<RSA>), typeof(ECParameters).MakeByRefType(), typeof(SafeNCryptKeyHandle) })
        {
            Assert.IsTrue(IsKeyObjectType(type), type.Name);
        }

        foreach (Type type in new[] { typeof(X509Certificate2), typeof(IProvenanceSigner), typeof(ReadOnlySpan<byte>), typeof(string), typeof(HashAlgorithmName) })
        {
            Assert.IsFalse(IsKeyObjectType(type), type.Name);
        }

        Assert.IsTrue(IsCertificateType(typeof(X509Certificate2)));
        Assert.IsTrue(IsCertificateType(typeof(IEnumerable<X509Certificate2>)));
        Assert.IsTrue(IsCertificateType(typeof(X509Certificate2Collection)));
        Assert.IsFalse(IsCertificateType(typeof(IReadOnlyList<ReadOnlyMemory<byte>>)));
        foreach (Type type in new[] { typeof(byte[]), typeof(ReadOnlySpan<byte>), typeof(ReadOnlyMemory<byte>), typeof(Stream), typeof(IReadOnlyList<ReadOnlyMemory<byte>>), typeof(byte[]).MakeByRefType() })
        {
            Assert.IsTrue(IsByteCarrying(type), type.Name);
        }

        Assert.IsFalse(IsByteCarrying(typeof(int)));
        Assert.IsFalse(IsByteCarrying(typeof(string)));
        Assert.IsTrue(IsByteCallback(typeof(ClaimSigner)));
        Assert.IsTrue(IsByteCallback(typeof(Func<byte[], byte[]>)));
        Assert.IsFalse(IsByteCallback(typeof(Func<int, string>)));
        Assert.IsFalse(IsByteCallback(typeof(IProvenanceSigner)));

        // Method bodies: the probe performs each kind of operation the library must not perform.
        MethodInfo probe = typeof(KeyHandlingTests).GetMethod(nameof(ForbiddenKeyOperationsProbe), AllDeclared)!;
        IReadOnlyList<CallSite> calls = Il.GetCalls(probe);
        string[] forbidden = [.. calls.Where(static c => GetForbiddenKeyOperation(c) is not null).Select(static c => c.Callee.Name)];
        CollectionAssert.AreEquivalent(s_expectedProbeOperations, forbidden, string.Join(", ", forbidden));
        Assert.AreEqual(1, calls.Count(static c => IsPrivateKeyAccess(c.Callee)));
        Assert.AreEqual(1, calls.Count(static c => IsPrivateKeyOperation(c.Callee)));
        Assert.AreEqual(2, calls.Count(static c => GetAdHocLogging(c.Callee) is not null));
        Assert.IsTrue(calls.All(static c => c.Owner == typeof(KeyHandlingTests)));
    }

    /// <summary>Calls each forbidden kind of key operation once; it is never run, only scanned by <see cref="ReviewChecks_KnownViolations_AreRecognized"/>.</summary>
    internal static void ForbiddenKeyOperationsProbe(X509Certificate2 certificate, string pem, bool flag)
    {
        using var generated = ECDsa.Create();
        _ = generated.ExportPkcs8PrivateKey();
        generated.ImportFromPem(pem);
        _ = generated.ExportParameters(true);
        _ = generated.ExportParameters(flag);
        _ = generated.ExportParameters(false);
        _ = generated.ExportSubjectPublicKeyInfo();
        _ = generated.SignData([1], HashAlgorithmName.SHA256);
        using X509Certificate2 copy = certificate.CopyWithPrivateKey(generated);
        _ = certificate.Export(X509ContentType.Pfx);
        using RSA? rsa = certificate.GetRSAPrivateKey();
        Console.WriteLine(pem);
        Trace.WriteLine(pem);
    }

    // ---- API walk ----

    private static IEnumerable<Type> GetPublicTypes()
    {
        return s_library.GetExportedTypes().Where(static t => !t.IsEnum).OrderBy(static t => t.FullName, StringComparer.Ordinal);
    }

    private static bool IsVisible(MethodBase method)
    {
        return method.IsPublic || method.IsFamily || method.IsFamilyOrAssembly;
    }

    private static IEnumerable<MemberInfo> GetPublicMembers(Type type)
    {
        if (typeof(Delegate).IsAssignableFrom(type))
        {
            // A delegate's surface is its Invoke signature.
            yield return type.GetMethod("Invoke")!;
            yield break;
        }

        foreach (MemberInfo member in type.GetMembers(AllDeclared))
        {
            bool visible = member switch
            {
                MethodBase method => IsVisible(method),
                PropertyInfo property => property.GetAccessors(nonPublic: true).Any(IsVisible),
                FieldInfo field => field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly,
                EventInfo e => e.AddMethod is { } add && IsVisible(add),
                _ => false,
            };
            if (visible)
            {
                yield return member;
            }
        }
    }

    private static IEnumerable<(string Where, string Id, ParameterInfo Parameter)> GetPublicParameters()
    {
        foreach (Type type in GetPublicTypes())
        {
            foreach (MethodBase method in GetPublicMembers(type).OfType<MethodBase>())
            {
                foreach (ParameterInfo parameter in method.GetParameters())
                {
                    yield return (
                        $"{type.Name}.{method.Name}({parameter.ParameterType.Name} {parameter.Name})",
                        $"{type.Name}.{method.Name}({parameter.Name})",
                        parameter);
                }
            }
        }
    }

    private static Type? GetExposedType(MemberInfo member)
    {
        return member switch
        {
            MethodInfo method => method.ReturnType,
            PropertyInfo property => property.PropertyType,
            FieldInfo field => field.FieldType,
            _ => null,
        };
    }

    private static IEnumerable<CallSite> GetLibraryCalls()
    {
        foreach (Type type in s_library.GetTypes())
        {
            IEnumerable<MethodBase> methods = type.GetMethods(AllDeclared).Cast<MethodBase>().Concat(type.GetConstructors(AllDeclared));
            foreach (MethodBase method in methods)
            {
                foreach (CallSite call in Il.GetCalls(method))
                {
                    yield return call;
                }
            }
        }
    }

    private static Type GetOwner(Type type)
    {
        // Lambdas, local functions and iterators live in nested compiler-generated types; they belong to the outermost type.
        while (type.DeclaringType is { } outer)
        {
            type = outer;
        }

        return type;
    }

    // ---- Classification ----

    internal static IReadOnlyList<string> SplitWords(string name)
    {
        // camelCase and PascalCase words; digits stay with the word before them (utf8, pkcs8); acronyms end before the next word.
        List<string> words = [];
        var current = new StringBuilder();
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (!char.IsAsciiLetterOrDigit(c))
            {
                Flush();
                continue;
            }

            if (current.Length > 0 && char.IsAsciiLetterUpper(c))
            {
                char previous = name[i - 1];
                bool nextIsLower = i + 1 < name.Length && char.IsAsciiLetterLower(name[i + 1]);
                if (char.IsAsciiLetterLower(previous) || char.IsAsciiDigit(previous) || (char.IsAsciiLetterUpper(previous) && nextIsLower))
                {
                    Flush();
                }
            }

            current.Append(char.ToLowerInvariant(c));
        }

        Flush();
        return words;

        void Flush()
        {
            if (current.Length > 0)
            {
                words.Add(current.ToString());
                current.Clear();
            }
        }
    }

    internal static bool HasKeyWord(string name)
    {
        return SplitWords(name).Any(s_keyWords.Contains);
    }

    /// <summary>Key objects, key parameters, key handles and password holders.</summary>
    internal static bool IsKeyObjectType(Type type)
    {
        return Matches(
            type,
            static t => typeof(AsymmetricAlgorithm).IsAssignableFrom(t)
                || typeof(SymmetricAlgorithm).IsAssignableFrom(t)
                || t == typeof(ECParameters) || t == typeof(RSAParameters) || t == typeof(DSAParameters)
                || t == typeof(CngKey) || typeof(SafeNCryptHandle).IsAssignableFrom(t)
                || t == typeof(SecureString) || t == typeof(PbeParameters));
    }

    /// <summary>Certificates and certificate collections: an <see cref="X509Certificate2"/> can carry a private key.</summary>
    internal static bool IsCertificateType(Type type)
    {
        return Matches(type, static t => typeof(X509Certificate).IsAssignableFrom(t) || typeof(X509CertificateCollection).IsAssignableFrom(t));
    }

    internal static bool IsByteCarrying(Type type)
    {
        return Matches(type, static t => t == typeof(byte) || t == typeof(sbyte) || typeof(Stream).IsAssignableFrom(t));
    }

    internal static bool IsByteCallback(Type type)
    {
        return Matches(
            type,
            static t => typeof(Delegate).IsAssignableFrom(t)
                && t.GetMethod("Invoke") is { } invoke
                && (IsByteCarrying(invoke.ReturnType) || invoke.GetParameters().Any(static p => IsByteCarrying(p.ParameterType))));
    }

    private static bool IsTextType(Type type)
    {
        return Matches(type, static t => t == typeof(string) || t == typeof(char));
    }

    private static bool Matches(Type type, Func<Type, bool> predicate)
    {
        if (type.HasElementType)
        {
            // Arrays, by-reference parameters and pointers.
            return Matches(type.GetElementType()!, predicate);
        }

        return predicate(type) || (type.IsGenericType && type.GetGenericArguments().Any(argument => Matches(argument, predicate)));
    }

    /// <summary>Getting a private key handle from a certificate (<c>GetECDsaPrivateKey</c>, <c>GetRSAPrivateKey</c> and the like).</summary>
    internal static bool IsPrivateKeyAccess(MethodBase callee)
    {
        return callee.DeclaringType is { Namespace: "System.Security.Cryptography.X509Certificates" } type
            && (type.Name.EndsWith("CertificateExtensions", StringComparison.Ordinal) || typeof(X509Certificate).IsAssignableFrom(type))
            && callee.Name.StartsWith("Get", StringComparison.Ordinal)
            && callee.Name.EndsWith("PrivateKey", StringComparison.Ordinal);
    }

    /// <summary>An operation with a private key: signing, decryption, key agreement.</summary>
    internal static bool IsPrivateKeyOperation(MethodBase callee)
    {
        string[] prefixes = ["Sign", "TrySign", "Decrypt", "TryDecrypt", "DeriveKey", "DeriveRawSecret", "DeriveSecret"];
        return callee.DeclaringType is { } type
            && typeof(AsymmetricAlgorithm).IsAssignableFrom(type)
            && prefixes.Any(prefix => callee.Name.StartsWith(prefix, StringComparison.Ordinal));
    }

    /// <summary>Generating, importing, exporting or combining keys, PEM, password-based keys and PKCS#12; null when the call is none of these.</summary>
    internal static string? GetForbiddenKeyOperation(CallSite call)
    {
        MethodBase callee = call.Callee;
        string name = callee.Name;
        Type? type = callee.DeclaringType;
        if (type is null)
        {
            return null;
        }

        if (typeof(AsymmetricAlgorithm).IsAssignableFrom(type))
        {
            if (callee is ConstructorInfo || name is "Create" or "GenerateKey" or "FromXmlString" or "ToXmlString" || name.StartsWith("Import", StringComparison.Ordinal))
            {
                return "generates or imports a key";
            }

            if (name.StartsWith("Export", StringComparison.Ordinal) || name.StartsWith("TryExport", StringComparison.Ordinal))
            {
                bool publicOnly = name.Contains("Public", StringComparison.Ordinal)
                    || (name is "ExportParameters" or "ExportExplicitParameters" && call.Previous == OpCodes.Ldc_I4_0);
                return publicOnly ? null : "exports key material (or cannot be shown to export only the public key)";
            }

            return null;
        }

        if (type == typeof(CngKey) || typeof(SafeNCryptHandle).IsAssignableFrom(type))
        {
            return "opens, creates, imports or exports a CNG key";
        }

        if (type == typeof(PemEncoding) || type == typeof(Rfc2898DeriveBytes) || type == typeof(PbeParameters))
        {
            return "reads or writes PEM, or derives or protects a key with a password";
        }

        if (typeof(X509Certificate).IsAssignableFrom(type)
            && (callee is ConstructorInfo
                || name is "Export" or "ExportPkcs12" or "Import" or "CopyWithPrivateKey" or "get_PrivateKey" or "set_PrivateKey"
                || name.StartsWith("CreateFrom", StringComparison.Ordinal)))
        {
            return "loads or exports a certificate with its key, or attaches a key to it";
        }

        if (type == typeof(X509CertificateLoader) && name.StartsWith("LoadPkcs12", StringComparison.Ordinal))
        {
            return "loads a PKCS#12 file";
        }

        if (type.Namespace == "System.Security.Cryptography.X509Certificates"
            && type.Name.EndsWith("CertificateExtensions", StringComparison.Ordinal)
            && name == "CopyWithPrivateKey")
        {
            return "attaches a key to a certificate";
        }

        return null;
    }

    internal static string? GetAdHocLogging(MethodBase callee)
    {
        Type? type = callee.DeclaringType;
        if (type == typeof(Console))
        {
            return "uses the console";
        }

        if ((type == typeof(Trace) || type == typeof(Debug)) && callee.Name is not ("Assert" or "Fail"))
        {
            return "writes to trace listeners";
        }

        if (type == typeof(Debugger) && callee.Name == nameof(Debugger.Log))
        {
            return "writes to the debugger";
        }

        if (type is not null && typeof(EventSource).IsAssignableFrom(type) && callee.Name.StartsWith("Write", StringComparison.Ordinal))
        {
            return "writes to an event source of its own";
        }

        return null;
    }

    // ---- Signing-run fixtures ----

    private static AsymmetricAlgorithm CreateKey(string family)
    {
        return family switch
        {
            "ES256" => ECDsa.Create(ECCurve.NamedCurves.nistP256),
            "PS256" => RSA.Create(2048),
            _ => throw new ArgumentOutOfRangeException(nameof(family)),
        };
    }

    private static X509Certificate2 CreateCertificate(AsymmetricAlgorithm key)
    {
        CertificateRequest request = key switch
        {
            ECDsa ecdsa => new CertificateRequest("CN=PowerSharp key handling test", ecdsa, HashAlgorithmName.SHA256),
            RSA rsa => new CertificateRequest("CN=PowerSharp key handling test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1),
            _ => throw new ArgumentOutOfRangeException(nameof(key)),
        };
        DateTimeOffset now = DateTimeOffset.UtcNow;
        return request.CreateSelfSigned(now.AddDays(-1), now.AddDays(30));
    }

    private static ProvenanceManifest CreateManifest()
    {
        DateTimeOffset when = new(2026, 12, 11, 9, 30, 15, TimeSpan.Zero);
        return new ProvenanceManifest(
            SHA256.HashData([7]),
            [new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.TrainedAlgorithmicMedia, when)])],
            "deck.pdf",
            new ClaimGeneratorInfo("PowerSharp", "1.0.0"));
    }

    private static string Describe(Exception exception)
    {
        StringBuilder text = new(exception.ToString());
        foreach (DictionaryEntry entry in exception.Data)
        {
            text.Append('\n').Append(entry.Key).Append('=').Append(entry.Value);
        }

        return text.ToString();
    }

    /// <summary>A call, <c>newobj</c> or <c>ldftn</c> in a method body, with the instruction before it.</summary>
    internal sealed record CallSite(MethodBase Caller, MethodBase Callee, OpCode OpCode, OpCode Previous)
    {
        public Type Owner => GetOwner(Caller.DeclaringType!);

        public string Describe()
        {
            return $"{Caller.DeclaringType!.FullName}.{Caller.Name} calls {Callee.DeclaringType?.FullName}.{Callee.Name}";
        }
    }

    /// <summary>A minimal CIL reader: it walks the instructions of a method body and resolves the method operands.</summary>
    internal static class Il
    {
        private static readonly Dictionary<short, OpCode> s_opCodes = typeof(OpCodes)
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Select(static field => (OpCode)field.GetValue(null)!)
            .GroupBy(static opCode => opCode.Value)
            .ToDictionary(static group => group.Key, static group => group.First());

        public static IReadOnlyList<CallSite> GetCalls(MethodBase method)
        {
            byte[]? il = method.GetMethodBody()?.GetILAsByteArray();
            if (il is null)
            {
                return [];
            }

            Type[]? typeArguments = method.DeclaringType is { IsGenericType: true } declaring ? declaring.GetGenericArguments() : null;
            Type[]? methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;
            List<CallSite> calls = [];
            OpCode previous = OpCodes.Nop;
            int offset = 0;
            while (offset < il.Length)
            {
                short value = il[offset++];
                if (value == 0xFE)
                {
                    value = unchecked((short)(0xFE00 | il[offset++]));
                }

                OpCode opCode = s_opCodes[value];
                if (opCode.OperandType == OperandType.InlineMethod)
                {
                    int token = BinaryPrimitives.ReadInt32LittleEndian(il.AsSpan(offset));
                    MethodBase callee = method.Module.ResolveMethod(token, typeArguments, methodArguments)
                        ?? throw new InvalidOperationException($"Token {token} of {method.Name} does not resolve.");
                    calls.Add(new CallSite(method, callee, opCode, previous));
                }

                offset += GetOperandSize(opCode.OperandType, il, offset);
                previous = opCode;
            }

            return calls;
        }

        private static int GetOperandSize(OperandType type, byte[] il, int offset)
        {
            return type switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + (4 * BinaryPrimitives.ReadInt32LittleEndian(il.AsSpan(offset))),
                _ => 4,
            };
        }
    }

    /// <summary>The private components of a test key and the forms in which they would show up in text or bytes.</summary>
    private sealed class KeyMaterial
    {
        private readonly byte[][] _secrets;
        private readonly string[] _hexForms;
        private readonly string[] _exactForms;

        private KeyMaterial(byte[][] components, byte[] pkcs8)
        {
            Components = components;
            Pkcs8 = pkcs8;
            _secrets = [.. components, .. components.Select(static c => Enumerable.Reverse(c).ToArray()), pkcs8];
            List<string> hex = [];
            List<string> exact = ["PRIVATE KEY-----"];
            foreach (byte[] secret in components.Append(pkcs8))
            {
                hex.Add(Convert.ToHexString(secret));
                hex.Add(BitConverter.ToString(secret));

                // Base64 of the secret inside longer data starts at one of three alignments.
                for (int shift = 0; shift < 3; shift++)
                {
                    int length = (secret.Length - shift) / 3 * 3;
                    if (length >= 12)
                    {
                        exact.Add(Convert.ToBase64String(secret, shift, length));
                    }
                }
            }

            _hexForms = [.. hex];
            _exactForms = [.. exact];
        }

        /// <summary>Gets the private components: the ECDSA scalar, or the RSA exponent, primes and CRT values.</summary>
        public byte[][] Components { get; }

        /// <summary>Gets the PKCS#8 encoding of the private key.</summary>
        public byte[] Pkcs8 { get; }

        public static KeyMaterial From(AsymmetricAlgorithm key)
        {
            byte[][] components = key switch
            {
                ECDsa ecdsa => [ecdsa.ExportParameters(true).D!],
                RSA rsa => RsaComponents(rsa.ExportParameters(true)),
                _ => throw new ArgumentOutOfRangeException(nameof(key)),
            };
            return new KeyMaterial(components, key.ExportPkcs8PrivateKey());
        }

        public bool IsIn(string text)
        {
            return _hexForms.Any(form => text.Contains(form, StringComparison.OrdinalIgnoreCase))
                || _exactForms.Any(form => text.Contains(form, StringComparison.Ordinal));
        }

        public bool IsIn(byte[] bytes)
        {
            return _secrets.Any(secret => bytes.AsSpan().IndexOf(secret) >= 0);
        }

        private static byte[][] RsaComponents(RSAParameters parameters)
        {
            return [parameters.D!, parameters.P!, parameters.Q!, parameters.DP!, parameters.DQ!, parameters.InverseQ!];
        }
    }

    /// <summary>
    /// Listens to every channel a library can emit diagnostics on while it is alive: all activity sources, all meters, all event
    /// sources but the native runtime provider, all diagnostic listeners and the trace listeners; tests add exception and
    /// <c>ToString</c> text, outputs and the data handed to caller code.
    /// </summary>
    private sealed class DiagnosticsCapture : IDisposable
    {
        private readonly ConcurrentQueue<(string Channel, string Text)> _texts = new();
        private readonly ConcurrentQueue<(string Channel, byte[] Bytes)> _bytes = new();
        private readonly ConcurrentQueue<IDisposable> _subscriptions = new();
        private readonly ActivityListener _activityListener;
        private readonly MeterListener _meterListener;
        private readonly AllEventsListener _eventListener;
        private readonly IDisposable _allListenersSubscription;
        private readonly RecordingTraceListener _traceListener;

        public DiagnosticsCapture()
        {
            _activityListener = new ActivityListener
            {
                ShouldListenTo = static _ => true,
                Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
                SampleUsingParentId = static (ref ActivityCreationOptions<string> _) => ActivitySamplingResult.AllDataAndRecorded,
                ActivityStopped = RecordActivity,
            };
            ActivitySource.AddActivityListener(_activityListener);

            _meterListener = new MeterListener
            {
                InstrumentPublished = static (instrument, listener) => listener.EnableMeasurementEvents(instrument),
            };
            Listen<byte>();
            Listen<short>();
            Listen<int>();
            Listen<long>();
            Listen<float>();
            Listen<double>();
            Listen<decimal>();
            _meterListener.Start();

            _eventListener = new AllEventsListener(this);
            _allListenersSubscription = DiagnosticListener.AllListeners.Subscribe(new Observer<DiagnosticListener>(listener =>
            {
                string channel = "DiagnosticListener " + listener.Name;
                _subscriptions.Enqueue(listener.Subscribe(new Observer<KeyValuePair<string, object?>>(pair =>
                {
                    RecordText(channel, pair.Key);
                    RecordValue(channel, pair.Value);
                })));
            }));
            _traceListener = new RecordingTraceListener(this);
            Trace.Listeners.Add(_traceListener);
        }

        /// <summary>Gets the number of captured texts and byte blocks.</summary>
        public int Count => _texts.Count + _bytes.Count;

        public void RecordText(string channel, string? text)
        {
            if (!string.IsNullOrEmpty(text))
            {
                _texts.Enqueue((channel, text));
            }
        }

        public void RecordBytes(string channel, ReadOnlySpan<byte> bytes)
        {
            _bytes.Enqueue((channel, bytes.ToArray()));
        }

        public void RecordValue(string channel, object? value)
        {
            switch (value)
            {
                case null:
                    return;
                case string text:
                    RecordText(channel, text);
                    return;
                case byte[] bytes:
                    RecordBytes(channel, bytes);
                    return;
                case ReadOnlyMemory<byte> memory:
                    RecordBytes(channel, memory.Span);
                    return;
                case Memory<byte> memory:
                    RecordBytes(channel, memory.Span);
                    return;
                case IEnumerable<KeyValuePair<string, object?>> pairs:
                    foreach (KeyValuePair<string, object?> pair in pairs)
                    {
                        RecordText(channel, pair.Key);
                        RecordValue(channel, pair.Value);
                    }

                    return;
                case IEnumerable items:
                    foreach (object? item in items)
                    {
                        RecordValue(channel, item);
                    }

                    return;
                default:
                    RecordText(channel, Convert.ToString(value, CultureInfo.InvariantCulture));
                    return;
            }
        }

        /// <summary>Gets the channels on which any form of the key was captured.</summary>
        public IReadOnlyList<string> FindLeaks(KeyMaterial key)
        {
            _meterListener.RecordObservableInstruments();
            SortedSet<string> channels = new(StringComparer.Ordinal);
            foreach ((string channel, string text) in _texts)
            {
                if (key.IsIn(text))
                {
                    channels.Add(channel);
                }
            }

            foreach ((string channel, byte[] bytes) in _bytes)
            {
                if (key.IsIn(bytes))
                {
                    channels.Add(channel);
                }
            }

            return [.. channels];
        }

        public void Dispose()
        {
            Trace.Listeners.Remove(_traceListener);
            _traceListener.Dispose();
            _allListenersSubscription.Dispose();
            while (_subscriptions.TryDequeue(out IDisposable? subscription))
            {
                subscription.Dispose();
            }

            _eventListener.Dispose();
            _meterListener.Dispose();
            _activityListener.Dispose();
        }

        private void Listen<T>()
            where T : struct
        {
            _meterListener.SetMeasurementEventCallback<T>((instrument, measurement, tags, _) =>
            {
                string channel = "Meter " + instrument.Meter.Name;
                RecordText(channel, instrument.Name);
                RecordText(channel, instrument.Description);
                RecordText(channel, instrument.Unit);
                RecordValue(channel, measurement);
                foreach (KeyValuePair<string, object?> tag in tags)
                {
                    RecordText(channel, tag.Key);
                    RecordValue(channel, tag.Value);
                }
            });
        }

        private void RecordActivity(Activity activity)
        {
            string channel = "Activity " + activity.Source.Name;
            RecordText(channel, activity.OperationName);
            RecordText(channel, activity.DisplayName);
            RecordText(channel, activity.StatusDescription);
            RecordValue(channel, activity.TagObjects);
            foreach (ActivityEvent e in activity.Events)
            {
                RecordText(channel, e.Name);
                RecordValue(channel, e.Tags);
            }

            foreach (ActivityLink link in activity.Links)
            {
                RecordValue(channel, link.Tags);
            }

            foreach (KeyValuePair<string, string?> item in activity.Baggage)
            {
                RecordText(channel, item.Key);
                RecordText(channel, item.Value);
            }
        }

        /// <summary>Enables every event source at the verbose level with all keywords, except the native runtime provider.</summary>
        private sealed class AllEventsListener : EventListener
        {
            // Null while the base constructor runs: it reports the existing sources (and may deliver events) before this
            // constructor body has assigned the field.
            private readonly DiagnosticsCapture? _capture;

            public AllEventsListener(DiagnosticsCapture capture)
            {
                _capture = capture;
            }

            protected override void OnEventSourceCreated(EventSource eventSource)
            {
                if (eventSource.Name != "Microsoft-Windows-DotNETRuntime")
                {
                    EnableEvents(eventSource, EventLevel.Verbose, EventKeywords.All);
                }
            }

            protected override void OnEventWritten(EventWrittenEventArgs eventData)
            {
                DiagnosticsCapture? capture = _capture;
                if (capture is null)
                {
                    return;
                }

                string channel = "EventSource " + eventData.EventSource.Name;
                capture.RecordText(channel, eventData.EventName);
                capture.RecordText(channel, eventData.Message);
                capture.RecordValue(channel, eventData.Payload);
            }
        }

        private sealed class RecordingTraceListener(DiagnosticsCapture capture) : TraceListener
        {
            public override void Write(string? message)
            {
                capture.RecordText("Trace", message);
            }

            public override void WriteLine(string? message)
            {
                capture.RecordText("Trace", message);
            }
        }

        private sealed class Observer<T>(Action<T> onNext) : IObserver<T>
        {
            public void OnCompleted()
            {
            }

            public void OnError(Exception error)
            {
            }

            public void OnNext(T value)
            {
                onNext(value);
            }
        }
    }

    [EventSource(Name = ProbeEventSourceName)]
    private sealed class ProbeEventSource : EventSource
    {
        public static ProbeEventSource Log { get; } = new();

        [Event(1, Level = EventLevel.Informational)]
        public void Text(string value)
        {
            WriteEvent(1, value);
        }

        [Event(2, Level = EventLevel.Informational)]
        public void Bytes(byte[] value)
        {
            WriteEvent(2, value);
        }
    }

    /// <summary>Passes every call to a real signer and records the data the library asked it to sign.</summary>
    private sealed class RecordingSigner(IProvenanceSigner inner) : IProvenanceSigner
    {
        public List<byte[]> Signed { get; } = [];

        public ProvenanceSigningAlgorithm Algorithm => inner.Algorithm;

        public IReadOnlyList<ReadOnlyMemory<byte>> CertificateChain => inner.CertificateChain;

        public byte[] Sign(ReadOnlySpan<byte> data)
        {
            Signed.Add(data.ToArray());
            return inner.Sign(data);
        }
    }

    /// <summary>A misbehaving signer: it returns fixed bytes instead of a signature.</summary>
    private sealed class ReturningSigner(IProvenanceSigner inner, byte[] result) : IProvenanceSigner
    {
        public ProvenanceSigningAlgorithm Algorithm => inner.Algorithm;

        public IReadOnlyList<ReadOnlyMemory<byte>> CertificateChain => inner.CertificateChain;

        public byte[] Sign(ReadOnlySpan<byte> data)
        {
            return result;
        }
    }

    private sealed class RecordingTimestampClient : ITimestampClient
    {
        public List<TimestampRequest> Requests { get; } = [];

        public byte[] GetTimestampToken(TimestampRequest request)
        {
            Requests.Add(request);

            // The smallest DER SEQUENCE: the library checks only the outer tag.
            return [0x30, 0x00];
        }
    }

    private sealed class JunkTimestampClient : ITimestampClient
    {
        public byte[] GetTimestampToken(TimestampRequest request)
        {
            return [0x01, 0x02];
        }
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return new DateTimeOffset(2026, 12, 11, 9, 30, 15, TimeSpan.Zero);
        }
    }
}

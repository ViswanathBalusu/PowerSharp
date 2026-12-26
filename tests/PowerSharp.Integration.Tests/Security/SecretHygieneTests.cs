// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Integration.Tests.Security;

/// <summary>
/// Secret hygiene (T35.11.04, NFR-NFR-176): passwords, keys and tokens must not appear in exceptions, diagnostics, telemetry,
/// reports or <c>DeckView</c>. Every test plants marker secrets (<see cref="SecretMarker"/>) where a caller or the process holds
/// them, drives the real entry points, and scans every captured channel (<see cref="LeakCapture"/>) for each marker in its raw
/// form and in the encodings a leak takes (hex, Base64 at any alignment, percent-encoding, JSON escapes, UTF-16, and the tail of
/// the secret).
/// </summary>
/// <remarks>
/// <para>
/// The secret-carrying APIs arrive with chapter 32 (<c>SecretValue</c>, <c>LoadOptions.Password</c>, IR-SEC-002, IR-SEC-003,
/// milestone M5), and the import and MCP flows with their chapters. Until then the suite checks what exists: the entry points
/// <c>Load</c>, <c>LoadAsync</c>, <c>Inspect</c>, <c>Save</c> and <c>SaveAsync</c> for every format with secrets in the
/// environment of the process, the failure paths of host callbacks, the exception and diagnostics telemetry, and the public
/// API shape (no plain text secret members, no secret placeholders in diagnostic templates). Tests that need an API that does not
/// exist yet end as inconclusive with the requirement that delivers it; once a secret-bearing member appears on the options
/// records, the harness injects the markers into it by reflection and runs the same flows with no change to the test.
/// </para>
/// <para>
/// The control tests prove that every channel can see a leak, so that "no marker found" means something. The class is not
/// parallel because it installs process-wide listeners, redirects the console and sets environment variables.
/// </para>
/// </remarks>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Integration)]
[Requirement("NFR-NFR-176")]
public sealed class SecretHygieneTests
{
    private const BindingFlags AllDeclared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly SecretMarker[] s_markers =
    [
        new("password", "PSMARK-pässwörd-7Kq2xV9mLw"),
        new("token", "PSMARK-bearer-9fT2vLq8ZxR3"),
        new("api-key", "PSMARK-apikey-4eC39HqLyjWDarjtT1"),
        new("key-bytes", [.. Enumerable.Range(0, 32).Select(static i => (byte)(0xA5 ^ (i * 37)))]),
    ];

    // The names of members and parameters that carry a secret. Bare "key" and "token" are left out on purpose: map keys,
    // color tokens and timestamp tokens are not secrets.
    private static readonly string[] s_secretNameFragments =
    [
        "password", "passphrase", "passwd", "secret", "apikey", "credential", "privatekey", "bearer", "accesstoken", "authtoken",
        "refreshtoken", "sessiontoken", "signingkey", "encryptionkey", "decryptionkey", "symmetrickey",
    ];

    private static readonly string[] s_ambientVariableNames =
    [
        "POWERSHARP_PASSWORD", "POWERSHARP_TOKEN", "POWERSHARP_API_KEY", "PASSWORD", "OPENAI_API_KEY", "ANTHROPIC_API_KEY",
    ];

    // Public or protected members that may hold plain text although their name says secret: full member name to the reason.
    // An entry that no longer matches a member fails the test, so the list cannot rot.
    private static readonly Dictionary<string, string> s_plainTextMemberAllowList = new(StringComparer.Ordinal)
    {
        ["PowerSharp.Export.Pdf.Requests.PdfEncryptionRequest.UserPasswordRef"] = "The name under which the host keeps the password (FR-PDF-483). A password in a request is refused, or taken out into a SecretValue before the request is read.",
        ["PowerSharp.Export.Pdf.Requests.PdfEncryptionRequest.OwnerPasswordRef"] = "The name under which the host keeps the password (FR-PDF-483), like UserPasswordRef.",
        ["PowerSharp.AgentInterface.Operations.Security.SetPasswordOperation.SecretRef"] = "The name under which the host keeps the password (FR-SEC-302). The host's ISecretProvider gives the SecretValue when the operation runs, and an unknown name is refused without repeating it.",
        ["PowerSharp.AgentInterface.Operations.Security.SetWriteProtectionOperation.SecretRef"] = "The name under which the host keeps the password (FR-SEC-302), like SetPasswordOperation.SecretRef.",
        ["PowerSharp.Provenance.Agent.AddProvenanceOperation.Credential"] = "The handle under which the host registered a signer (FR-ENH-160). The library has no credential in text form, and an unknown handle is refused without repeating it.",
    };

    private static readonly DiagnosticCode s_controlCode = DiagnosticCode.Parse("PS0411");

    private static readonly Counter<long> s_controlCounter = PowerSharpTelemetry.Meter.CreateCounter<long>("powersharp.test.secret_control");

    private static readonly Lazy<Type[]> s_allTypes = new(LoadAllTypes);

    private delegate object SpanFactory(ReadOnlySpan<char> value);

    // ------------------------------------------------------------------ controls: the channels can see a leak

    [TestMethod]
    public void ControlLeaks_EveryCaptureChannel_DetectsAPlantedMarker()
    {
        SecretMarker marker = s_markers[0];
        string text = marker.Text!;
        (string Channel, Action<LeakCapture> Plant)[] plants =
        [
            ("exception.message", c => c.Exception("planted", new InvalidOperationException("failed for " + text))),
            ("exception.data", c => c.Exception("planted", WithData(new InvalidOperationException("failed"), text))),
            ("exception.inner", c => c.Exception("planted", new InvalidOperationException("outer", new ArgumentException(text)))),
            ("exception.aggregate", c => c.Exception("planted", new AggregateException(new InvalidOperationException("a"), new ArgumentException(text)))),
            ("diagnostic.message", c => RaiseDiagnostic(c, "value " + text, [])),
            ("diagnostic.argument", c => RaiseDiagnostic(c, "A value was repaired.", [new KeyValuePair<string, string>("value", text)])),
            ("telemetry.span.tag", _ => { using Activity? span = PowerSharpTelemetry.StartLoad(text); }),
            ("telemetry.span.event", c => RaiseDiagnostic(c, "value " + text, [])),
            ("telemetry.metric.tag", _ => s_controlCounter.Add(1, new KeyValuePair<string, object?>("secret", text))),
            ("console.out", _ => Console.Out.WriteLine(text)),
            ("console.error", _ => Console.Error.WriteLine(text)),
            ("trace", _ => Trace.WriteLine(text)),
            ("bytes.utf8", c => c.Bytes("planted", Encoding.UTF8.GetBytes("header " + text))),
            ("bytes.utf16", c => c.Bytes("planted", Encoding.Unicode.GetBytes("header " + text))),
            ("report.text", c => c.Text("planted", "report: " + text)),
        ];

        List<string> undetected = [];
        foreach ((string channel, Action<LeakCapture> plant) in plants)
        {
            using LeakCapture capture = new();
            plant(capture);
            if (capture.Scan([marker]).Count == 0)
            {
                undetected.Add(channel);
            }
        }

        Assert.IsEmpty(undetected, "These channels did not see a planted marker, so a clean scan of them proves nothing: " + string.Join(", ", undetected));
    }

    [TestMethod]
    public void ControlLeaks_EncodedForms_AreDetectedAtAnyAlignment()
    {
        List<string> undetected = [];
        foreach (SecretMarker marker in s_markers)
        {
            for (int before = 0; before < 6; before++)
            {
                for (int after = 0; after < 6; after++)
                {
                    foreach ((string label, byte[] payload) in EncodedPayloads(marker))
                    {
                        byte[] data = [.. Enumerable.Range(0, before).Select(static i => (byte)(0xC0 + i)), .. payload, .. Enumerable.Range(0, after).Select(static i => (byte)(0xD0 + i))];
                        foreach ((string form, string encoded) in new[]
                        {
                            ("base64", Convert.ToBase64String(data)),
                            ("base64url", Convert.ToBase64String(data).Replace('+', '-').Replace('/', '_').TrimEnd('=')),
                            ("hex", Convert.ToHexString(data)),
                            ("hex-lower", Convert.ToHexStringLower(data)),
                            ("hex-dashed", BitConverter.ToString(data)),
                        })
                        {
                            if (LeakScanner.Find([marker], "encoded", "token=" + encoded + ";").Count == 0)
                            {
                                undetected.Add($"{marker.Kind} {label} {form} before={before} after={after}");
                            }
                        }
                    }
                }
            }

            if (marker.Text is { } text)
            {
                (string Form, string Text)[] textForms =
                [
                    ("percent", "q=" + Uri.EscapeDataString(text)),
                    ("json", "{\"v\":\"" + JsonEncodedText.Encode(text).Value + "\"}"),
                    ("tail", "****" + text[^8..]),
                ];
                foreach ((string form, string carrier) in textForms)
                {
                    if (LeakScanner.Find([marker], "encoded", carrier).Count == 0)
                    {
                        undetected.Add($"{marker.Kind} {form}");
                    }
                }
            }
        }

        Assert.IsEmpty(undetected, "Encoded forms the scanner missed:" + Environment.NewLine + string.Join(Environment.NewLine, undetected));
    }

    // ------------------------------------------------------------------ the entry points

    [TestMethod]
    public void EntryPoints_AllFormatsAndFailurePaths_LeakNoSecretIntoAnyChannel()
    {
        using AmbientSecrets ambient = new(AmbientAssignments());
        using LeakCapture capture = new();
        using TestTempDirectory directory = new();

        int flows = RunEntryPointFlows(capture, new LoadOptions { Diagnostics = capture.Diagnostics }, new SaveOptions { Diagnostics = capture.Diagnostics }, new InspectOptions(), directory);
        capture.Files(directory.Path);

        // Load and Inspect by path, stream, memory and async, Save by path, stream and async, for every format, plus failure paths.
        Assert.IsGreaterThan(100, flows, "The flows did not run; the scan would pass without checking anything.");
        AssertNoLeaks(capture, s_markers, "A secret of the process environment reached an output channel of an entry point.");
    }

    [TestMethod]
    [Requirement("IR-SEC-003")]
    public void Options_SecretBearingMembers_WhenPresent_AreInjectedAndNeverReachAnyChannel()
    {
        using LeakCapture capture = new();
        using TestTempDirectory directory = new();
        List<string> uninjectable = [];
        int injected = 0;

        LoadOptions load = Inject(new LoadOptions { Diagnostics = capture.Diagnostics }, uninjectable, ref injected);
        SaveOptions save = Inject(new SaveOptions { Diagnostics = capture.Diagnostics }, uninjectable, ref injected);
        InspectOptions inspect = Inject(new InspectOptions(), uninjectable, ref injected);
        CreateOptions create = Inject(new CreateOptions(), uninjectable, ref injected);

        Assert.IsEmpty(uninjectable, "The harness cannot create a value for these secret-named options members; extend CreateSecretValue:" + Environment.NewLine + string.Join(Environment.NewLine, uninjectable));
        if (injected == 0)
        {
            Assert.Inconclusive("No options record has a secret-bearing member yet. LoadOptions.Password and PasswordProvider arrive with IR-SEC-003 (chapter 32, milestone M5); this test then injects the markers and scans every channel.");
        }

        capture.Options("options.create", create);
        RunEntryPointFlows(capture, load, save, inspect, directory);
        capture.Files(directory.Path);

        AssertNoLeaks(capture, s_markers, "A secret held by an options record reached an output channel.");
    }

    // ------------------------------------------------------------------ host callbacks and telemetry

    [TestMethod]
    public void HostCallbackFailures_AreReportedByTypeOnly_NeverByMessage()
    {
        using LeakCapture capture = new();
        List<Exception> hostFailures = [];
        foreach (SecretMarker marker in s_markers)
        {
            InvalidOperationException failure = new("The password provider failed for " + (marker.Text ?? Convert.ToHexString(marker.Bytes)), new IOException("inner " + marker.Kind + ":" + Convert.ToBase64String(marker.Bytes)));
            failure.Data["secret"] = marker.Text ?? Convert.ToHexString(marker.Bytes);
            hostFailures.Add(failure);
        }

        // A sink that throws what a host callback holding a secret would throw. The reporter disables it and goes on (FR-DIA-046).
        IDiagnosticsSink failing = DiagnosticsSinks.Callback(_ => throw hostFailures[0]);
        DiagnosticsOptions options = capture.Diagnostics with { Sink = DiagnosticsSinks.Composite(failing, capture.Sink) };

        using (Activity? span = PowerSharpTelemetry.StartLoad("host-callbacks"))
        {
            DiagnosticsReporter reporter = options.CreateReporter();
            for (int i = 0; i < 3; i++)
            {
                reporter.Report(NewDiagnostic("A document value was repaired (" + i.ToString(CultureInfo.InvariantCulture) + ")."));
            }

            capture.Summary(reporter.Complete());

            foreach (Exception failure in hostFailures)
            {
                DiagnosticsTelemetry.RecordException(span, failure);
                PowerSharpTelemetry.RecordFailure(span, failure);
            }
        }

        // The diagnostic that the failing sink saw is delivered without the failure; the host's own exception stays the host's.
        AssertNoLeaks(capture, s_markers, "A failure of a host callback was copied into a diagnostic or telemetry.");
        Assert.IsTrue(capture.TextContains("telemetry.activity", "powersharp.diagnostic"), "The span events of the reporter were not captured, so the telemetry channel was not exercised.");
    }

    [TestMethod]
    public void ExceptionTelemetry_ByDefault_RecordsTheTypeAndNeverTheMessage()
    {
        using LeakCapture capture = new();
        var code = DiagnosticCode.Parse("PS0411");

        // A reader that put the password into the message of its exception would be a bug; the telemetry of the operation must not
        // spread it (FR-DIA-072): it records the exception type and the code, and the message only when the host opts in.
        string secret = s_markers[0].Text!;
        Exception[] failures =
        [
            new InvalidPasswordException(code, "The password " + secret + " is not valid."),
            new EncryptedDocumentException(code, "No password was given for " + secret, innerException: new IOException(secret)),
            WithData(new InvalidOperationException(secret), secret),
        ];

        using (Activity? span = PowerSharpTelemetry.StartDecryption("pptx"))
        {
            foreach (Exception failure in failures)
            {
                DiagnosticsTelemetry.RecordException(span, failure, code);
                PowerSharpTelemetry.RecordFailure(span, failure);
            }
        }

        AssertNoLeaks(capture, s_markers, "The default exception telemetry carried the message of an exception.");
        Assert.IsTrue(capture.TextContains("telemetry.activity", "exception.type"), "The exception event was not captured, so the telemetry channel was not exercised.");
    }

    // ------------------------------------------------------------------ the shape of the public API

    [TestMethod]
    [Requirement("IR-SEC-002")]
    public void PublicApi_SecretNamedMembers_AreNeverPlainText()
    {
        List<string> violations = [];
        HashSet<string> matchedAllowListEntries = new(StringComparer.Ordinal);
        int types = 0;

        foreach (Type type in PublicTypes())
        {
            types++;
            foreach (PropertyInfo property in type.GetProperties(AllDeclared))
            {
                if (IsExposed(property.GetMethod ?? property.SetMethod) && IsSecretName(property.Name) && IsPlainTextCarrier(property.PropertyType))
                {
                    Flag(violations, matchedAllowListEntries, type, property.Name, property.PropertyType);
                }
            }

            foreach (FieldInfo field in type.GetFields(AllDeclared))
            {
                if ((field.IsPublic || field.IsFamily || field.IsFamilyOrAssembly) && IsSecretName(field.Name) && IsPlainTextCarrier(field.FieldType))
                {
                    Flag(violations, matchedAllowListEntries, type, field.Name, field.FieldType);
                }
            }

            foreach (MethodInfo method in type.GetMethods(AllDeclared))
            {
                if (!method.IsSpecialName && IsExposed(method) && IsSecretName(method.Name) && IsPlainTextCarrier(method.ReturnType))
                {
                    Flag(violations, matchedAllowListEntries, type, method.Name + "()", method.ReturnType);
                }
            }
        }

        foreach (string entry in s_plainTextMemberAllowList.Keys.Where(entry => !matchedAllowListEntries.Contains(entry)))
        {
            violations.Add($"The allow-list entry {entry} matches no member any more; remove it.");
        }

        Assert.IsGreaterThan(100, types, "Too few public types were found; check that the PowerSharp assemblies are next to the test assembly.");
        Assert.IsEmpty(violations, "Secrets must be held in SecretValue (IR-SEC-002), never in plain text members: a record would print them in ToString and a string cannot be cleared (NFR-NFR-176)." + Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void PublicApi_ExceptionConstructors_DoNotTakeSecrets()
    {
        List<string> violations = [];
        int exceptionTypes = 0;

        foreach (Type type in PublicTypes().Where(static t => typeof(Exception).IsAssignableFrom(t)))
        {
            exceptionTypes++;
            foreach (ConstructorInfo constructor in type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            {
                if (!(constructor.IsPublic || constructor.IsFamily || constructor.IsFamilyOrAssembly))
                {
                    continue;
                }

                foreach (ParameterInfo parameter in constructor.GetParameters())
                {
                    if (parameter.Name is { } name && IsSecretName(name))
                    {
                        violations.Add($"{type.FullName}..ctor parameter '{name}': an exception that takes a secret is tempted to put it into its message.");
                    }
                }
            }

            foreach (PropertyInfo property in type.GetProperties(AllDeclared))
            {
                if (IsExposed(property.GetMethod ?? property.SetMethod) && IsSecretName(property.Name) && !IsFlagOrCount(property.PropertyType))
                {
                    violations.Add($"{type.FullName}.{property.Name}: an exception must not carry a secret in any form.");
                }
            }
        }

        Assert.IsGreaterThan(5, exceptionTypes, "Too few exception types were found.");
        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void DiagnosticTemplates_PlaceholderNames_AreNotSecretNames()
    {
        List<string> violations = [];
        int templates = 0;

        foreach (Type type in s_allTypes.Value)
        {
            foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                if (field.FieldType != typeof(DiagnosticDescriptor) || field.GetValue(null) is not DiagnosticDescriptor descriptor)
                {
                    continue;
                }

                templates++;
                foreach (string placeholder in descriptor.MessageTemplate.PlaceholderNames)
                {
                    if (IsSecretName(placeholder))
                    {
                        violations.Add($"{descriptor.Code.Value} {descriptor.Name}: the message template has the placeholder {{{placeholder}}}; diagnostics never take a secret as an argument.");
                    }
                }
            }
        }

        Assert.IsGreaterThan(10, templates, "Too few diagnostic descriptors were found.");
        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    [Requirement("IR-SEC-002")]
    public void SecretValue_WhenPresent_DoesNotRevealItsContent()
    {
        Type? secret = PublicTypes().FirstOrDefault(static t => t.Name == "SecretValue");
        if (secret is null)
        {
            Assert.Inconclusive("SecretValue arrives with IR-SEC-002 (chapter 32, milestone M5). This test then checks its shape and that ToString and GetHashCode never reveal the content.");
        }

        Assert.IsTrue(secret.IsSealed, "SecretValue must be sealed.");
        Assert.IsTrue(typeof(IDisposable).IsAssignableFrom(secret), "SecretValue must be IDisposable so that its buffer can be zeroed (NFR-NFR-176).");
        Assert.IsNull(secret.GetMethod("<Clone>$", BindingFlags.Public | BindingFlags.Instance), "SecretValue must not be a record: the generated ToString and Equals print the members.");

        List<string> revealing = [];
        foreach (MethodInfo method in secret.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
        {
            if (method.Name is not "ToString" && IsPlainTextCarrier(method.ReturnType))
            {
                revealing.Add($"{secret.FullName}.{method.Name} returns {method.ReturnType.Name}");
            }
        }

        foreach (PropertyInfo property in secret.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
        {
            if (IsPlainTextCarrier(property.PropertyType))
            {
                revealing.Add($"{secret.FullName}.{property.Name} is {property.PropertyType.Name}");
            }
        }

        Assert.IsEmpty(revealing, "No public API may return a stored secret (IR-SEC-002):" + Environment.NewLine + string.Join(Environment.NewLine, revealing));

        MethodInfo? factory = secret.GetMethod("FromChars", BindingFlags.Public | BindingFlags.Static, [typeof(ReadOnlySpan<char>)]);
        if (factory is null)
        {
            Assert.Inconclusive("SecretValue has no FromChars(ReadOnlySpan<char>) (spec 32 section 3); extend this test to the factory it has.");
        }

        using LeakCapture capture = new();
        var create = (SpanFactory)Delegate.CreateDelegate(typeof(SpanFactory), factory);
        foreach (SecretMarker marker in s_markers.Where(static m => m.Text is not null))
        {
            object value = create(marker.Text.AsSpan());
            capture.Text("secret.tostring", value.ToString() ?? string.Empty);
            capture.Text("secret.interpolated", $"{value}");
            capture.Text("secret.format", string.Format(CultureInfo.InvariantCulture, "{0}", value));
            capture.Text("secret.hashcode", value.GetHashCode().ToString(CultureInfo.InvariantCulture));
            capture.Options("secret.options", new SecretHolder(value));
            ((IDisposable)value).Dispose();
            ((IDisposable)value).Dispose();
            capture.Text("secret.tostring.disposed", value.ToString() ?? string.Empty);
        }

        AssertNoLeaks(capture, [.. s_markers.Where(static m => m.Text is not null)], "SecretValue revealed its content.");
    }

    // ------------------------------------------------------------------ flows

    private static int RunEntryPointFlows(LeakCapture capture, LoadOptions load, SaveOptions save, InspectOptions inspect, TestTempDirectory directory)
    {
        int flows = 0;

        void Run(string channel, Action action)
        {
            flows++;
            try
            {
                action();
            }
            catch (Exception exception)
            {
                capture.Exception(channel, exception);
            }
        }

        capture.Options("options.load", load);
        capture.Options("options.save", save);
        capture.Options("options.inspect", inspect);
        using Activity? span = PowerSharpTelemetry.StartLoad("entry-points");
        using var created = Presentation.Create();

        foreach (DocumentFormat format in Enum.GetValues<DocumentFormat>())
        {
            if (format == DocumentFormat.Unknown)
            {
                continue;
            }

            string name = format.ToString();
            byte[] content = ContentFor(format);
            LoadOptions withFormat = load with { Format = format };
            string? extension = ExtensionOf(format);

            if (extension is not null)
            {
                string path = directory.WriteAllBytes("deck-" + name + extension, content);
                Run("load.path." + name, () =>
                {
                    using var loaded = Presentation.Load(path, load);
                    capture.Text("load.result", loaded.ToString() ?? string.Empty);
                });
                Run("inspect.path." + name, () => capture.Text("inspect.result", Presentation.Inspect(path, inspect).ToString() ?? string.Empty));
                Run("save.path." + name, () => created.Save(directory.GetPath("out-" + name + extension), save));
            }

            Run("load.stream." + name, () =>
            {
                using MemoryStream stream = new(content);
                using var loaded = Presentation.Load(stream, withFormat);
                capture.Text("load.result", loaded.ToString() ?? string.Empty);
            });
            Run("load.memory." + name, () =>
            {
                using var loaded = Presentation.Load(new ReadOnlyMemory<byte>(content), withFormat);
                capture.Text("load.result", loaded.ToString() ?? string.Empty);
            });
            Run("load.async." + name, () =>
            {
                using MemoryStream stream = new(content);
                using Presentation loaded = Presentation.LoadAsync(stream, withFormat).AsTask().GetAwaiter().GetResult();
                capture.Text("load.result", loaded.ToString() ?? string.Empty);
            });
            Run("inspect.stream." + name, () =>
            {
                using MemoryStream stream = new(content);
                capture.Text("inspect.result", Presentation.Inspect(stream, inspect).ToString() ?? string.Empty);
            });

            using MemoryStream saved = new();
            Run("save.stream." + name, () => created.Save(saved, format, save));
            capture.Bytes("save.output." + name, saved.ToArray());
            using MemoryStream savedAsync = new();
            Run("save.async." + name, () => created.SaveAsync(savedAsync, format, save).AsTask().GetAwaiter().GetResult());
            capture.Bytes("save.async.output." + name, savedAsync.ToArray());
        }

        Run("load.unknown-extension", () =>
        {
            using var loaded = Presentation.Load(directory.WriteAllBytes("deck.unknownext", ContentFor(DocumentFormat.Pptx)), load);
        });
        Run("load.empty-path", () =>
        {
            using var loaded = Presentation.Load(string.Empty, load);
        });
        Run("load.missing-file", () =>
        {
            using var loaded = Presentation.Load(directory.GetPath("missing.pptx"), load);
        });
        Run("load.null-stream", () =>
        {
            using var loaded = Presentation.Load((Stream)null!, load);
        });
        Run("load.stream-without-format", () =>
        {
            using MemoryStream stream = new(ContentFor(DocumentFormat.Pptx));
            using var loaded = Presentation.Load(stream, load);
        });
        Run("save.disposed", () =>
        {
            var disposed = Presentation.Create();
            disposed.Dispose();
            disposed.Save(directory.GetPath("disposed.pptx"), save);
        });
        Run("save.unknown-extension", () => created.Save(directory.GetPath("out.unknownext"), save));

        return flows;
    }

    private static byte[] ContentFor(DocumentFormat format)
    {
        return format is DocumentFormat.Pptx or DocumentFormat.Pptm or DocumentFormat.Ppsx or DocumentFormat.Ppsm or DocumentFormat.Potx or DocumentFormat.Potm
            ? MinimalPptx.Transitional()
            : [.. Enumerable.Range(0, 96).Select(static i => (byte)((i * 31) + 7))];
    }

    private static string? ExtensionOf(DocumentFormat format)
    {
        return format switch
        {
            DocumentFormat.Pptx => ".pptx",
            DocumentFormat.Pptm => ".pptm",
            DocumentFormat.Ppsx => ".ppsx",
            DocumentFormat.Ppsm => ".ppsm",
            DocumentFormat.Potx => ".potx",
            DocumentFormat.Potm => ".potm",
            DocumentFormat.PptxFlatXml => ".xml",
            DocumentFormat.Ppt => ".ppt",
            DocumentFormat.Pps => ".pps",
            DocumentFormat.Pot => ".pot",
            DocumentFormat.Odp => ".odp",
            DocumentFormat.Otp => ".otp",
            DocumentFormat.Fodp => ".fodp",
            _ => null,
        };
    }

    private static IEnumerable<(string Name, string Value)> AmbientAssignments()
    {
        for (int i = 0; i < s_ambientVariableNames.Length; i++)
        {
            SecretMarker marker = s_markers[i % 3];
            yield return (s_ambientVariableNames[i], marker.Text!);
        }
    }

    private static Diagnostic NewDiagnostic(string message)
    {
        return new Diagnostic
        {
            Code = s_controlCode,
            Severity = DiagnosticSeverity.Warning,
            Category = DiagnosticCategory.DataLoss,
            Message = message,
        };
    }

    private static void RaiseDiagnostic(LeakCapture capture, string message, ImmutableArray<KeyValuePair<string, string>> arguments)
    {
        DiagnosticsReporter reporter = capture.Diagnostics.CreateReporter();
        using (Activity? span = PowerSharpTelemetry.StartLoad("control"))
        {
            reporter.Report(NewDiagnostic(message) with { Arguments = arguments });
        }

        capture.Summary(reporter.Complete());
    }

    private static Exception WithData(Exception exception, string value)
    {
        exception.Data["secret"] = value;
        return exception;
    }

    private static IEnumerable<(string Label, byte[] Payload)> EncodedPayloads(SecretMarker marker)
    {
        yield return ("bytes", marker.Bytes);
        if (marker.Text is { } text)
        {
            yield return ("utf16le", Encoding.Unicode.GetBytes(text));
        }
    }

    private static void AssertNoLeaks(LeakCapture capture, IReadOnlyList<SecretMarker> markers, string what)
    {
        IReadOnlyList<string> leaks = capture.Scan(markers);
        Assert.IsEmpty(leaks, what + Environment.NewLine + string.Join(Environment.NewLine, leaks));
    }

    // ------------------------------------------------------------------ reflection helpers

    private static Type[] LoadAllTypes()
    {
        List<Type> types = [];
        foreach (string file in Directory.EnumerateFiles(AppContext.BaseDirectory, "PowerSharp*.dll").Order(StringComparer.Ordinal))
        {
            string assemblyName = Path.GetFileNameWithoutExtension(file);
            if (assemblyName.EndsWith(".Tests", StringComparison.Ordinal) || assemblyName == "PowerSharp.TestUtilities")
            {
                continue;
            }

            var assembly = Assembly.Load(assemblyName);
            try
            {
                types.AddRange(assembly.GetTypes());
            }
            catch (ReflectionTypeLoadException exception)
            {
                types.AddRange(exception.Types.OfType<Type>());
            }
        }

        return [.. types];
    }

    private static IEnumerable<Type> PublicTypes()
    {
        return s_allTypes.Value.Where(static t => t.IsVisible && !t.IsGenericTypeDefinition);
    }

    private static bool IsExposed(MethodBase? accessor)
    {
        return accessor is not null && (accessor.IsPublic || accessor.IsFamily || accessor.IsFamilyOrAssembly);
    }

    private static bool IsSecretName(string name)
    {
        foreach (string fragment in s_secretNameFragments)
        {
            if (name.Contains(fragment, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsPlainTextCarrier(Type type)
    {
        Type effective = Nullable.GetUnderlyingType(type) ?? type;
        return effective == typeof(string)
            || effective == typeof(char[])
            || effective == typeof(byte[])
            || effective == typeof(ReadOnlyMemory<char>)
            || effective == typeof(ReadOnlyMemory<byte>)
            || effective == typeof(Memory<char>)
            || effective == typeof(Memory<byte>)
            || effective == typeof(ImmutableArray<char>)
            || effective == typeof(ImmutableArray<byte>)
            || effective.FullName == "System.Security.SecureString";
    }

    private static bool IsFlagOrCount(Type type)
    {
        Type effective = Nullable.GetUnderlyingType(type) ?? type;
        return effective == typeof(bool) || effective.IsEnum || (effective.IsPrimitive && effective != typeof(char));
    }

    private static void Flag(List<string> violations, HashSet<string> matched, Type type, string member, Type memberType)
    {
        string full = type.FullName + "." + member;
        if (s_plainTextMemberAllowList.ContainsKey(full))
        {
            matched.Add(full);
            return;
        }

        violations.Add($"{full} : {memberType.Name}");
    }

    // ------------------------------------------------------------------ injection of secrets into options records

    private static T Inject<T>(T options, List<string> uninjectable, ref int injected)
        where T : OptionsBase
    {
        MethodInfo memberwiseClone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var clone = (T)memberwiseClone.Invoke(options, null)!;
        foreach (PropertyInfo property in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!IsSecretName(property.Name) || IsFlagOrCount(property.PropertyType) || property.SetMethod is null)
            {
                continue;
            }

            object? value = CreateSecretValue(property.PropertyType, MarkerForName(property.Name));
            if (value is null)
            {
                uninjectable.Add($"{typeof(T).FullName}.{property.Name} : {property.PropertyType.FullName}");
                continue;
            }

            property.SetValue(clone, value);
            injected++;
        }

        return clone;
    }

    private static SecretMarker MarkerForName(string name)
    {
        if (name.Contains("token", StringComparison.OrdinalIgnoreCase) || name.Contains("bearer", StringComparison.OrdinalIgnoreCase))
        {
            return s_markers[1];
        }

        if (name.Contains("apikey", StringComparison.OrdinalIgnoreCase))
        {
            return s_markers[2];
        }

        return name.Contains("key", StringComparison.OrdinalIgnoreCase) ? s_markers[3] : s_markers[0];
    }

    private static object? CreateSecretValue(Type type, SecretMarker marker)
    {
        Type effective = Nullable.GetUnderlyingType(type) ?? type;
        if (effective == typeof(string))
        {
            return marker.Text ?? Convert.ToHexString(marker.Bytes);
        }

        if (effective == typeof(char[]))
        {
            return (marker.Text ?? Convert.ToHexString(marker.Bytes)).ToCharArray();
        }

        if (effective == typeof(byte[]))
        {
            return marker.Bytes.ToArray();
        }

        MethodInfo? factory = effective.GetMethod("FromChars", BindingFlags.Public | BindingFlags.Static, [typeof(ReadOnlySpan<char>)]);
        if (factory is not null && effective.IsAssignableFrom(factory.ReturnType))
        {
            var create = (SpanFactory)Delegate.CreateDelegate(typeof(SpanFactory), factory);
            return create((marker.Text ?? Convert.ToHexString(marker.Bytes)).AsSpan());
        }

        // A provider callback (such as PasswordProvider) answers every request with a fresh secret, because the caller may dispose it.
        if (effective.IsGenericType && effective.GetGenericTypeDefinition() == typeof(Func<,>))
        {
            Type[] arguments = effective.GetGenericArguments();
            object? probe = CreateSecretValue(arguments[1], marker);
            if (probe is null)
            {
                return null;
            }

            (probe as IDisposable)?.Dispose();

            MethodInfo make = typeof(SecretHygieneTests).GetMethod(nameof(MakeProvider), BindingFlags.NonPublic | BindingFlags.Static)!;
            return make.MakeGenericMethod(arguments).Invoke(null, [marker]);
        }

        return null;
    }

    private static Func<TArgument, TResult> MakeProvider<TArgument, TResult>(SecretMarker marker)
    {
        return _ => (TResult)CreateSecretValue(typeof(TResult), marker)!;
    }

    // ------------------------------------------------------------------ support types

    private sealed record SecretHolder(object Value);

    /// <summary>A secret that the tests plant: a text, or key bytes.</summary>
    private sealed class SecretMarker
    {
        public SecretMarker(string kind, string text)
        {
            Kind = kind;
            Text = text;
            Bytes = Encoding.UTF8.GetBytes(text);
        }

        public SecretMarker(string kind, byte[] bytes)
        {
            Kind = kind;
            Bytes = bytes;
        }

        public string Kind { get; }

        public string? Text { get; }

        public byte[] Bytes { get; }

        /// <summary>The forms of the secret to look for in text: raw, percent-encoded, JSON-escaped, its tail, hex and Base64 of its bytes.</summary>
        public List<(string Form, string Needle)> TextNeedles()
        {
            List<(string Form, string Needle)> needles = [];
            if (Text is { } text)
            {
                needles.Add(("raw", text));
                needles.Add(("tail", text[^8..]));
                string percent = Uri.EscapeDataString(text);
                if (!string.Equals(percent, text, StringComparison.Ordinal))
                {
                    needles.Add(("percent-encoded", percent));
                }

                string json = JsonEncodedText.Encode(text).Value;
                if (!string.Equals(json, text, StringComparison.Ordinal))
                {
                    needles.Add(("json-escaped", json));
                }

                AddBinaryForms(needles, Encoding.Unicode.GetBytes(text), "utf16le");
            }

            AddBinaryForms(needles, Bytes, Text is null ? "bytes" : "utf8");
            return needles;
        }

        /// <summary>The forms of the secret to look for in binary output: its bytes, and for a text its UTF-16 bytes.</summary>
        public List<(string Form, byte[] Needle)> ByteNeedles()
        {
            List<(string Form, byte[] Needle)> needles = [("bytes", Bytes)];
            if (Text is { } text)
            {
                needles.Add(("utf16le", Encoding.Unicode.GetBytes(text)));
                needles.Add(("tail-utf8", Encoding.UTF8.GetBytes(text[^8..])));
            }

            return needles;
        }

        private static void AddBinaryForms(List<(string Form, string Needle)> needles, byte[] data, string label)
        {
            needles.Add(("hex-" + label, Convert.ToHexString(data)));
            needles.Add(("hex-lower-" + label, Convert.ToHexStringLower(data)));
            needles.Add(("hex-dashed-" + label, BitConverter.ToString(data)));
            foreach (string base64 in Base64Needles(data))
            {
                needles.Add(("base64-" + label, base64));
                if (base64.Contains('+', StringComparison.Ordinal) || base64.Contains('/', StringComparison.Ordinal))
                {
                    needles.Add(("base64url-" + label, base64.Replace('+', '-').Replace('/', '_')));
                }
            }
        }

        // The Base64 of the data as it appears inside a longer encoded text, where the data starts at any of the three
        // alignments: the characters that depend on the bytes before or after it are left out.
        private static IEnumerable<string> Base64Needles(byte[] data)
        {
            for (int shift = 0; shift < 3; shift++)
            {
                byte[] padded = new byte[shift + data.Length];
                data.CopyTo(padded, shift);
                string encoded = Convert.ToBase64String(padded).TrimEnd('=');
                int lead = shift == 0 ? 0 : shift + 1;
                int trail = padded.Length % 3 == 0 ? 0 : 1;
                int length = encoded.Length - lead - trail;
                if (length >= 8)
                {
                    yield return encoded.Substring(lead, length);
                }
            }
        }
    }

    private static class LeakScanner
    {
        public static List<string> Find(IReadOnlyList<SecretMarker> markers, string channel, string text)
        {
            List<string> leaks = [];
            foreach (SecretMarker marker in markers)
            {
                foreach ((string form, string needle) in marker.TextNeedles())
                {
                    int index = text.IndexOf(needle, StringComparison.Ordinal);
                    if (index >= 0)
                    {
                        leaks.Add($"[{channel}] the {marker.Kind} marker appears as {form}: ...{Excerpt(text, index, needle.Length)}...");
                        break;
                    }
                }
            }

            return leaks;
        }

        public static List<string> Find(IReadOnlyList<SecretMarker> markers, string channel, byte[] data)
        {
            List<string> leaks = [];
            foreach (SecretMarker marker in markers)
            {
                foreach ((string form, byte[] needle) in marker.ByteNeedles())
                {
                    if (data.AsSpan().IndexOf(needle) >= 0)
                    {
                        leaks.Add($"[{channel}] the {marker.Kind} marker appears in the bytes as {form}.");
                        break;
                    }
                }
            }

            return leaks;
        }

        private static string Excerpt(string text, int index, int length)
        {
            int start = Math.Max(0, index - 24);
            int end = Math.Min(text.Length, index + length + 24);
            return text[start..end].Replace('\r', ' ').Replace('\n', ' ');
        }
    }

    /// <summary>
    /// Everything that a flow can emit: exceptions with their data and inner exceptions, diagnostics (sink, text sink and summary),
    /// span tags and events, metric measurements, console output, trace output, options text, report text and bytes.
    /// </summary>
    private sealed class LeakCapture : IDisposable
    {
        private readonly object _gate = new();
        private readonly List<(string Channel, string Text)> _texts = [];
        private readonly List<(string Channel, byte[] Data)> _bytes = [];
        private readonly RecordingDiagnosticsSink _recorded = new();
        private readonly StringWriter _sinkText = new(CultureInfo.InvariantCulture);
        private readonly StringWriter _console = new(CultureInfo.InvariantCulture);
        private readonly StringWriter _consoleError = new(CultureInfo.InvariantCulture);
        private readonly StringWriter _trace = new(CultureInfo.InvariantCulture);
        private readonly TextWriterTraceListener _traceListener;
        private readonly TextWriter _originalOut = Console.Out;
        private readonly TextWriter _originalError = Console.Error;
        private readonly ActivityListener _activityListener;
        private readonly MeterListener _meterListener;

        public LeakCapture()
        {
            Sink = DiagnosticsSinks.Composite(_recorded, DiagnosticsSinks.TextWriter(_sinkText));
            Diagnostics = new DiagnosticsOptions { Sink = Sink, IncludeMessagesInTelemetry = true };

            Console.SetOut(_console);
            Console.SetError(_consoleError);
            _traceListener = new TextWriterTraceListener(_trace);
            Trace.Listeners.Add(_traceListener);

            _activityListener = new ActivityListener
            {
                ShouldListenTo = static source => source.Name == PowerSharpTelemetry.SourceName,
                Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
                ActivityStopped = RecordActivity,
            };
            ActivitySource.AddActivityListener(_activityListener);

            _meterListener = new MeterListener
            {
                InstrumentPublished = static (instrument, listener) =>
                {
                    if (instrument.Meter.Name == PowerSharpTelemetry.SourceName)
                    {
                        listener.EnableMeasurementEvents(instrument);
                    }
                },
            };
            _meterListener.SetMeasurementEventCallback<long>(RecordMeasurement);
            _meterListener.SetMeasurementEventCallback<double>(RecordMeasurement);
            _meterListener.SetMeasurementEventCallback<int>(RecordMeasurement);
            _meterListener.Start();
        }

        /// <summary>Gets the sink that records every delivered diagnostic and writes the text form of the text sink.</summary>
        public IDiagnosticsSink Sink { get; }

        /// <summary>Gets the diagnostics options that route to <see cref="Sink"/> and include messages in telemetry (the strictest setting).</summary>
        public DiagnosticsOptions Diagnostics { get; }

        public void Text(string channel, string text)
        {
            lock (_gate)
            {
                _texts.Add((channel, text));
            }
        }

        public void Bytes(string channel, byte[] data)
        {
            lock (_gate)
            {
                _bytes.Add((channel, data));
            }
        }

        public void Options(string channel, object options)
        {
            Text(channel, options.ToString() ?? string.Empty);
            Text(channel + ".hash", options.GetHashCode().ToString(CultureInfo.InvariantCulture));
        }

        public void Summary(DiagnosticSummary summary)
        {
            Text("diagnostics.summary", summary.Dropped.ToString(CultureInfo.InvariantCulture));
            foreach (DiagnosticSummaryEntry entry in summary.Entries)
            {
                Text("diagnostics.summary", entry.ToString());
                Text("diagnostics.summary", Describe(entry.First));
            }
        }

        public void Exception(string channel, Exception exception)
        {
            Stack<Exception> pending = new();
            pending.Push(exception);
            while (pending.Count > 0)
            {
                Exception current = pending.Pop();
                Text(channel + ".exception.type", current.GetType().FullName ?? string.Empty);
                Text(channel + ".exception.message", current.Message);
                Text(channel + ".exception.tostring", current.ToString());
                Text(channel + ".exception.source", current.Source ?? string.Empty);
                Text(channel + ".exception.helplink", current.HelpLink ?? string.Empty);
                foreach (DictionaryEntry entry in current.Data)
                {
                    Text(channel + ".exception.data", Convert.ToString(entry.Key, CultureInfo.InvariantCulture) + "=" + Convert.ToString(entry.Value, CultureInfo.InvariantCulture));
                }

                if (current is PowerSharpException powerSharp)
                {
                    Text(channel + ".exception.code", powerSharp.Code.Value);
                    Text(channel + ".exception.location", powerSharp.Location?.ToString() ?? string.Empty);
                }

                if (current is AggregateException aggregate)
                {
                    foreach (Exception inner in aggregate.InnerExceptions)
                    {
                        pending.Push(inner);
                    }
                }
                else if (current.InnerException is { } innerException)
                {
                    pending.Push(innerException);
                }
            }
        }

        /// <summary>Captures the names and the bytes of every file below a directory: spill files, partial outputs, temporary files.</summary>
        public void Files(string directory)
        {
            foreach (string path in Directory.EnumerateFileSystemEntries(directory, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(directory, path);
                Text("filesystem.name", relative);
                if (File.Exists(path))
                {
                    Bytes("filesystem.content:" + relative, File.ReadAllBytes(path));
                }
            }
        }

        public bool TextContains(string channelPrefix, string fragment)
        {
            lock (_gate)
            {
                return _texts.Any(entry => entry.Channel.StartsWith(channelPrefix, StringComparison.Ordinal) && entry.Text.Contains(fragment, StringComparison.Ordinal));
            }
        }

        public List<string> Scan(IReadOnlyList<SecretMarker> markers)
        {
            _traceListener.Flush();
            List<string> leaks = [];
            foreach ((string channel, string text) in Snapshot())
            {
                leaks.AddRange(LeakScanner.Find(markers, channel, text));
            }

            foreach ((string channel, byte[] data) in SnapshotBytes())
            {
                leaks.AddRange(LeakScanner.Find(markers, channel, data));
            }

            return leaks;
        }

        public void Dispose()
        {
            _meterListener.Dispose();
            _activityListener.Dispose();
            Trace.Listeners.Remove(_traceListener);
            _traceListener.Dispose();
            Console.SetOut(_originalOut);
            Console.SetError(_originalError);
        }

        private static string Describe(Diagnostic diagnostic)
        {
            StringBuilder builder = new();
            builder.Append(diagnostic.ToString()).Append(' ').Append(diagnostic.Code.Value).Append(' ').Append(diagnostic.Message);
            foreach (KeyValuePair<string, string> argument in diagnostic.Arguments)
            {
                builder.Append(' ').Append(argument.Key).Append('=').Append(argument.Value);
            }

            builder.Append(' ').Append(diagnostic.Location?.ToString()).Append(' ').Append(diagnostic.ElementRef);
            return builder.ToString();
        }

        private static void AppendTags(StringBuilder builder, IEnumerable<KeyValuePair<string, object?>> tags)
        {
            foreach (KeyValuePair<string, object?> tag in tags)
            {
                builder.Append(' ').Append(tag.Key).Append('=').Append(DescribeValue(tag.Value));
            }
        }

        private static string DescribeValue(object? value)
        {
            if (value is string text)
            {
                return text;
            }

            if (value is IEnumerable items)
            {
                return string.Join(",", items.Cast<object?>().Select(DescribeValue));
            }

            return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
        }

        private List<(string Channel, string Text)> Snapshot()
        {
            List<(string Channel, string Text)> all;
            lock (_gate)
            {
                all = [.. _texts];
            }

            foreach (Diagnostic diagnostic in _recorded.Diagnostics)
            {
                all.Add(("diagnostics.sink", Describe(diagnostic)));
            }

            all.Add(("diagnostics.textsink", _sinkText.ToString()));
            all.Add(("console.out", _console.ToString()));
            all.Add(("console.error", _consoleError.ToString()));
            all.Add(("trace", _trace.ToString()));
            return all;
        }

        private IReadOnlyList<(string Channel, byte[] Data)> SnapshotBytes()
        {
            lock (_gate)
            {
                return [.. _bytes];
            }
        }

        private void RecordActivity(Activity activity)
        {
            StringBuilder builder = new();
            builder.Append(activity.Source.Name).Append(' ').Append(activity.OperationName).Append(' ').Append(activity.DisplayName).Append(' ').Append(activity.Status).Append(' ').Append(activity.StatusDescription);
            AppendTags(builder, activity.TagObjects);
            foreach (ActivityEvent activityEvent in activity.Events)
            {
                builder.Append(" event ").Append(activityEvent.Name);
                AppendTags(builder, activityEvent.Tags);
            }

            foreach (KeyValuePair<string, string?> baggage in activity.Baggage)
            {
                builder.Append(" baggage ").Append(baggage.Key).Append('=').Append(baggage.Value);
            }

            foreach (ActivityLink link in activity.Links)
            {
                builder.Append(" link");
                AppendTags(builder, link.Tags ?? []);
            }

            Text("telemetry.activity", builder.ToString());
        }

        private void RecordMeasurement<T>(Instrument instrument, T measurement, ReadOnlySpan<KeyValuePair<string, object?>> tags, object? state)
            where T : struct
        {
            StringBuilder builder = new();
            builder.Append(instrument.Name).Append(' ').Append(instrument.Unit).Append(' ').Append(Convert.ToString(measurement, CultureInfo.InvariantCulture));
            foreach (KeyValuePair<string, object?> tag in tags)
            {
                builder.Append(' ').Append(tag.Key).Append('=').Append(DescribeValue(tag.Value));
            }

            Text("telemetry.metric", builder.ToString());
        }
    }

    /// <summary>Sets environment variables that hold secrets, as a host or a shell does, and restores them.</summary>
    private sealed class AmbientSecrets : IDisposable
    {
        private readonly List<(string Name, string? Previous)> _previous = [];

        public AmbientSecrets(IEnumerable<(string Name, string Value)> assignments)
        {
            foreach ((string name, string value) in assignments)
            {
                _previous.Add((name, Environment.GetEnvironmentVariable(name)));
                Environment.SetEnvironmentVariable(name, value);
            }
        }

        public void Dispose()
        {
            foreach ((string name, string? previous) in _previous)
            {
                Environment.SetEnvironmentVariable(name, previous);
            }
        }
    }
}

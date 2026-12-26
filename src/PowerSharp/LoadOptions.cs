// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface.History;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Resources;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;
using PowerSharp.Security;
using PowerSharp.Spreadsheet;
using PowerSharp.Vba;

namespace PowerSharp;

/// <summary>
/// Options of <c>Presentation.Load</c> and <c>Presentation.LoadAsync</c> (spec 07 section 3.4).
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. Shared settings are composed from the
/// options types of <c>PowerSharp.Primitives</c> and are validated by <see cref="Validate"/>. The cancellation
/// token of a load is a method parameter, not an option.
/// </para>
/// </remarks>
public sealed record LoadOptions : OptionsBase
{
    private const int DefaultMaxPasswordAttempts = 3;
    private const int MaxPasswordAttemptsLimit = 10;

    /// <summary>
    /// Gets the clock of the load. Library code reads time only through it (spec 01 section 7); tests pass a fixed
    /// provider. The default is <see cref="System.TimeProvider.System"/>.
    /// </summary>
    public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

    /// <summary>
    /// Gets the format of the document, or <see langword="null"/> (the default) to detect it (spec 07 section 3.4,
    /// FR-DOM-301). Loading a path without a format takes it from the file extension; loading a stream needs it until
    /// content detection (spec 06 FR-PKG-401) is in place. <see cref="DocumentFormat.Unknown"/> and values that are not
    /// members of <see cref="DocumentFormat"/> are invalid; use <see langword="null"/> to detect.
    /// </summary>
    public DocumentFormat? Format { get; init; }

    /// <summary>
    /// Gets the seed of the deterministic identifiers that the loaded presentation allocates from now on: section,
    /// comment and field GUIDs and page creation IDs (spec 07 section 6.10, FR-DOM-006, FR-DOM-150). When
    /// <see langword="null"/> (the default) the seed is the first 16 bytes of SHA-256 over the bytes of the main part,
    /// so loading the same file twice gives the same new identifiers. Identifiers already in the file keep their values.
    /// </summary>
    public Guid? IdSeed { get; init; }

    /// <summary>
    /// Gets the options of reading the VBA project of the presentation (spec 33 IR-VBA-003). The default is
    /// <see cref="VbaReadOptions.Default"/>.
    /// </summary>
    public VbaReadOptions Vba { get; init; } = VbaReadOptions.Default;

    /// <summary>
    /// Gets the diagnostics settings of the load: the sink, severity filtering, caps, suppression, overrides, abort
    /// threshold and telemetry (spec 05 section 3.1, spec 07 section 3.4). The default is
    /// <see cref="DiagnosticsOptions.Default"/>, which discards diagnostics.
    /// </summary>
    public DiagnosticsOptions Diagnostics { get; init; } = DiagnosticsOptions.Default;

    /// <summary>
    /// Gets the policy of the blob store of the loaded presentation: the bytes of binary content that may stay in memory, whether
    /// the rest may go to temporary files, and where (spec 01 section 6.5, FR-ARC-041, spec 07 section 3.4). The default is
    /// <see cref="BlobStoreOptions.Default"/>.
    /// </summary>
    public BlobStoreOptions Blobs { get; init; } = BlobStoreOptions.Default;

    /// <summary>
    /// Gets how the loaded presentation holds on to the file or stream it was loaded from (spec 01 section 6.5, spec 05 section 3.6,
    /// FR-ARC-041, FR-DIA-290): <see cref="Primitives.Blobs.SourceAccess.KeepOpen"/> (the default) reads media on demand from the open
    /// source until the presentation is disposed, <see cref="Primitives.Blobs.SourceAccess.CopyToTemp"/> copies it to a temporary file
    /// and releases the original at once, and <see cref="Primitives.Blobs.SourceAccess.LoadIntoMemory"/> reads it into memory within
    /// <see cref="BlobStoreOptions.MaxInMemoryBytes"/>.
    /// </summary>
    public SourceAccess SourceAccess { get; init; } = SourceAccess.KeepOpen;

    /// <summary>
    /// Gets the font settings of the load: the font sources, the substitution and fallback rules and the default fonts that layout
    /// and rendering use for the loaded presentation (spec 12 section 3.3, FR-LYT-401, spec 07 section 3.4). The default is
    /// <see cref="FontOptions.Default"/>. Fonts that the options of a rendering, an export or a measurement name win over them. The
    /// record is plain data of <c>PowerSharp.Primitives</c>; the font provider is built from it by <c>PowerSharp.Text</c>, once for
    /// each object, so give presentations that use the same fonts the same object.
    /// </summary>
    public FontOptions Fonts { get; init; } = FontOptions.Default;

    /// <summary>
    /// Gets the options of the workbooks behind charts: whether a missing workbook is rebuilt from the chart caches, the culture of number formatting,
    /// when formulas recalculate and the limits of a workbook (spec 16 section 3.19, IR-CHM-005). The default is <see cref="ChartWorkbookOptions.Default"/>.
    /// </summary>
    public ChartWorkbookOptions Charts { get; init; } = ChartWorkbookOptions.Default;

    /// <summary>
    /// Gets the password of an encrypted document, or <see langword="null"/> (the default) when there is none (spec 07 section 3.4,
    /// spec 32 IR-SEC-003, FR-SEC-003). It is a <see cref="SecretValue"/>, which never reveals its content, so the options can be
    /// logged and compared safely (equality of two options compares the secret by reference). The caller owns the secret and disposes
    /// it after the load. The password is tried first, as attempt 1 of <see cref="MaxPasswordAttempts"/>; a document that is not
    /// encrypted ignores it.
    /// </summary>
    public SecretValue? Password { get; init; }

    /// <summary>
    /// Gets the callback that supplies the password of an encrypted document when <see cref="Password"/> is missing or was rejected, or
    /// <see langword="null"/> (the default) (spec 32 section 4.1, FR-SEC-003, IR-SEC-003). The load calls it at most
    /// <see cref="MaxPasswordAttempts"/> times in all, with the format of the document and the number of the attempt, only for a document
    /// that is encrypted, and on the thread of the load.
    /// </summary>
    /// <remarks>
    /// The callback returns a new <see cref="SecretValue"/> for each call, which the load disposes after the attempt (or keeps, when the
    /// password is the right one, until the presentation no longer needs it), or <see langword="null"/> to cancel: the load then fails
    /// with <see cref="EncryptedDocumentException"/> when no password was tried before, and with <see cref="InvalidPasswordException"/> when a
    /// password was rejected. An exception that the callback throws ends the load and propagates unchanged.
    /// </remarks>
    public Func<PasswordRequest, SecretValue?>? PasswordProvider { get; init; }

    /// <summary>
    /// Gets how many passwords the load verifies before it fails with <see cref="InvalidPasswordException"/>, from 1 to 10; <see cref="Password"/>
    /// counts as the first (spec 32 section 4.1, FR-SEC-003). The default is 3. Each attempt costs one key derivation of the container
    /// (up to the spin count of the document), and none of them reads package bytes.
    /// </summary>
    public int MaxPasswordAttempts { get; init; } = DefaultMaxPasswordAttempts;

    /// <summary>
    /// Gets the resolver that decides whether, and how, the load may fetch external resources such as linked images and linked
    /// media (spec 05 section 3.5, spec 01 section 7). When <see langword="null"/> (the default) the load uses
    /// <see cref="ResourceResolvers.DenyAll"/> and never touches a file or the network on its own.
    /// </summary>
    public IResourceResolver? Resources { get; init; }

    /// <summary>
    /// Gets the language tag (BCP 47, RFC 5646) that text declaring no language of its own is given: it is the effective language of
    /// such text (spec 07 FR-DOM-303, spec 11). The default is <see langword="null"/>, which leaves the language undeclared.
    /// </summary>
    public string? DefaultTextLanguage { get; init; }

    /// <summary>
    /// Gets how text is interpreted when the presentation itself does not say it, such as the language of text that declares none (spec 11 section 3.4, FR-TXT-140). The default is
    /// <see cref="TextOptions.Default"/>. A <see cref="DefaultTextLanguage"/> replaces its default language.
    /// </summary>
    public TextOptions Text { get; init; } = TextOptions.Default;

    /// <summary>
    /// Gets a value that tells whether the load discards OLE embedded data, ActiveX persistence data and the VBA project, keeps the OLE
    /// preview images, and reports the counts once as <c>PS0716</c> (spec 07 FR-DOM-302). The default is <see langword="false"/>:
    /// the payloads are kept as blobs and never executed.
    /// </summary>
    /// <remarks>
    /// Loading a PPTX-family document drops the VBA project only. OLE objects and ActiveX controls stay, and a <c>PS3401</c> warning gives their number.
    /// </remarks>
    public bool DropEmbeddedBinaries { get; init; }

    /// <summary>
    /// Gets what the load does with a document that is repairable but breaks the rules of its format (spec 07 FR-DOM-304). The
    /// default is <see cref="RepairPolicy.Repair"/>: repair and warn. <see cref="RepairPolicy.Strict"/> fails with
    /// <c>CorruptDocumentException</c> instead.
    /// </summary>
    public RepairPolicy Repair { get; init; } = RepairPolicy.Repair;

    /// <summary>
    /// Gets a value that tells whether the loaded presentation records the batches applied to it as reversible change sets for
    /// <c>Undo</c>, <c>Redo</c> and checkpoints (spec 38 section on history). The default is <see langword="false"/>.
    /// </summary>
    public bool EnableHistory { get; init; }

    /// <summary>
    /// Gets the settings of the history, in effect when <see cref="EnableHistory"/> is <see langword="true"/>: the most memory its change
    /// sets may hold (spec 38 section 6.5, FR-AIX-152). The default is <see cref="HistoryOptions.Default"/>. It is validated even when
    /// history is off.
    /// </summary>
    public HistoryOptions History { get; init; } = HistoryOptions.Default;

    /// <summary>
    /// Gets a value that tells whether the loaded presentation records each batch of operations that the operations engine applies to it in an
    /// operation log, <c>Presentation.OperationLog</c> (spec 40 FR-ENH-260). The log starts when the load is complete, with the entries of the
    /// log that the package holds (<c>PptxSaveOptions.EmbedOperationLog</c>), if there is one that can be read. The default is <see langword="false"/>. Timestamps come from <see cref="TimeProvider"/>.
    /// </summary>
    public bool EnableOperationLog { get; init; }

    /// <summary>
    /// Gets the settings of the operation log, in effect when <see cref="EnableOperationLog"/> is <see langword="true"/>: the actor that an
    /// entry records when the caller gave none (spec 40 FR-ENH-260). The default is <see cref="OperationLogOptions.Default"/>. It is validated
    /// even when the log is off.
    /// </summary>
    public OperationLogOptions OperationLog { get; init; } = OperationLogOptions.Default;

    /// <summary>
    /// Gets how much of the document the load builds (spec 07 section 3.4, spec 21): <see cref="LoadScope.Full"/> (the default) or
    /// <see cref="LoadScope.PropertiesOnly"/>.
    /// </summary>
    /// <remarks>A PPTX-family load with <see cref="LoadScope.PropertiesOnly"/> reads the properties, the custom XML parts and the list of slides, and no page part; such a presentation cannot be saved. Other formats build the whole presentation.</remarks>
    public LoadScope Scope { get; init; } = LoadScope.Full;

    /// <summary>
    /// Gets a value that tells whether a slide part is parsed only when its slide is first used, its raw part staying in the blob store
    /// until then (spec 21 FR-PPTX-035). The default is <see langword="false"/>.
    /// </summary>
    /// <remarks>The option changes only when the work is done, never what is loaded. Loading a PPTX-family document parses every slide at once whatever it says.</remarks>
    public bool DeferSlideParsing { get; init; }

    /// <summary>
    /// Gets the largest number of slide parts a load may parse at the same time (spec 21 FR-PPTX-034). The default is 1, which parses
    /// sequentially. A larger value gives the same model and the same diagnostics order as sequential parsing; where parallelism is not
    /// supported (browser-wasm) the load stays sequential. The value must be at least 1.
    /// </summary>
    /// <remarks>The option is about speed only, and it uses more memory at the peak. It concerns the slides and notes slides of a PPTX-family document: their parts are decompressed and parsed on that many threads, and the presentation is made from them on the thread of the load. Other formats load on one thread.</remarks>
    public int MaxDegreeOfParallelism { get; init; } = 1;

    /// <summary>
    /// Gets the limits that bound the load: sizes, counts, depths, ratios and the time of the work it may do on one document (spec 05
    /// section 3.2, FR-DIA-131). The default is <see cref="ResourceLimits.Server"/>.
    /// </summary>
    public ResourceLimits Limits { get; init; } = ResourceLimits.Server;

    /// <summary>
    /// Gets the options of reading OpenDocument presentations (<c>.odp</c>, <c>.otp</c>, <c>.fodp</c>): the markers and extensions that are used and whether
    /// the load reports what it approximated (spec 23 section 3.3, IR-ODP-001). They have no effect on other formats.
    /// </summary>
    public OdpLoadOptions Odp { get; init; } = new();

    /// <summary>
    /// Gets the options of reading PowerPoint 97-2003 presentations (<c>.ppt</c>, <c>.pps</c>, <c>.pot</c>): the round-trip records and animation records that are used,
    /// the recovery of a missing <c>Current User</c> stream and whether the load reports what it approximated (spec 22 section 3.3, IR-PPT-001). They have no effect on
    /// other formats.
    /// </summary>
    public PptLoadOptions Ppt { get; init; } = new();

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// <see cref="TimeProvider"/>, <see cref="Diagnostics"/>, <see cref="Blobs"/>, <see cref="Fonts"/>, <see cref="Vba"/>, <see cref="Charts"/>, <see cref="Limits"/>, <see cref="Odp"/> or <see cref="Ppt"/> is <see langword="null"/>,
    /// <see cref="Format"/> is not a native document format, <see cref="History"/> or <see cref="OperationLog"/> is <see langword="null"/> or invalid, <see cref="SourceAccess"/>, <see cref="Repair"/> or <see cref="Scope"/> is not a member of its enumeration,
    /// <see cref="DefaultTextLanguage"/> is not a well-formed language tag, <see cref="MaxDegreeOfParallelism"/> is below 1,
    /// <see cref="MaxPasswordAttempts"/> is not from 1 to 10, or a composed options value is
    /// invalid; for <see cref="Diagnostics"/> the <see cref="ArgumentException.ParamName"/> is <c>Diagnostics</c>.
    /// </exception>
    public override void Validate()
    {
        RequireNotNull(TimeProvider, nameof(TimeProvider));
        if (Format is { } format && (format == DocumentFormat.Unknown || !Enum.IsDefined(format)))
        {
            ThrowInvalid(nameof(Format), FormattableString.Invariant($"The format must be a native document format, but is {format}; use null to detect the format."));
        }

        RequireNotNull(Diagnostics, nameof(Diagnostics));
        try
        {
            Diagnostics.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Diagnostics), "Diagnostics is invalid: " + exception.Message);
        }

        RequireNotNull(Blobs, nameof(Blobs));
        try
        {
            Blobs.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Blobs), "Blobs is invalid: " + exception.Message);
        }

        if (!Enum.IsDefined(SourceAccess))
        {
            ThrowInvalid(nameof(SourceAccess), FormattableString.Invariant($"The source access must be KeepOpen, CopyToTemp or LoadIntoMemory, but is {(int)SourceAccess}."));
        }

        RequireNotNull(Fonts, nameof(Fonts));
        try
        {
            Fonts.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Fonts), "Fonts is invalid: " + exception.Message);
        }

        RequireNotNull(Vba, nameof(Vba));
        RequireNotNull(Charts, nameof(Charts));

        RequireNotNull(History, nameof(History));
        try
        {
            History.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(History), "History is invalid: " + exception.Message);
        }

        RequireNotNull(OperationLog, nameof(OperationLog));
        try
        {
            OperationLog.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(OperationLog), "OperationLog is invalid: " + exception.Message);
        }

        RequireNotNull(Odp, nameof(Odp));
        try
        {
            Odp.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Odp), "Odp is invalid: " + exception.Message);
        }

        RequireNotNull(Ppt, nameof(Ppt));
        try
        {
            Ppt.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Ppt), "Ppt is invalid: " + exception.Message);
        }

        RequireNotNull(Text, nameof(Text));
        try
        {
            Text.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Text), "Text is invalid: " + exception.Message);
        }

        if (DefaultTextLanguage is { } language && !LanguageTag.IsWellFormed(language))
        {
            ThrowInvalid(nameof(DefaultTextLanguage), "The default text language must be a well-formed BCP 47 language tag such as \"en-US\", or null to leave it undeclared.");
        }

        if (!Enum.IsDefined(Repair))
        {
            ThrowInvalid(nameof(Repair), FormattableString.Invariant($"The repair policy must be Repair or Strict, but is {(int)Repair}."));
        }

        if (!Enum.IsDefined(Scope))
        {
            ThrowInvalid(nameof(Scope), FormattableString.Invariant($"The load scope must be Full or PropertiesOnly, but is {(int)Scope}."));
        }

        RequireAtLeast(MaxDegreeOfParallelism, 1, nameof(MaxDegreeOfParallelism));

        if (MaxPasswordAttempts is < 1 or > MaxPasswordAttemptsLimit)
        {
            ThrowInvalid(
                nameof(MaxPasswordAttempts),
                FormattableString.Invariant($"The number of password attempts must be from 1 to {MaxPasswordAttemptsLimit}, but is {MaxPasswordAttempts}."));
        }

        RequireNotNull(Limits, nameof(Limits));
        try
        {
            Limits.Validate();
        }
        catch (ArgumentException exception)
        {
            ThrowInvalid(nameof(Limits), "Limits is invalid: " + exception.Message);
        }
    }
}

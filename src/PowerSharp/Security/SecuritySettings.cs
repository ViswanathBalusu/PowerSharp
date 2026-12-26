// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Protection;
using PowerSharp.Security.Signatures;

namespace PowerSharp.Security;

/// <summary>
/// The security settings of a presentation: its password encryption (spec 32 section 3.3, IR-SEC-001, FR-SEC-008). The presentation
/// creates them and exposes them as <see cref="Presentation.Security"/>.
/// </summary>
/// <remarks>
/// <para>
/// A presentation that was loaded from an encrypted document is still encrypted when it is saved: the loader records the encryption it
/// read and the password it was opened with, <see cref="Encryption"/> reports the encryption, and the writer encrypts again with the same kind
/// and parameters but with a new salt and new keys (FR-SEC-008, spec 32 section 3.2). <see cref="SetPassword"/> changes the password, the
/// parameters or both, and <see cref="RemovePassword"/> makes the next save write a plain document (FR-SEC-058).
/// </para>
/// <para>
/// A presentation that was opened with an OpenPGP key (FR-ODP-349) has no password, and it does not know for whom it was encrypted. It is not saved as a plain document
/// without a word: a save throws <see cref="FeatureNotSupportedException"/> unless it names recipients (<see cref="Formats.Odf.OdfEncryptionOptions.OpenPgpRecipients"/>), a
/// password was set, or <see cref="RemovePassword"/> was called.
/// </para>
/// <para>
/// The password is held in a <see cref="SecretValue"/> that the settings own: <see cref="SetPassword"/> copies the value of the caller,
/// who still disposes the original. The password is never readable through the public API (IR-SEC-002); it is cleared by
/// <see cref="RemovePassword"/> and when the presentation is disposed.
/// </para>
/// <para>
/// This type holds the encryption settings, the write protection ("password to modify") and the sensitivity labels. Read-only recommended, mark as final,
/// signatures and IRM detection of spec 32 section 3.3 are added to it by the tasks of the stories that implement them.
/// </para>
/// </remarks>
public sealed class SecuritySettings : ModelNode
{
    private readonly SignatureEdits _signatureEdits = new();

    // What an open transaction saw or a rollback can bring back; disposed with the presentation.
    private Action _held = static () => { };

    // One value, so that a rollback restores the password together with its settings.
    private Protection _protection = Protection.None;
    private bool _encryptDocumentProperties = true;
    private ModifyVerifier? _writeProtection;

    /// <summary>Initializes settings of a document that is not encrypted. The presentation creates them.</summary>
    internal SecuritySettings()
    {
        SensitivityLabels = new SensitivityLabelCollection(this);
        _ = Adopt(_signatureEdits);
        Signatures = new SignatureCollection(_signatureEdits);
    }

    /// <summary>
    /// Gets the encryption that the presentation has and that the next save writes: the encryption it was loaded with, or the one
    /// <see cref="SetPassword"/> set. <see langword="null"/> when the presentation is not encrypted, and when it was opened with an OpenPGP key and has no password. The value
    /// describes the scheme only and carries no salt, key or password.
    /// </summary>
    public EncryptionInfo? Encryption => _protection.Encryption;

    /// <summary>Gets a value indicating whether the next save encrypts the presentation, which needs a password.</summary>
    public bool HasPassword => _protection.Password is not null;

    /// <summary>
    /// Gets the sensitivity labels of the presentation (spec 32 section 3.3, FR-SEC-184). The collection exists for the whole life of the
    /// settings and belongs to them. Labels are metadata only and never change slide content (FR-SEC-185).
    /// </summary>
    public SensitivityLabelCollection SensitivityLabels { get; }

    /// <summary>Gets the digital signatures: those of the loaded document and the requests of the next save (spec 32 section 3.3).</summary>
    public SignatureCollection Signatures { get; }

    /// <summary>
    /// Lists the OLE objects of the presentation with the risks that a static look finds (FR-SEC-213). It reads at most 64 KiB of each object that was not
    /// examined before, and it runs, activates and extracts nothing (FR-SEC-212).
    /// </summary>
    /// <returns>A snapshot; later changes of the presentation are not in it.</returns>
    public SecurityRiskSummary GetRiskSummary()
    {
        return Presentation is { } presentation ? SecurityRiskSummary.Create(presentation) : throw new InvalidOperationException("The security settings do not belong to a presentation.");
    }

    /// <summary>
    /// Gets or sets whether a PPT file keeps its document properties (title, author and the like) in the encrypted summary stream
    /// (FR-SEC-078, spec 32 open question 5, D-124). The default is <see langword="true"/>, as PowerPoint writes it. It applies only to the
    /// RC4 CryptoAPI encryption of a PPT file; an OOXML package is always encrypted as a whole.
    /// </summary>
    public bool EncryptDocumentProperties
    {
        get => _encryptDocumentProperties;
        set => ModelProperty.Set(this, ref _encryptDocumentProperties, value);
    }

    /// <summary>
    /// Gets what the presentation states about its write protection ("password to modify"): the hash, the spin count and the form of the verifier it has,
    /// or <see langword="null"/> when it has none (FR-SEC-094). The value carries no salt, hash or password. A PPT file keeps its write protection as
    /// preserved data that is not interpreted yet (FR-SEC-095), so it reports none.
    /// </summary>
    public WriteProtection? WriteProtection => _writeProtection?.Describe();

    /// <summary>
    /// Gets the verifier of the write protection as the file stores it or <see cref="SetWriteProtection"/> made it, or <see langword="null"/> when there is none.
    /// The part writer of the presentation writes it back.
    /// </summary>
    internal ModifyVerifier? WriteProtectionVerifier => _writeProtection;

    /// <summary>
    /// Gets the settings that the next save encrypts with, or <see langword="null"/> when the presentation is not encrypted. The writers read
    /// them together with <see cref="Password"/> and draw all random values anew.
    /// </summary>
    internal EncryptionSettings? CurrentSettings => _protection.Settings;

    /// <summary>
    /// Gets a value indicating whether the presentation comes from a document that was encrypted to OpenPGP recipients, and <see cref="RemovePassword"/> was not called since. The
    /// guard of every save then refuses to write a plain document. For whom it was encrypted is not recorded.
    /// </summary>
    internal bool WasEncryptedToOpenPgp => _protection.WasEncryptedToOpenPgp;

    /// <summary>
    /// Gets the password that the next save encrypts with, or <see langword="null"/> when the presentation is not encrypted. The value is
    /// owned by these settings; a writer reads it and never disposes it.
    /// </summary>
    internal SecretValue? Password => _protection.Password;

    /// <summary>
    /// Makes the next save encrypt the presentation with a password (FR-SEC-050, FR-SEC-077). A password that was set before is replaced.
    /// </summary>
    /// <param name="password">
    /// The password: 1 to 255 UTF-16 code units, used without normalization (FR-SEC-005). It is copied, so the caller disposes its value
    /// as soon as the call returns.
    /// </param>
    /// <param name="settings">
    /// The encryption parameters, or <see langword="null"/> to keep those the presentation has: the ones it was loaded with or set before,
    /// and the defaults of <see cref="EncryptionSettings"/> when it is not encrypted yet (FR-SEC-008).
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="password"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The password is empty or longer than 255 UTF-16 code units, or a value of <paramref name="settings"/> is invalid
    /// (<see cref="EncryptionSettings.Validate"/>). The message never contains the password. Nothing changes.
    /// </exception>
    /// <exception cref="ObjectDisposedException"><paramref name="password"/> is disposed.</exception>
    public void SetPassword(SecretValue password, EncryptionSettings? settings = null)
    {
        SecretValue.ValidatePassword(password);
        settings?.Validate();

        var copy = SecretValue.FromChars(password.AsSpan());
        Protection next = _protection with { Password = copy };
        if (settings is not null || _protection.Settings is null)
        {
            settings ??= new EncryptionSettings();
            next = next with { Settings = settings, Encryption = settings.ToInfo() };
        }

        Change(next);
    }

    /// <summary>
    /// Makes the next save write a plain document (FR-SEC-058): the password and the recorded encryption are cleared, and so is the record that the presentation was opened with
    /// an OpenPGP key (FR-ODP-349), which has no password but is not saved as a plain document either until this call. Does nothing when the presentation is not encrypted.
    /// </summary>
    public void RemovePassword()
    {
        if (_protection != Protection.None)
        {
            Change(Protection.None);
        }
    }

    /// <summary>
    /// Makes the next save write a "password to modify" (FR-SEC-093, SR-SEC-007): the ISO form of <c>p:modifyVerifier</c> with a hash of the password, a new 16-byte random
    /// salt and the spin count of <paramref name="settings"/>, SHA-512 and 100,000 by default. A protection that was there is replaced, whatever its form. The protection is
    /// information for consumers of the file: PowerSharp's own editing is never restricted by it (FR-SEC-094), and the password is not kept.
    /// </summary>
    /// <param name="password">The password: 1 to 255 UTF-16 code units, used without normalization (FR-SEC-005). The caller disposes its value as soon as the call returns.</param>
    /// <param name="settings">The hash and the spin count, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentNullException"><paramref name="password"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The password is empty or longer than 255 UTF-16 code units, or a value of <paramref name="settings"/> is invalid (<see cref="WriteProtectionSettings.Validate"/>). The message
    /// never contains the password. Nothing changes.
    /// </exception>
    /// <exception cref="ObjectDisposedException"><paramref name="password"/> is disposed.</exception>
    public void SetWriteProtection(SecretValue password, WriteProtectionSettings? settings = null)
    {
        SecretValue.ValidatePassword(password);
        settings?.Validate();

        using OperationScope scope = NewScope();
        ModifyVerifier verifier = WriteProtectionWriter.Create(password, settings ?? new WriteProtectionSettings(), RandomSource.System, scope);
        ModelProperty.WillSet(this, ref _writeProtection);
        _writeProtection = verifier;
        OnChanged(ChangeKind.Property);
    }

    /// <summary>
    /// Makes the next save write no <c>p:modifyVerifier</c>, whatever its form was (FR-SEC-093). Does nothing when the presentation has no write protection.
    /// </summary>
    public void RemoveWriteProtection()
    {
        if (_writeProtection is null)
        {
            return;
        }

        ModelProperty.WillSet(this, ref _writeProtection);
        _writeProtection = null;
        OnChanged(ChangeKind.Property);
    }

    /// <summary>
    /// Checks whether <paramref name="password"/> is the write-protection password of the presentation (FR-SEC-091, FR-SEC-092): the ISO form of the verifier is
    /// checked as H0 = H(salt ‖ UTF-16LE password), Hn = H(Hn-1 ‖ iterator) for the spin count, and the legacy form of ECMA-376 1st edition by the algorithm of that edition with the hash that <c>cryptAlgorithmSid</c> names.
    /// </summary>
    /// <param name="password">The password; it is not kept.</param>
    /// <returns>
    /// <see langword="true"/> when the verifier accepts the password. <see langword="false"/> when it rejects it, when the presentation has no write protection, and when the
    /// verifier uses an algorithm that is not supported (the protection is preserved unverified; <c>PS3211</c> belongs to the diagnostics of a load or an inspection, which
    /// <see cref="PresentationInfo.CheckWriteProtection(SecretValue)"/> takes).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="password"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="password"/> is disposed.</exception>
    /// <exception cref="ResourceLimitExceededException">The verifier of a file states a spin count above the limit (PS0511).</exception>
    public bool VerifyWriteProtectionPassword(SecretValue password)
    {
        ArgumentNullException.ThrowIfNull(password);
        ModifyVerifier? verifier = _writeProtection;
        if (verifier is null)
        {
            return false;
        }

        using OperationScope scope = NewScope();
        return verifier.Verify(password, scope) == WriteProtectionCheck.Accepted;
    }

    /// <summary>
    /// Records the verifier of a document that a reader has just read, without a change: the next save writes it back as it was (SR-SEC-007).
    /// </summary>
    /// <param name="verifier">The verifier that the reader made.</param>
    /// <exception cref="ArgumentNullException"><paramref name="verifier"/> is <see langword="null"/>.</exception>
    internal void LoadWriteProtection(ModifyVerifier verifier)
    {
        ArgumentNullException.ThrowIfNull(verifier);
        _writeProtection = verifier;
    }

    /// <summary>
    /// Records the encryption of the document that a reader has just decrypted, so that a save encrypts it again with the same kind and
    /// parameters (FR-SEC-008). The reader calls it while it fills the model: it changes no version and records no mutation. The
    /// password is copied; the reader still owns and disposes its own value.
    /// </summary>
    /// <param name="encryption">The encryption that was read.</param>
    /// <param name="password">The password that opened the document; it was validated by the verifier already.</param>
    /// <param name="encryptDocumentProperties">For a PPT file, whether its property sets were in the encrypted summary stream.</param>
    /// <exception cref="ArgumentNullException"><paramref name="encryption"/> or <paramref name="password"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="password"/> is disposed.</exception>
    internal void RecordLoaded(EncryptionInfo encryption, SecretValue password, bool encryptDocumentProperties = true)
    {
        ArgumentNullException.ThrowIfNull(encryption);
        ArgumentNullException.ThrowIfNull(password);

        var settings = EncryptionSettings.FromInfo(encryption);
        var copy = SecretValue.FromChars(password.AsSpan());
        SecretValue? previous = _protection.Password;
        _protection = _protection with { Password = copy, Settings = settings, Encryption = encryption };
        _encryptDocumentProperties = encryptDocumentProperties;
        previous?.Dispose();
    }

    /// <summary>
    /// Records that the document was encrypted to OpenPGP recipients (FR-ODP-349). The reader calls it while it fills the model: it changes no version and records no mutation.
    /// </summary>
    internal void RecordOpenPgp()
    {
        _protection = _protection with { WasEncryptedToOpenPgp = true };
    }

    /// <summary>
    /// Gives a presentation that the library loaded from a copy in memory the protection of the original: its password with the encryption that it is saved with, and the record that
    /// it was encrypted to OpenPGP recipients. It changes no version and records no mutation.
    /// </summary>
    /// <param name="original">The settings of the original, or <see langword="null"/> when they were never created.</param>
    internal void TakeProtectionOf(SecuritySettings? original)
    {
        if (original is null)
        {
            return;
        }

        SecretValue? password = original.Password is { } value ? SecretValue.FromChars(value.AsSpan()) : null;
        Release();
        _protection = original._protection with { Password = password };
        _encryptDocumentProperties = original._encryptDocumentProperties;
    }

    /// <summary>Clears the password; the presentation calls it when it is disposed. The encryption stays reported.</summary>
    internal void Release()
    {
        SecretValue? password = _protection.Password;
        _protection = _protection with { Password = null };
        password?.Dispose();
        Action held = _held;
        _held = static () => { };
        held();
    }

    /// <summary>Keeps an object, such as the certificate of a queued signature, until the presentation is disposed.</summary>
    /// <param name="item">The object, which the settings dispose.</param>
    internal void Hold(IDisposable item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!IsHeld(item))
        {
            _held += item.Dispose;
        }
    }

    private bool IsHeld(IDisposable item)
    {
        return _held.GetInvocationList().Any(held => ReferenceEquals(held.Target, item));
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => "SecuritySettings";

    /// <inheritdoc/>
    /// <remarks>
    /// The labels are written to a part of their own and take no place in the sequence of children that the anchors of the preserved
    /// content of these settings count, so adding or removing one moves no anchor.
    /// </remarks>
    internal override int PreservedChildBase(object collection)
    {
        return ReferenceEquals(collection, SensitivityLabels) ? -1 : 0;
    }

    // The operation of a call on the settings: the default limits and no sink, as the other calls of the model that hash or parse do (the settings do not carry the options of a load).
    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
    }

    // A password that a transaction replaces is needed again when it is undone, so it lives as long as the presentation. Any other one is cleared at once.
    private void Change(Protection next)
    {
        SecretValue? previous = _protection.Password;
        if (ModelJournal.Find(this, out _) is not null)
        {
            Keep(previous);
            Keep(next.Password);
        }

        ModelProperty.WillSet(this, ref _protection);
        _protection = next;
        if (previous is not null && !IsHeld(previous))
        {
            previous.Dispose();
        }

        OnChanged(ChangeKind.Property);

        void Keep(SecretValue? password)
        {
            if (password is not null)
            {
                Hold(password);
            }
        }
    }

    private sealed record Protection(SecretValue? Password, EncryptionSettings? Settings, EncryptionInfo? Encryption, bool WasEncryptedToOpenPgp)
    {
        public static Protection None { get; } = new(null, null, null, false);
    }
}

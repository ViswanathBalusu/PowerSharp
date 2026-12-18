// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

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
/// The password is held in a <see cref="SecretValue"/> that the settings own: <see cref="SetPassword"/> copies the value of the caller,
/// who still disposes the original. The password is never readable through the public API (IR-SEC-002); it is cleared by
/// <see cref="RemovePassword"/> and when the presentation is disposed.
/// </para>
/// <para>
/// This type holds the encryption settings and the sensitivity labels. Write protection, signatures and IRM detection of spec 32 section 3.3 are added
/// to it by the tasks of the stories that implement them.
/// </para>
/// </remarks>
public sealed class SecuritySettings : ModelNode
{
    private EncryptionInfo? _encryption;
    private EncryptionSettings? _settings;
    private SecretValue? _password;
    private bool _encryptDocumentProperties = true;

    /// <summary>Initializes settings of a document that is not encrypted. The presentation creates them.</summary>
    internal SecuritySettings()
    {
        SensitivityLabels = new SensitivityLabelCollection(this);
    }

    /// <summary>
    /// Gets the encryption that the presentation has and that the next save writes: the encryption it was loaded with, or the one
    /// <see cref="SetPassword"/> set. <see langword="null"/> when the presentation is not encrypted. The value describes the scheme only and
    /// carries no salt, key or password.
    /// </summary>
    public EncryptionInfo? Encryption => _encryption;

    /// <summary>Gets a value indicating whether the next save encrypts the presentation, which needs a password.</summary>
    public bool HasPassword => _password is not null;

    /// <summary>
    /// Gets the sensitivity labels of the presentation (spec 32 section 3.3, FR-SEC-184). The collection exists for the whole life of the
    /// settings and belongs to them. Labels are metadata only and never change slide content (FR-SEC-185).
    /// </summary>
    public SensitivityLabelCollection SensitivityLabels { get; }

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
    /// Gets the settings that the next save encrypts with, or <see langword="null"/> when the presentation is not encrypted. The writers read
    /// them together with <see cref="Password"/> and draw all random values anew.
    /// </summary>
    internal EncryptionSettings? CurrentSettings => _settings;

    /// <summary>
    /// Gets the password that the next save encrypts with, or <see langword="null"/> when the presentation is not encrypted. The value is
    /// owned by these settings; a writer reads it and never disposes it.
    /// </summary>
    internal SecretValue? Password => _password;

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
        SecretValue? previous = _password;
        _password = copy;
        if (settings is not null || _settings is null)
        {
            _settings = settings ?? new EncryptionSettings();
            _encryption = _settings.ToInfo();
        }

        previous?.Dispose();
        OnChanged(ChangeKind.Property);
    }

    /// <summary>
    /// Makes the next save write a plain document (FR-SEC-058): the password and the recorded encryption are cleared. Does nothing when
    /// the presentation is not encrypted.
    /// </summary>
    public void RemovePassword()
    {
        if (_password is null && _encryption is null)
        {
            return;
        }

        Clear();
        OnChanged(ChangeKind.Property);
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
        SecretValue? previous = _password;
        _password = copy;
        _settings = settings;
        _encryption = encryption;
        _encryptDocumentProperties = encryptDocumentProperties;
        previous?.Dispose();
    }

    /// <summary>Clears the password; the presentation calls it when it is disposed. The encryption stays reported.</summary>
    internal void Release()
    {
        SecretValue? password = _password;
        _password = null;
        password?.Dispose();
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

    private void Clear()
    {
        Release();
        _settings = null;
        _encryption = null;
    }
}

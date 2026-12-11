# PowerSharp.Provenance

C2PA manifest creation, signing, embedding and verification. Signing keys are always supplied by the caller through `IProvenanceSigner`; PowerSharp never generates, stores or logs private keys.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for milestone M6; it follows chapter 40 (enhancements, C2PA provenance) of the PowerSharp specification.

## Install

```shell
dotnet add package PowerSharp.Provenance
```

## Usage

The signing and verification entry points are specified in chapter 40 and are not named yet.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.

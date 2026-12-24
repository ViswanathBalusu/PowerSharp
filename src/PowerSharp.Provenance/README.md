# PowerSharp.Provenance

C2PA manifest creation, signing, embedding and verification. Signing keys are always supplied by the caller through `IProvenanceSigner`; PowerSharp never generates, stores or logs private keys.

> **Status: pre-release skeleton.** The package has C2PA manifests, signing and verification; its API can still change. It follows chapter 40 (enhancements, C2PA provenance) of the PowerSharp specification.

## Install

```shell
dotnet add package PowerSharp.Provenance
```

## Usage

The signing and verification entry points are specified in chapter 40 and are not named yet.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.

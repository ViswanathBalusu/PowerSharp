//! The RID to Rust target to artifact table of spec 26 section 6.5.
//!
//! The same table lives in `tools/PowerSharp.Eng/Native/NativeRids.cs` (T02.07.02); the unit tests below keep this copy in
//! step with the spec and with `rust-toolchain.toml`.

/// One row of the table: a .NET runtime identifier, the Rust target that builds it and the native asset it ships.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Rid {
    /// The .NET runtime identifier, for example `win-x64`.
    pub rid: &'static str,
    /// The Rust target triple.
    pub triple: &'static str,
    /// The file name of the artifact that `cargo build` leaves in `target/<triple>/release`.
    pub artifact: &'static str,
}

/// The systems that need different builds.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum System {
    /// Windows with MSVC.
    Windows,
    /// Linux with the GNU C library 2.17 or later.
    Glibc,
    /// Linux on a processor that glibc 2.17 did not know: RISC-V and LoongArch.
    NewGlibc,
    /// Linux with musl.
    Musl,
    /// macOS.
    MacOs,
    /// Android.
    Android,
    /// iOS, tvOS, their simulators and Mac Catalyst.
    AppleMobile,
    /// WebAssembly.
    Browser,
}

impl Rid {
    /// The system that the target triple names.
    #[must_use]
    pub fn system(&self) -> System {
        let has = |part: &str| self.triple.contains(part);
        if has("-windows-") {
            System::Windows
        } else if has("-android") {
            System::Android
        } else if has("-musl") {
            System::Musl
        } else if has("riscv64") || has("loongarch64") {
            System::NewGlibc
        } else if has("-linux-") {
            System::Glibc
        } else if has("-darwin") {
            System::MacOs
        } else if has("-apple-") {
            System::AppleMobile
        } else {
            System::Browser
        }
    }

    /// `true` for the shared objects of Linux and Android.
    #[must_use]
    pub fn is_elf(&self) -> bool {
        self.artifact.ends_with(".so")
    }

    /// `true` for the static libraries that an app for an Apple system links.
    #[must_use]
    pub fn is_apple_static(&self) -> bool {
        self.system() == System::AppleMobile
    }

    /// `true` for the targets that ship a static library (Apple mobile and WebAssembly) and no dynamic library.
    #[must_use]
    pub fn is_static(&self) -> bool {
        self.artifact.ends_with(".a")
    }
}

const DLL: &str = "powersharp_render.dll";
const SO: &str = "libpowersharp_render.so";
const DYLIB: &str = "libpowersharp_render.dylib";
const STATIC: &str = "libpowersharp_render.a";

const fn row(rid: &'static str, triple: &'static str, artifact: &'static str) -> Rid {
    Rid {
        rid,
        triple,
        artifact,
    }
}

/// Every RID of spec 26 section 6.5, in the order of the spec.
pub const ALL: [Rid; 24] = [
    row("win-x64", "x86_64-pc-windows-msvc", DLL),
    row("win-x86", "i686-pc-windows-msvc", DLL),
    row("win-arm64", "aarch64-pc-windows-msvc", DLL),
    row("linux-x64", "x86_64-unknown-linux-gnu", SO),
    row("linux-arm64", "aarch64-unknown-linux-gnu", SO),
    row("linux-arm", "armv7-unknown-linux-gnueabihf", SO),
    row("linux-musl-x64", "x86_64-unknown-linux-musl", SO),
    row("linux-musl-arm64", "aarch64-unknown-linux-musl", SO),
    row("osx-x64", "x86_64-apple-darwin", DYLIB),
    row("osx-arm64", "aarch64-apple-darwin", DYLIB),
    row("android-arm64", "aarch64-linux-android", SO),
    row("android-x64", "x86_64-linux-android", SO),
    row("android-arm", "armv7-linux-androideabi", SO),
    row("android-x86", "i686-linux-android", SO),
    row("ios-arm64", "aarch64-apple-ios", STATIC),
    row("iossimulator-arm64", "aarch64-apple-ios-sim", STATIC),
    row("iossimulator-x64", "x86_64-apple-ios", STATIC),
    row("tvos-arm64", "aarch64-apple-tvos", STATIC),
    row("tvossimulator-arm64", "aarch64-apple-tvos-sim", STATIC),
    row("maccatalyst-arm64", "aarch64-apple-ios-macabi", STATIC),
    row("maccatalyst-x64", "x86_64-apple-ios-macabi", STATIC),
    row("browser-wasm", "wasm32-unknown-emscripten", STATIC),
    row("linux-riscv64", "riscv64gc-unknown-linux-gnu", SO),
    row("linux-loongarch64", "loongarch64-unknown-linux-gnu", SO),
];

/// The row of `rid`, or `None` when the table has none.
#[must_use]
pub fn find(rid: &str) -> Option<Rid> {
    ALL.iter().find(|row| row.rid == rid).copied()
}

/// The RID names, comma separated, for usage messages.
#[must_use]
pub fn names() -> String {
    ALL.iter().map(|row| row.rid).collect::<Vec<_>>().join(", ")
}

/// The RID name of a host described by `std::env::consts::OS`, `ARCH` and whether the C library is musl.
#[must_use]
pub fn host_rid_name(os: &str, arch: &str, musl: bool) -> Option<&'static str> {
    Some(match (os, arch, musl) {
        ("windows", "x86_64", _) => "win-x64",
        ("windows", "x86", _) => "win-x86",
        ("windows", "aarch64", _) => "win-arm64",
        ("linux", "x86_64", false) => "linux-x64",
        ("linux", "aarch64", false) => "linux-arm64",
        ("linux", "arm", false) => "linux-arm",
        ("linux", "x86_64", true) => "linux-musl-x64",
        ("linux", "aarch64", true) => "linux-musl-arm64",
        ("macos", "x86_64", _) => "osx-x64",
        ("macos", "aarch64", _) => "osx-arm64",
        _ => return None,
    })
}

/// The row of the machine that runs xtask, when it is one of the hosts of the table.
#[must_use]
pub fn host() -> Option<Rid> {
    host_rid_name(
        std::env::consts::OS,
        std::env::consts::ARCH,
        cfg!(target_env = "musl"),
    )
    .and_then(find)
}

#[cfg(test)]
mod tests {
    use super::*;

    /// Every row of spec 26 section 6.5, written out again so that a typo in the table cannot hide behind itself.
    const SPEC: [(&str, &str, &str); 24] = [
        ("win-x64", "x86_64-pc-windows-msvc", "powersharp_render.dll"),
        ("win-x86", "i686-pc-windows-msvc", "powersharp_render.dll"),
        (
            "win-arm64",
            "aarch64-pc-windows-msvc",
            "powersharp_render.dll",
        ),
        (
            "linux-x64",
            "x86_64-unknown-linux-gnu",
            "libpowersharp_render.so",
        ),
        (
            "linux-arm64",
            "aarch64-unknown-linux-gnu",
            "libpowersharp_render.so",
        ),
        (
            "linux-arm",
            "armv7-unknown-linux-gnueabihf",
            "libpowersharp_render.so",
        ),
        (
            "linux-musl-x64",
            "x86_64-unknown-linux-musl",
            "libpowersharp_render.so",
        ),
        (
            "linux-musl-arm64",
            "aarch64-unknown-linux-musl",
            "libpowersharp_render.so",
        ),
        (
            "osx-x64",
            "x86_64-apple-darwin",
            "libpowersharp_render.dylib",
        ),
        (
            "osx-arm64",
            "aarch64-apple-darwin",
            "libpowersharp_render.dylib",
        ),
        (
            "android-arm64",
            "aarch64-linux-android",
            "libpowersharp_render.so",
        ),
        (
            "android-x64",
            "x86_64-linux-android",
            "libpowersharp_render.so",
        ),
        (
            "android-arm",
            "armv7-linux-androideabi",
            "libpowersharp_render.so",
        ),
        (
            "android-x86",
            "i686-linux-android",
            "libpowersharp_render.so",
        ),
        ("ios-arm64", "aarch64-apple-ios", "libpowersharp_render.a"),
        (
            "iossimulator-arm64",
            "aarch64-apple-ios-sim",
            "libpowersharp_render.a",
        ),
        (
            "iossimulator-x64",
            "x86_64-apple-ios",
            "libpowersharp_render.a",
        ),
        ("tvos-arm64", "aarch64-apple-tvos", "libpowersharp_render.a"),
        (
            "tvossimulator-arm64",
            "aarch64-apple-tvos-sim",
            "libpowersharp_render.a",
        ),
        (
            "maccatalyst-arm64",
            "aarch64-apple-ios-macabi",
            "libpowersharp_render.a",
        ),
        (
            "maccatalyst-x64",
            "x86_64-apple-ios-macabi",
            "libpowersharp_render.a",
        ),
        (
            "browser-wasm",
            "wasm32-unknown-emscripten",
            "libpowersharp_render.a",
        ),
        (
            "linux-riscv64",
            "riscv64gc-unknown-linux-gnu",
            "libpowersharp_render.so",
        ),
        (
            "linux-loongarch64",
            "loongarch64-unknown-linux-gnu",
            "libpowersharp_render.so",
        ),
    ];

    #[test]
    fn the_table_has_every_row_of_spec_26_section_6_5_in_order() {
        assert_eq!(ALL.len(), SPEC.len());
        for (row, (rid, triple, artifact)) in ALL.iter().zip(SPEC) {
            assert_eq!(row.rid, rid);
            assert_eq!(row.triple, triple, "{rid}");
            assert_eq!(row.artifact, artifact, "{rid}");
        }
    }

    #[test]
    fn rids_and_triples_are_unique() {
        for (index, row) in ALL.iter().enumerate() {
            for other in ALL.iter().skip(index + 1) {
                assert_ne!(row.rid, other.rid);
                assert_ne!(row.triple, other.triple);
            }
        }
    }

    #[test]
    fn find_returns_the_row_or_none() {
        assert_eq!(
            find("linux-musl-arm64").map(|row| row.triple),
            Some("aarch64-unknown-linux-musl")
        );
        assert_eq!(find("win-x64").map(|row| row.artifact), Some(DLL));
        assert_eq!(find("Win-x64"), None);
        assert_eq!(find("plan9-x64"), None);
        assert_eq!(find(""), None);
    }

    #[test]
    fn only_the_apple_mobile_and_wasm_rows_are_static() {
        for row in ALL {
            let expected = row.rid.starts_with("ios")
                || row.rid.starts_with("tvos")
                || row.rid.starts_with("maccatalyst")
                || row.rid == "browser-wasm";
            assert_eq!(row.is_static(), expected, "{}", row.rid);
        }
    }

    #[test]
    fn every_row_has_the_system_of_its_name() {
        for row in ALL {
            let expected = match row.rid.split('-').next().unwrap_or_default() {
                "win" => System::Windows,
                "osx" => System::MacOs,
                "android" => System::Android,
                "browser" => System::Browser,
                "linux" if row.rid.contains("musl") => System::Musl,
                "linux"
                    if row.rid.contains("64")
                        && !row.rid.ends_with("x64")
                        && !row.rid.ends_with("arm64") =>
                {
                    System::NewGlibc
                }
                "linux" => System::Glibc,
                _ => System::AppleMobile,
            };
            assert_eq!(row.system(), expected, "{}", row.rid);
            assert_eq!(
                row.is_elf(),
                row.rid.starts_with("linux") || row.rid.starts_with("android"),
                "{}",
                row.rid
            );
        }
    }

    #[test]
    fn host_names_map_to_rows_of_the_table() {
        for (os, arch, musl, expected) in [
            ("windows", "x86_64", false, "win-x64"),
            ("windows", "aarch64", false, "win-arm64"),
            ("linux", "x86_64", false, "linux-x64"),
            ("linux", "x86_64", true, "linux-musl-x64"),
            ("linux", "aarch64", false, "linux-arm64"),
            ("macos", "aarch64", false, "osx-arm64"),
            ("macos", "x86_64", false, "osx-x64"),
        ] {
            let name = host_rid_name(os, arch, musl);
            assert_eq!(name, Some(expected));
            assert!(name.and_then(find).is_some());
        }
        assert_eq!(host_rid_name("freebsd", "x86_64", false), None);
        assert_eq!(host_rid_name("linux", "riscv64", false), None);
    }

    #[test]
    fn every_triple_is_listed_in_rust_toolchain_toml() {
        let path = std::path::Path::new(env!("CARGO_MANIFEST_DIR")).join("../rust-toolchain.toml");
        let text = std::fs::read_to_string(path).unwrap();

        for row in ALL {
            let listed = text.contains(&format!("\"{}\"", row.triple));
            assert!(listed, "{}", row.triple);
        }
    }

    #[test]
    fn names_lists_every_rid() {
        let names = names();
        for row in ALL {
            assert!(names.contains(row.rid));
        }
    }
}

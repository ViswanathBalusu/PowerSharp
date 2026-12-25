//! The export check of FR-NAT-003: a dynamic library of `powersharp-render` defines exactly one exported symbol,
//! `ps_get_api`.
//!
//! How the symbols are read depends on the file format:
//!
//! - PE (Windows): the export directory is read by [`parse_pe_exports`], without `dumpbin`, which is not on the path of
//!   a plain shell or runner.
//! - ELF (Linux, Android): the dynamic symbol table is read by [`crate::elf`], because `nm` of a build machine may not know the
//!   processor of the library.
//! - Mach-O (macOS): `nm -gU` (Xcode command line tools); the leading underscore of C names is removed.
//!
//! Static libraries have no export table; the check is skipped for them.

use std::path::Path;
use std::process::Command;

use crate::elf;
use crate::tool::{self, Failure, Outcome};

/// The one symbol the dynamic library may export.
pub const ALLOWED_EXPORT: &str = "ps_get_api";

/// Symbols that linkers add to every ELF or Mach-O shared object whatever the Rust code exports. They are not part of
/// the ABI of the library and are ignored by the check.
const LINKER_SYMBOLS: [&str; 7] = [
    "_init",
    "_fini",
    "_edata",
    "_end",
    "__bss_start",
    "_mh_dylib_header",
    "__mh_dylib_header",
];

/// The container format of a native library.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Format {
    /// Portable Executable (Windows DLL).
    Pe,
    /// ELF shared object.
    Elf,
    /// Mach-O dynamic library.
    MachO,
}

/// Recognizes the format from the first bytes of the file.
#[must_use]
pub fn detect_format(data: &[u8]) -> Option<Format> {
    match data.get(..4)? {
        [b'M', b'Z', ..] => Some(Format::Pe),
        [0x7f, b'E', b'L', b'F'] => Some(Format::Elf),
        // 64-bit and 32-bit Mach-O in either byte order, and the universal (fat) header.
        [0xcf, 0xfa, 0xed, 0xfe]
        | [0xce, 0xfa, 0xed, 0xfe]
        | [0xfe, 0xed, 0xfa, 0xcf]
        | [0xfe, 0xed, 0xfa, 0xce] => Some(Format::MachO),
        [0xca, 0xfe, 0xba, 0xbe] => Some(Format::MachO),
        _ => None,
    }
}

/// Reads the exported symbol names of the dynamic library at `path`.
///
/// # Errors
///
/// Returns a message when the file cannot be read, has an unknown format, or `nm` is missing or fails.
pub fn exported_symbols(path: &Path) -> Result<Vec<String>, String> {
    let data =
        std::fs::read(path).map_err(|error| format!("cannot read {}: {error}", path.display()))?;
    match detect_format(&data) {
        Some(Format::Pe) => {
            parse_pe_exports(&data).map_err(|error| format!("{}: {error}", path.display()))
        }
        Some(Format::Elf) => elf::read(&data)
            .map(|elf| elf.exports)
            .map_err(|error| format!("{}: {error}", path.display())),
        Some(Format::MachO) => nm_symbols(path, &["-gU"]),
        None => Err(format!(
            "{} is not a PE, ELF or Mach-O file",
            path.display()
        )),
    }
}

fn nm_symbols(path: &Path, flags: &[&str]) -> Result<Vec<String>, String> {
    let mut command = Command::new("nm");
    command.args(flags).arg(path);
    let text = tool::capture(&mut command, "nm").map_err(|failure| {
        format!(
            "{} (the export check needs `nm` of the Xcode command line tools)",
            failure.message
        )
    })?;
    Ok(parse_nm(&text))
}

/// The symbol names in the output of `nm`: the last word of every line that has an address or type and a name.
///
/// Version suffixes (`name@@VERSION`) are removed, and one leading underscore, which is how Mach-O spells C symbols.
#[must_use]
pub fn parse_nm(text: &str) -> Vec<String> {
    let mut names = Vec::new();
    for line in text.lines() {
        let words: Vec<&str> = line.split_whitespace().collect();
        // `<address> <type> <name>` or, for a defined symbol without an address, `<type> <name>`; headers such as
        // `libfoo.so:` and blank lines are skipped.
        if words.len() < 2 || line.trim_end().ends_with(':') {
            continue;
        }
        let Some(raw) = words.last() else { continue };
        let name = raw.split('@').next().unwrap_or(raw);
        let name = name.strip_prefix('_').unwrap_or(name);
        if !name.is_empty() {
            names.push(name.to_owned());
        }
    }
    names
}

/// Checks that `symbols` contain `ps_get_api` and nothing else of the library's own.
///
/// # Errors
///
/// Returns a message that lists what is missing or unexpected.
pub fn check_symbols(symbols: &[String]) -> Result<(), String> {
    let mut own: Vec<&str> = symbols
        .iter()
        .map(String::as_str)
        .filter(|name| !LINKER_SYMBOLS.contains(name))
        .collect();
    own.sort_unstable();
    own.dedup();
    match own.as_slice() {
        [only] if *only == ALLOWED_EXPORT => Ok(()),
        [] => Err(format!(
            "the library exports nothing; it must export `{ALLOWED_EXPORT}`"
        )),
        _ => {
            let unexpected: Vec<&str> = own
                .iter()
                .copied()
                .filter(|name| *name != ALLOWED_EXPORT)
                .collect();
            let missing = if own.contains(&ALLOWED_EXPORT) {
                String::new()
            } else {
                format!("; `{ALLOWED_EXPORT}` is missing")
            };
            Err(format!(
                "the library must export only `{ALLOWED_EXPORT}` (FR-NAT-003), but it also exports: {}{missing}",
                unexpected.join(", ")
            ))
        }
    }
}

/// Runs the export check on the dynamic library at `path`.
///
/// # Errors
///
/// Returns a [`Failure`] when the symbols cannot be read or are not exactly `ps_get_api`.
pub fn check_library(path: &Path) -> Outcome {
    let symbols = exported_symbols(path).map_err(Failure::new)?;
    check_symbols(&symbols)
        .map_err(|message| Failure::new(format!("{}: {message}", path.display())))?;
    println!("xtask: {} exports only {ALLOWED_EXPORT}", path.display());
    Ok(())
}

// ----- PE export directory -----

fn u16_at(data: &[u8], offset: usize) -> Option<u16> {
    let bytes = data.get(offset..offset.checked_add(2)?)?;
    Some(u16::from_le_bytes(bytes.try_into().ok()?))
}

fn u32_at(data: &[u8], offset: usize) -> Option<u32> {
    let bytes = data.get(offset..offset.checked_add(4)?)?;
    Some(u32::from_le_bytes(bytes.try_into().ok()?))
}

/// One section header of a PE image, enough to turn a relative virtual address into a file offset.
struct Section {
    virtual_address: u32,
    span: u32,
    raw_offset: u32,
}

fn rva_to_offset(sections: &[Section], rva: u32) -> Option<usize> {
    let section = sections.iter().find(|section| {
        rva >= section.virtual_address && rva - section.virtual_address < section.span
    })?;
    usize::try_from(
        section
            .raw_offset
            .checked_add(rva - section.virtual_address)?,
    )
    .ok()
}

/// The sections of a PE image and its data directories.
struct Pe<'a> {
    data: &'a [u8],
    sections: Vec<Section>,
    directories: usize,
    directory_count: u32,
}

fn bad(what: &str) -> String {
    format!("not a valid PE image: {what}")
}

impl<'a> Pe<'a> {
    fn read(data: &'a [u8]) -> Result<Self, String> {
        if data.get(..2) != Some(b"MZ") {
            return Err(bad("no MZ header"));
        }
        let pe = usize::try_from(u32_at(data, 0x3c).ok_or_else(|| bad("truncated DOS header"))?)
            .map_err(|_| bad("offset overflow"))?;
        if data.get(pe..pe.checked_add(4).ok_or_else(|| bad("offset overflow"))?) != Some(b"PE\0\0")
        {
            return Err(bad("no PE signature"));
        }
        let coff = pe + 4;
        let section_count = u16_at(data, coff + 2).ok_or_else(|| bad("truncated COFF header"))?;
        let optional_size = u16_at(data, coff + 16).ok_or_else(|| bad("truncated COFF header"))?;
        let optional = coff + 20;
        // The data directories start at offset 96 (PE32) or 112 (PE32+) of the optional header.
        let directories =
            match u16_at(data, optional).ok_or_else(|| bad("truncated optional header"))? {
                0x10b => optional + 96,
                0x20b => optional + 112,
                _ => return Err(bad("unknown optional header magic")),
            };
        let directory_count =
            u32_at(data, directories - 4).ok_or_else(|| bad("truncated optional header"))?;

        let mut sections = Vec::new();
        let table = optional + usize::from(optional_size);
        for index in 0..usize::from(section_count) {
            let header = table + index * 40;
            let field = |offset| {
                u32_at(data, header + offset).ok_or_else(|| bad("truncated section table"))
            };
            sections.push(Section {
                virtual_address: field(12)?,
                span: field(8)?.max(field(16)?),
                raw_offset: field(20)?,
            });
        }
        Ok(Self {
            data,
            sections,
            directories,
            directory_count,
        })
    }

    /// The relative virtual address of a data directory, or `None` when the image has none.
    fn directory(&self, index: u32) -> Result<Option<u32>, String> {
        if index >= self.directory_count {
            return Ok(None);
        }
        let address = u32_at(self.data, self.directories + 8 * index as usize)
            .ok_or_else(|| bad("truncated data directories"))?;
        Ok((address != 0).then_some(address))
    }

    /// The text at a relative virtual address.
    fn text(&self, address: u32) -> Result<String, String> {
        let tail = rva_to_offset(&self.sections, address)
            .and_then(|start| self.data.get(start..))
            .ok_or_else(|| bad("a name is outside every section"))?;
        let length = tail
            .iter()
            .position(|byte| *byte == 0)
            .ok_or_else(|| bad("unterminated name"))?;
        let text = tail.get(..length).unwrap_or_default();
        Ok(String::from_utf8_lossy(text).into_owned())
    }
}

/// A message for each library in the import directory of the PE image in `data` that comes with the Visual C++ redistributable or is the
/// universal C runtime: both are linked statically, so that the DLL needs no installation (spec 02 section 6).
///
/// # Errors
///
/// Returns a message when the headers are malformed or truncated.
pub fn needed_c_runtimes(data: &[u8]) -> Result<Vec<String>, String> {
    let pe = Pe::read(data)?;
    let mut problems = Vec::new();
    // Directory 1 has the libraries that are loaded with the image, and directory 13 those that are loaded when they are used.
    for (index, size, name_at) in [(1, 20, 12), (13, 32, 4)] {
        let Some(address) = pe.directory(index)? else {
            continue;
        };
        let mut entry = rva_to_offset(&pe.sections, address)
            .ok_or_else(|| bad("import directory is outside every section"))?;
        loop {
            let name =
                u32_at(data, entry + name_at).ok_or_else(|| bad("truncated import directory"))?;
            if name == 0 {
                break;
            }
            let name = pe.text(name)?;
            let lower = name.to_ascii_lowercase();
            if ["vcruntime", "msvcp", "msvcr", "ucrtbase", "api-ms-win-crt"]
                .iter()
                .any(|start| lower.starts_with(start))
            {
                problems.push(format!(
                    "it needs {name}, but the C runtime has to be linked statically (FR-NAT-120)"
                ));
            }
            entry += size;
        }
    }
    Ok(problems)
}

/// The names in the export directory of the PE image in `data` (a DLL).
///
/// Exports without a name (by ordinal only) are reported as one entry that says how many there are.
///
/// # Errors
///
/// Returns a message when the headers are malformed or truncated.
pub fn parse_pe_exports(data: &[u8]) -> Result<Vec<String>, String> {
    let pe = Pe::read(data)?;
    let Some(export_rva) = pe.directory(0)? else {
        return Ok(Vec::new());
    };
    let sections = &pe.sections;
    let directory = rva_to_offset(sections, export_rva)
        .ok_or_else(|| bad("export directory is outside every section"))?;
    let function_count =
        u32_at(data, directory + 20).ok_or_else(|| bad("truncated export directory"))?;
    let name_count =
        u32_at(data, directory + 24).ok_or_else(|| bad("truncated export directory"))?;
    let names_rva =
        u32_at(data, directory + 32).ok_or_else(|| bad("truncated export directory"))?;
    let names = if name_count == 0 {
        0
    } else {
        rva_to_offset(sections, names_rva)
            .ok_or_else(|| bad("export name table is outside every section"))?
    };

    let mut symbols = Vec::new();
    for index in 0..usize::try_from(name_count).map_err(|_| bad("too many names"))? {
        let entry = names + index * 4;
        let name_rva = u32_at(data, entry).ok_or_else(|| bad("truncated export name table"))?;
        symbols.push(pe.text(name_rva)?);
    }
    let unnamed = function_count.saturating_sub(name_count);
    if unnamed > 0 {
        symbols.push(format!("<{unnamed} export(s) by ordinal only>"));
    }
    Ok(symbols)
}

#[cfg(test)]
mod tests {
    use super::*;

    // ----- a synthetic PE32+ DLL -----

    fn put(image: &mut Vec<u8>, offset: usize, bytes: &[u8]) {
        if image.len() < offset + bytes.len() {
            image.resize(offset + bytes.len(), 0);
        }
        image[offset..offset + bytes.len()].copy_from_slice(bytes);
    }

    /// A minimal PE32+ image with one section `.edata` (RVA 0x1000, file offset 0x200) holding an export directory with
    /// `names` and `extra_ordinals` exports without a name.
    fn pe_with_exports(names: &[&str], extra_ordinals: u32) -> Vec<u8> {
        let mut image = Vec::new();
        put(&mut image, 0, b"MZ");
        put(&mut image, 0x3c, &0x80_u32.to_le_bytes());
        put(&mut image, 0x80, b"PE\0\0");
        let coff = 0x84;
        put(&mut image, coff + 2, &1_u16.to_le_bytes()); // one section
        put(&mut image, coff + 16, &0xf0_u16.to_le_bytes()); // optional header size
        let optional = coff + 20;
        put(&mut image, optional, &0x20b_u16.to_le_bytes());
        put(&mut image, optional + 108, &16_u32.to_le_bytes()); // number of data directories
        put(&mut image, optional + 112, &0x1000_u32.to_le_bytes()); // export RVA
        put(&mut image, optional + 116, &0x200_u32.to_le_bytes()); // export size
        let section = optional + 0xf0;
        put(&mut image, section, b".edata\0\0");
        put(&mut image, section + 8, &0x200_u32.to_le_bytes()); // virtual size
        put(&mut image, section + 12, &0x1000_u32.to_le_bytes()); // virtual address
        put(&mut image, section + 16, &0x200_u32.to_le_bytes()); // raw size
        put(&mut image, section + 20, &0x200_u32.to_le_bytes()); // raw offset

        let base = 0x200;
        let name_table = 0x1000_u32 + 0x28;
        let name_count = u32::try_from(names.len()).unwrap();
        put(
            &mut image,
            base + 20,
            &(name_count + extra_ordinals).to_le_bytes(),
        );
        put(&mut image, base + 24, &name_count.to_le_bytes());
        put(&mut image, base + 32, &name_table.to_le_bytes());
        let mut text = 0x1000_u32 + 0x28 + 4 * name_count;
        for (index, name) in names.iter().enumerate() {
            put(&mut image, base + 0x28 + index * 4, &text.to_le_bytes());
            put(&mut image, base + (text - 0x1000) as usize, name.as_bytes());
            text += u32::try_from(name.len()).unwrap() + 1;
        }
        image.resize(0x400, 0);
        image
    }

    #[test]
    fn a_pe_export_directory_yields_its_names() {
        let image = pe_with_exports(&["ps_get_api", "second"], 0);

        assert_eq!(parse_pe_exports(&image).unwrap(), ["ps_get_api", "second"]);
        assert_eq!(detect_format(&image), Some(Format::Pe));
    }

    #[test]
    fn unnamed_pe_exports_are_reported() {
        let image = pe_with_exports(&["ps_get_api"], 2);

        let symbols = parse_pe_exports(&image).unwrap();

        assert_eq!(symbols.len(), 2);
        assert!(symbols[1].contains("2 export(s) by ordinal only"));
        assert!(check_symbols(&symbols).is_err());
    }

    #[test]
    fn a_pe_without_exports_yields_nothing() {
        let image = pe_with_exports(&[], 0);

        assert_eq!(parse_pe_exports(&image).unwrap(), Vec::<String>::new());
    }

    #[test]
    fn a_truncated_or_corrupt_pe_is_an_error_and_never_a_panic() {
        let image = pe_with_exports(&["ps_get_api"], 0);
        for length in 0..image.len() {
            let _ = parse_pe_exports(&image[..length]);
        }
        assert!(parse_pe_exports(&[]).is_err());
        assert!(parse_pe_exports(b"MZ").is_err());
        let mut no_signature = image.clone();
        no_signature[0x80] = b'X';
        assert!(
            parse_pe_exports(&no_signature)
                .unwrap_err()
                .contains("no PE signature")
        );
        let mut wild = image;
        put(&mut wild, 0x200 + 32, &0xffff_fff0_u32.to_le_bytes());
        assert!(parse_pe_exports(&wild).is_err());
    }

    // ----- nm output and the verdict -----

    #[test]
    fn nm_output_of_a_macho_library_loses_the_underscore_prefix() {
        let text = "libpowersharp_render.dylib:\n0000000000003f10 T _ps_get_api\n                 U _free\n";

        assert_eq!(parse_nm(text), ["ps_get_api", "free"]);
    }

    /// A PE32+ image that imports `names`.
    fn pe_with_imports(names: &[&str]) -> Vec<u8> {
        let mut image = pe_with_exports(&["ps_get_api"], 0);
        let optional = 0x84 + 20;
        put(&mut image, optional + 120, &0x1100_u32.to_le_bytes()); // import RVA
        let mut text = 0x1180_u32;
        for (index, name) in names.iter().enumerate() {
            put(&mut image, 0x300 + index * 20 + 12, &text.to_le_bytes());
            put(
                &mut image,
                (text - 0x1000 + 0x200) as usize,
                name.as_bytes(),
            );
            text += u32::try_from(name.len()).unwrap() + 1;
        }
        image
    }

    #[test]
    fn a_dll_that_needs_the_redistributable_is_refused() {
        let system = pe_with_imports(&["KERNEL32.dll", "ntdll.dll"]);
        assert_eq!(needed_c_runtimes(&system).unwrap(), Vec::<String>::new());

        let runtime = pe_with_imports(&[
            "KERNEL32.dll",
            "VCRUNTIME140.dll",
            "api-ms-win-crt-heap-l1-1-0.dll",
        ]);
        let problems = needed_c_runtimes(&runtime).unwrap();
        assert_eq!(problems.len(), 2, "{problems:?}");
        assert!(problems[0].contains("VCRUNTIME140.dll"));
        for length in 0..runtime.len() {
            let _ = needed_c_runtimes(&runtime[..length]);
        }
    }

    #[test]
    fn exactly_ps_get_api_passes_and_anything_else_fails() {
        let own = |names: &[&str]| {
            names
                .iter()
                .map(|name| (*name).to_owned())
                .collect::<Vec<_>>()
        };

        assert!(check_symbols(&own(&["ps_get_api"])).is_ok());
        assert!(check_symbols(&own(&["ps_get_api", "ps_get_api"])).is_ok());
        assert!(check_symbols(&own(&["ps_get_api", "_init", "_fini", "_end"])).is_ok());

        let extra =
            check_symbols(&own(&["ps_get_api", "ps_other", "psr_abi_version"])).unwrap_err();
        assert!(extra.contains("ps_other, psr_abi_version"), "{extra}");

        let missing = check_symbols(&own(&["ps_other"])).unwrap_err();
        assert!(missing.contains("`ps_get_api` is missing"), "{missing}");

        assert!(check_symbols(&[]).unwrap_err().contains("exports nothing"));
        assert!(
            check_symbols(&own(&["_init"]))
                .unwrap_err()
                .contains("exports nothing")
        );
    }

    #[test]
    fn formats_are_recognized_by_their_magic() {
        assert_eq!(detect_format(b"\x7fELF\x02\x01"), Some(Format::Elf));
        assert_eq!(
            detect_format(&[0xcf, 0xfa, 0xed, 0xfe, 7, 0]),
            Some(Format::MachO)
        );
        assert_eq!(
            detect_format(&[0xca, 0xfe, 0xba, 0xbe]),
            Some(Format::MachO)
        );
        assert_eq!(detect_format(b"MZ\x90\x00"), Some(Format::Pe));
        assert_eq!(detect_format(b"!<arch>\n"), None);
        assert_eq!(detect_format(b"MZ"), None);
    }
}

//! What a shared object of Linux or Android asks of the system that loads it (spec 26 FR-NAT-121, FR-NAT-122): the libraries and symbol
//! versions it needs and the alignment of its segments. It is read from what the loader reads, the program headers and the dynamic table,
//! so a file without section headers is checked too.

/// The newest version of the GNU C library whose symbols a library may need.
pub const GLIBC: (u32, u32) = (2, 17);

/// The least alignment of a segment on Android, whose pages may have 16 KB.
pub const PAGE: u64 = 0x4000;

const PT_LOAD: u64 = 1;
const PT_DYNAMIC: u64 = 2;
const PT_NOTE: u64 = 4;
const DT_NEEDED: u64 = 1;
const DT_HASH: u64 = 4;
const DT_STRTAB: u64 = 5;
const DT_SYMTAB: u64 = 6;
const DT_GNU_HASH: u64 = 0x6fff_fef5;
const DT_VERNEED: u64 = 0x6fff_fffe;
const DT_VERNEEDNUM: u64 = 0x6fff_ffff;
const NT_GNU_BUILD_ID: u64 = 3;

/// The facts about a shared object that the checks need.
#[derive(Debug, Default, PartialEq, Eq)]
pub struct Elf {
    /// The alignments of the segments that are loaded.
    pub alignments: Vec<u64>,
    /// The names of the libraries that are loaded with it.
    pub needed: Vec<String>,
    /// The library and the name of each version of a symbol that it needs.
    pub versions: Vec<(String, String)>,
    /// The names of the symbols that it defines for others.
    pub exports: Vec<String>,
    /// The build ID, which ties the file to its symbol file.
    pub build_id: Option<String>,
}

struct Segment {
    kind: u64,
    offset: u64,
    address: u64,
    size: u64,
    alignment: u64,
}

/// The bytes of a little-endian file.
struct Reader<'a> {
    data: &'a [u8],
    is_64: bool,
}

impl Reader<'_> {
    fn number(&self, offset: u64, length: u64) -> Result<u64, String> {
        let bytes = usize::try_from(offset)
            .ok()
            .zip(
                offset
                    .checked_add(length)
                    .and_then(|end| usize::try_from(end).ok()),
            )
            .and_then(|(start, end)| self.data.get(start..end))
            .ok_or_else(|| format!("the ELF file ends before offset {offset:#x}"))?;
        Ok(bytes
            .iter()
            .rev()
            .fold(0, |value, &byte| (value << 8) | u64::from(byte)))
    }

    /// An address or a size, which is as wide as the file says.
    fn word(&self, offset: u64) -> Result<u64, String> {
        self.number(offset, if self.is_64 { 8 } else { 4 })
    }

    fn text(&self, offset: u64) -> Result<String, String> {
        let tail = usize::try_from(offset)
            .ok()
            .and_then(|start| self.data.get(start..))
            .ok_or("a name is outside of the ELF file")?;
        let bytes = tail.split(|&byte| byte == 0).next().unwrap_or_default();
        Ok(String::from_utf8_lossy(bytes).into_owned())
    }

    fn segments(&self) -> Result<Vec<Segment>, String> {
        let (table, size, count) = if self.is_64 {
            (32, 54, 56)
        } else {
            (28, 42, 44)
        };
        let table = self.word(table)?;
        let size = self.number(size, 2)?;
        let count = self.number(count, 2)?;
        (0..count)
            .map(|index| {
                let at = table.saturating_add(index * size);
                let [offset, address, length, alignment] = if self.is_64 {
                    [8, 16, 32, 48]
                } else {
                    [4, 8, 16, 28]
                };
                Ok(Segment {
                    kind: self.number(at, 4)?,
                    offset: self.word(at + offset)?,
                    address: self.word(at + address)?,
                    size: self.word(at + length)?,
                    alignment: self.word(at + alignment)?,
                })
            })
            .collect()
    }

    /// The number of the dynamic symbols, which only the hash tables tell. That for GNU has the defined symbols alone, at the end.
    fn symbols(&self, hash: Option<u64>, gnu_hash: Option<u64>) -> Result<u64, String> {
        if let Some(table) = hash {
            return self.number(table + 4, 4);
        }
        let Some(table) = gnu_hash else {
            return Ok(0);
        };
        let buckets = self.number(table, 4)?;
        let first = self.number(table + 4, 4)?;
        let filter = self.number(table + 8, 4)? * if self.is_64 { 8 } else { 4 };
        let buckets_at = table + 16 + filter;
        let chains_at = buckets_at + buckets * 4;
        let mut last = 0;
        for bucket in 0..buckets {
            last = last.max(self.number(buckets_at + bucket * 4, 4)?);
        }
        if last < first {
            return Ok(first);
        }
        // The lowest bit marks the end of a chain.
        while self.number(chains_at + (last - first) * 4, 4)? & 1 == 0 {
            last += 1;
        }
        Ok(last + 1)
    }

    /// The name of a symbol that is defined here and seen by others.
    fn export(&self, symbols: u64, names: u64, index: u64) -> Result<Option<String>, String> {
        let (size, info, section) = if self.is_64 { (24, 4, 6) } else { (16, 12, 14) };
        let at = symbols.saturating_add(index * size);
        let binding = self.number(at + info, 1)? >> 4;
        if !(1..=2).contains(&binding) || self.number(at + section, 2)? == 0 {
            return Ok(None);
        }
        self.text(names.saturating_add(self.number(at, 4)?))
            .map(Some)
    }

    /// The build ID in a segment of notes.
    fn build_id(&self, segment: &Segment) -> Result<Option<String>, String> {
        let end = segment.offset.saturating_add(segment.size);
        let mut at = segment.offset;
        while at + 12 <= end {
            let name = self.number(at, 4)?;
            let length = self.number(at + 4, 4)?;
            let kind = self.number(at + 8, 4)?;
            let content = at + 12 + name.next_multiple_of(4);
            if kind == NT_GNU_BUILD_ID && name == 4 && self.text(at + 12)? == "GNU" {
                let bytes = (0..length)
                    .map(|index| Ok(format!("{:02x}", self.number(content + index, 1)?)))
                    .collect::<Result<String, String>>()?;
                return Ok(Some(bytes));
            }
            at = content + length.next_multiple_of(4);
        }
        Ok(None)
    }
}

/// Reads a shared object.
///
/// # Errors
///
/// Returns a message when the data is no little-endian ELF file or points outside of itself.
pub fn read(data: &[u8]) -> Result<Elf, String> {
    let is_64 = match data.get(..6) {
        Some([0x7f, b'E', b'L', b'F', 2, 1]) => true,
        Some([0x7f, b'E', b'L', b'F', 1, 1]) => false,
        _ => return Err("not a little-endian ELF file".into()),
    };
    let reader = Reader { data, is_64 };
    let segments = reader.segments()?;
    let mut elf = Elf::default();
    let place = |address: u64| {
        segments
            .iter()
            .filter(|segment| segment.kind == PT_LOAD)
            .find_map(|segment| {
                let within = address.checked_sub(segment.address)?;
                (within < segment.size).then(|| segment.offset + within)
            })
            .ok_or_else(|| format!("address {address:#x} is in no segment"))
    };
    for segment in &segments {
        match segment.kind {
            PT_LOAD => elf.alignments.push(segment.alignment),
            PT_NOTE if elf.build_id.is_none() => elf.build_id = reader.build_id(segment)?,
            _ => {}
        }
    }
    let Some(dynamic) = segments.iter().find(|segment| segment.kind == PT_DYNAMIC) else {
        return Ok(elf);
    };

    let width = if is_64 { 8 } else { 4 };
    let mut entries = Vec::new();
    for index in 0..dynamic.size / (2 * width) {
        let at = dynamic.offset.saturating_add(index * 2 * width);
        let tag = reader.word(at)?;
        if tag == 0 {
            break;
        }
        entries.push((tag, reader.word(at + width)?));
    }
    let value = |wanted: u64| {
        entries
            .iter()
            .find(|(tag, _)| *tag == wanted)
            .map(|(_, value)| *value)
    };
    let Some(names) = value(DT_STRTAB) else {
        return Ok(elf);
    };
    let names = place(names)?;
    for (_, name) in entries.iter().filter(|(tag, _)| *tag == DT_NEEDED) {
        elf.needed.push(reader.text(names.saturating_add(*name))?);
    }
    if let Some(table) = value(DT_SYMTAB) {
        let table = place(table)?;
        let hash = value(DT_HASH).map(place).transpose()?;
        let gnu_hash = value(DT_GNU_HASH).map(place).transpose()?;
        for index in 0..reader.symbols(hash, gnu_hash)? {
            elf.exports.extend(reader.export(table, names, index)?);
        }
    }
    if let Some(table) = value(DT_VERNEED) {
        let mut at = place(table)?;
        for _ in 0..value(DT_VERNEEDNUM).unwrap_or(0) {
            let library = reader.text(names.saturating_add(reader.number(at + 4, 4)?))?;
            let mut version = at + reader.number(at + 8, 4)?;
            for _ in 0..reader.number(at + 2, 2)? {
                let name = reader.text(names.saturating_add(reader.number(version + 8, 4)?))?;
                elf.versions.push((library.clone(), name));
                version += reader.number(version + 12, 4)?;
            }
            at += reader.number(at + 12, 4)?;
        }
    }
    Ok(elf)
}

/// A message for each symbol version of the GNU C library that is newer than [`GLIBC`].
#[must_use]
pub fn too_new_for_glibc(elf: &Elf) -> Vec<String> {
    let is_old = |version: &str| {
        let mut parts = version.split('.').map(str::parse::<u32>);
        match (parts.next(), parts.next()) {
            (Some(Ok(major)), Some(Ok(minor))) => (major, minor) <= GLIBC,
            _ => false,
        }
    };
    elf.versions
        .iter()
        .filter(|(_, name)| {
            name.strip_prefix("GLIBC_")
                .is_some_and(|version| !is_old(version))
        })
        .map(|(library, name)| {
            format!(
                "it needs {name} of {library}; the newest allowed is GLIBC_{}.{} (FR-NAT-121)",
                GLIBC.0, GLIBC.1
            )
        })
        .collect()
}

/// A message for each library besides the C library that is loaded with an object for musl. The file of the C library is `libc.so` for the
/// toolchains that build for musl elsewhere and `libc.musl-<arch>.so.1` on Alpine; its loader takes both names for itself.
#[must_use]
pub fn needed_with_musl(elf: &Elf) -> Vec<String> {
    elf.needed
        .iter()
        .filter(|name| *name != "libc.so" && !name.starts_with("libc.musl-"))
        .map(|name| {
            format!("it needs {name}, but may need the C library of musl only (FR-NAT-121)")
        })
        .collect()
}

/// A message for each segment that does not begin on a page of 16 KB.
#[must_use]
pub fn too_small_for_android(elf: &Elf) -> Vec<String> {
    elf.alignments
        .iter()
        .filter(|&&alignment| alignment < PAGE)
        .map(|alignment| {
            format!("a segment is aligned to {alignment:#x}, below {PAGE:#x} (FR-NAT-122)")
        })
        .collect()
}

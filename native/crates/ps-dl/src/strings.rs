//! `STRING_INDEX` and `STRING_BYTES` (docs/formats/psdl.md section 5.3).
//!
//! The core draws no text, so a string is validated and dropped. Only the strings that a field names are validated, once
//! each, and their distinct byte ranges may not hold more bytes than `STRING_BYTES`: overlapping ranges would otherwise
//! make a small file cost quadratic time.

use crate::alloc::Memory;
use crate::error::{Error, ErrorKind};
use crate::header::{Layout, Section, SectionKind};
use crate::reader::Reader;

/// The string table and which of its entries the fields name.
pub(crate) struct Strings<'a> {
    index: Section<'a>,
    bytes: Section<'a>,
    named: Vec<bool>,
}

impl<'a> Strings<'a> {
    pub(crate) fn read(layout: &Layout<'a>, memory: &mut Memory) -> Result<Self, Error> {
        let index = layout.section(SectionKind::StringIndex);
        let bytes = layout.section(SectionKind::StringBytes);
        for record in index.iter() {
            let record = record?;
            let end = u64::from(record.u32(0)?).saturating_add(u64::from(record.u32(4)?));
            if end > u64::from(bytes.count) {
                return Err(record.malformed(0, "the string runs past the end of STRING_BYTES"));
            }
        }
        Ok(Self {
            index,
            bytes,
            named: memory.filled(index.count, false, &index)?,
        })
    }

    /// Notes that the field at `at` names a string.
    pub(crate) fn required(&mut self, record: &Reader<'_>, at: usize) -> Result<(), Error> {
        let string = record.index(at, self.index.count)?;
        if let Some(named) = usize::try_from(string)
            .ok()
            .and_then(|string| self.named.get_mut(string))
        {
            *named = true;
        }
        Ok(())
    }

    /// Notes that the field at `at` names a string or is NONE.
    pub(crate) fn optional(&mut self, record: &Reader<'_>, at: usize) -> Result<(), Error> {
        match record.optional_index(at, self.index.count)? {
            Some(_) => self.required(record, at),
            None => Ok(()),
        }
    }

    /// Notes that the field at `at` names a string by its index plus 1, or none with 0. Returns whether it names one.
    pub(crate) fn plus_one(&mut self, record: &Reader<'_>, at: usize) -> Result<bool, Error> {
        let Some(string) = record.u32(at)?.checked_sub(1) else {
            return Ok(false);
        };
        let named = usize::try_from(string)
            .ok()
            .and_then(|string| self.named.get_mut(string))
            .ok_or_else(|| record.malformed(at, "the index names no entry of its table"))?;
        *named = true;
        Ok(true)
    }

    /// Validates every string that a field named.
    pub(crate) fn finish(self, memory: &mut Memory) -> Result<(), Error> {
        let mut ranges = memory.vec(self.index.count, &self.index)?;
        for (record, named) in self.index.iter().zip(&self.named) {
            let record = record?;
            if *named {
                ranges.push((record.u32(0)?, record.u32(4)?));
            }
        }
        ranges.sort_unstable();
        ranges.dedup();
        let total = ranges.iter().fold(0_u64, |sum, (_, length)| {
            sum.saturating_add(u64::from(*length))
        });
        if total > u64::from(self.bytes.count) {
            return Err(Error::new(
                ErrorKind::Limit,
                self.index.place(),
                self.index.offset,
                "the strings that the fields use overlap so much that they hold more bytes than STRING_BYTES",
            ));
        }
        for (first, length) in ranges {
            let text = usize::try_from(first)
                .ok()
                .zip(usize::try_from(length).ok())
                .and_then(|(first, length)| {
                    self.bytes.records.get(first..first.checked_add(length)?)
                })
                .unwrap_or_default();
            if let Err(error) = core::str::from_utf8(text) {
                let at = u64::try_from(error.valid_up_to()).unwrap_or(u64::MAX);
                return Err(Error::new(
                    ErrorKind::Decode,
                    self.bytes.place(),
                    self.bytes.record_offset(first).saturating_add(at),
                    "the string is not well-formed UTF-8",
                ));
            }
        }
        Ok(())
    }
}

//! `LINKS`, `TAGS` and `ELEMENTS` (docs/formats/psdl.md section 5.10).
//!
//! They have no effect on pixels, so the records are validated and dropped. The associated content of a tag is in optional
//! sections, which this decoder skips.

use crate::error::Error;
use crate::header::{Layout, SectionKind};
use crate::strings::Strings;

pub(crate) fn check(layout: &Layout<'_>, strings: &mut Strings<'_>) -> Result<(), Error> {
    const RESERVED: &str = "a reserved field is not 0";
    const UNUSED: &str = "a field that the record does not use is not 0";

    for record in layout.section(SectionKind::Links).iter() {
        let record = record?;
        let kind = record.member_up_to(0, 3, "the value is not a known LinkKind")?;
        record.zero(2, 2, RESERVED)?;
        record.zero(12, 4, RESERVED)?;
        if kind == 2 {
            record.member_up_to(1, 4, "the value is not a known NamedAction")?;
        } else {
            record.zero(1, 1, UNUSED)?;
        }
        match kind {
            0 | 3 => strings.required(&record, 4)?,
            1 => {
                record.int31(4)?;
            }
            _ => record.zero(4, 4, UNUSED)?,
        }
        if kind == 3 {
            strings.optional(&record, 8)?;
        } else {
            record.zero(8, 4, UNUSED)?;
        }
    }

    for record in layout.section(SectionKind::Tags).iter() {
        let record = record?;
        record.member_up_to(0, 24, "the value is not a known StructureRole")?;
        record.zero(1, 1, RESERVED)?;
        let flags = record.u16(2)?;
        if flags & !3 != 0 {
            return Err(record.unknown(2, "a tag flag that is not defined is set"));
        }
        for text in [4, 8, 12, 16] {
            strings.optional(&record, text)?;
        }
        if flags & 1 == 0 {
            record.zero(20, 16, UNUSED)?;
        } else {
            record.sized_rect(20, "the bounding box is not finite or has a negative size")?;
        }
        if flags & 2 == 0 {
            record.zero(36, 4, UNUSED)?;
        }
    }

    for record in layout.section(SectionKind::Elements).iter() {
        strings.required(&record?, 0)?;
    }
    Ok(())
}

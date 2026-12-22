//! Bounds-checked little-endian reads and the field checks of docs/formats/psdl.md section 3.
//!
//! A [`Reader`] is a window of the file (a record, a table entry or a command payload) that knows its absolute offset, so
//! every failed check names the byte it is about. Reads go through `get` and `from_le_bytes` only: no `unsafe`, no indexing.

use crate::error::{Error, ErrorKind, Place};
use crate::header::KNOWN_MINOR;
use crate::model::{Color, Matrix, Point, Rect};

/// The index value that means "no entry" (section 3.1).
pub(crate) const NONE: u32 = u32::MAX;

/// An enumeration of section 3.3.
pub(crate) trait WireEnum: Sized {
    /// The text of the error for a value that is not a member.
    const UNKNOWN: &'static str;
    /// The member with a numeric value.
    fn from_wire(value: u8) -> Option<Self>;
}

/// Declares an enumeration with the numeric values of the format.
macro_rules! wire_enum {
    ($(#[$meta:meta])* $name:ident { $($(#[$member_meta:meta])* $member:ident = $value:literal),+ $(,)? }) => {
        $(#[$meta])*
        #[derive(Debug, Clone, Copy, PartialEq, Eq)]
        #[repr(u8)]
        pub enum $name {
            $($(#[$member_meta])* $member = $value),+
        }

        impl $name {
            /// The numeric value in the file.
            #[must_use]
            pub const fn value(self) -> u8 {
                self as u8
            }
        }

        impl $crate::reader::WireEnum for $name {
            const UNKNOWN: &'static str = concat!("the value is not a known ", stringify!($name));

            fn from_wire(value: u8) -> Option<Self> {
                match value {
                    $($value => Some(Self::$member),)+
                    _ => None,
                }
            }
        }
    };
}
pub(crate) use wire_enum;

/// A window of the file.
#[derive(Debug, Clone, Copy)]
pub(crate) struct Reader<'a> {
    bytes: &'a [u8],
    offset: u64,
    minor: u16,
    place: Place,
}

impl<'a> Reader<'a> {
    pub(crate) const fn new(bytes: &'a [u8], offset: u64, minor: u16, place: Place) -> Self {
        Self {
            bytes,
            offset,
            minor,
            place,
        }
    }

    pub(crate) const fn place(&self) -> Place {
        self.place
    }

    /// The absolute offset of the field at `at`.
    pub(crate) fn position(&self, at: usize) -> u64 {
        self.offset
            .saturating_add(u64::try_from(at).unwrap_or(u64::MAX))
    }

    /// The error for a field that violates the format.
    pub(crate) fn malformed(&self, at: usize, what: &'static str) -> Error {
        Error::new(ErrorKind::Decode, self.place, self.position(at), what)
    }

    /// The error for a value this decoder does not know: a newer minor version may define it, the file's own does not.
    pub(crate) fn unknown(&self, at: usize, what: &'static str) -> Error {
        Error::new(
            unknown_kind(self.minor),
            self.place,
            self.position(at),
            what,
        )
    }

    pub(crate) fn slice(&self, at: usize, length: usize) -> Result<&'a [u8], Error> {
        at.checked_add(length)
            .and_then(|end| self.bytes.get(at..end))
            .ok_or_else(|| self.malformed(at, "a field runs past the end of its data"))
    }

    fn array<const N: usize>(&self, at: usize) -> Result<[u8; N], Error> {
        self.bytes
            .get(at..)
            .and_then(|rest| rest.first_chunk::<N>())
            .copied()
            .ok_or_else(|| self.malformed(at, "a field runs past the end of its data"))
    }

    pub(crate) fn u8(&self, at: usize) -> Result<u8, Error> {
        self.array::<1>(at).map(|[value]| value)
    }

    pub(crate) fn u16(&self, at: usize) -> Result<u16, Error> {
        self.array(at).map(u16::from_le_bytes)
    }

    pub(crate) fn u32(&self, at: usize) -> Result<u32, Error> {
        self.array(at).map(u32::from_le_bytes)
    }

    pub(crate) fn u64(&self, at: usize) -> Result<u64, Error> {
        self.array(at).map(u64::from_le_bytes)
    }

    /// A finite `f32`; `-0` is kept.
    pub(crate) fn f32(&self, at: usize, what: &'static str) -> Result<f32, Error> {
        let value = self.array(at).map(f32::from_le_bytes)?;
        if value.is_finite() {
            Ok(value)
        } else {
            Err(self.malformed(at, what))
        }
    }

    /// A finite `f32` that `valid` accepts.
    pub(crate) fn f32_where(
        &self,
        at: usize,
        what: &'static str,
        valid: impl FnOnce(f32) -> bool,
    ) -> Result<f32, Error> {
        let value = self.f32(at, what)?;
        if valid(value) {
            Ok(value)
        } else {
            Err(self.malformed(at, what))
        }
    }

    pub(crate) fn non_negative(&self, at: usize, what: &'static str) -> Result<f32, Error> {
        self.f32_where(at, what, |value| value >= 0.0)
    }

    pub(crate) fn positive(&self, at: usize, what: &'static str) -> Result<f32, Error> {
        self.f32_where(at, what, |value| value > 0.0)
    }

    pub(crate) fn non_zero(&self, at: usize, what: &'static str) -> Result<f32, Error> {
        self.f32_where(at, what, |value| value != 0.0)
    }

    /// A number in [0, 1].
    pub(crate) fn unit(&self, at: usize, what: &'static str) -> Result<f32, Error> {
        self.f32_where(at, what, |value| (0.0..=1.0).contains(&value))
    }

    /// A number in [-1, 1].
    pub(crate) fn signed_unit(&self, at: usize, what: &'static str) -> Result<f32, Error> {
        self.f32_where(at, what, |value| (-1.0..=1.0).contains(&value))
    }

    /// A byte that is 0 or 1.
    pub(crate) fn flag(&self, at: usize) -> Result<bool, Error> {
        match self.u8(at)? {
            0 => Ok(false),
            1 => Ok(true),
            _ => Err(self.malformed(at, "a bool is neither 0 nor 1")),
        }
    }

    pub(crate) fn member<T: WireEnum>(&self, at: usize) -> Result<T, Error> {
        T::from_wire(self.u8(at)?).ok_or_else(|| self.unknown(at, T::UNKNOWN))
    }

    /// An enumeration byte whose members this decoder does not model: 0 to `max`.
    pub(crate) fn member_up_to(&self, at: usize, max: u8, what: &'static str) -> Result<u8, Error> {
        let value = self.u8(at)?;
        if value <= max {
            Ok(value)
        } else {
            Err(self.unknown(at, what))
        }
    }

    /// Requires reserved or unused bytes to be 0.
    pub(crate) fn zero(&self, at: usize, length: usize, what: &'static str) -> Result<(), Error> {
        match first_non_zero(self.slice(at, length)?) {
            Some(index) => Err(self.malformed(at.saturating_add(index), what)),
            None => Ok(()),
        }
    }

    /// A `u32` of at most 2147483647.
    pub(crate) fn int31(&self, at: usize) -> Result<u32, Error> {
        let value = self.u32(at)?;
        if i32::try_from(value).is_ok() {
            Ok(value)
        } else {
            Err(self.malformed(at, "the value is above 2147483647"))
        }
    }

    /// An index that must name one of `count` entries.
    pub(crate) fn index(&self, at: usize, count: u32) -> Result<u32, Error> {
        let value = self.u32(at)?;
        if value < count {
            Ok(value)
        } else if value == NONE {
            Err(self.malformed(at, "the index is NONE, which this field does not allow"))
        } else {
            Err(self.malformed(at, "the index names no entry of its table"))
        }
    }

    /// An index that names one of `count` entries or is NONE.
    pub(crate) fn optional_index(&self, at: usize, count: u32) -> Result<Option<u32>, Error> {
        if self.u32(at)? == NONE {
            Ok(None)
        } else {
            self.index(at, count).map(Some)
        }
    }

    fn floats<const N: usize>(&self, at: usize, what: &'static str) -> Result<[f32; N], Error> {
        let mut values = [0.0; N];
        for (value, step) in values.iter_mut().zip((0_usize..).step_by(4)) {
            *value = self.f32(at.saturating_add(step), what)?;
        }
        Ok(values)
    }

    pub(crate) fn point(&self, at: usize, what: &'static str) -> Result<Point, Error> {
        self.floats(at, what)
    }

    pub(crate) fn rect(&self, at: usize, what: &'static str) -> Result<Rect, Error> {
        self.floats(at, what)
    }

    /// A rect whose width and height are at least 0.
    pub(crate) fn sized_rect(&self, at: usize, what: &'static str) -> Result<Rect, Error> {
        let rect = self.rect(at, what)?;
        let [_, _, width, height] = rect;
        if width >= 0.0 && height >= 0.0 {
            Ok(rect)
        } else {
            Err(self.malformed(at.saturating_add(8), what))
        }
    }

    /// A rect whose width and height are greater than 0.
    pub(crate) fn positive_rect(&self, at: usize, what: &'static str) -> Result<Rect, Error> {
        let rect = self.rect(at, what)?;
        let [_, _, width, height] = rect;
        if width > 0.0 && height > 0.0 {
            Ok(rect)
        } else {
            Err(self.malformed(at.saturating_add(8), what))
        }
    }

    /// A color with finite components.
    pub(crate) fn color(&self, at: usize, what: &'static str) -> Result<Color, Error> {
        self.floats(at, what)
    }

    /// A color with finite components and an alpha in [0, 1], as the effects require.
    pub(crate) fn effect_color(&self, at: usize, what: &'static str) -> Result<Color, Error> {
        let color = self.color(at, what)?;
        self.unit(at.saturating_add(12), what)?;
        Ok(color)
    }

    pub(crate) fn matrix(&self, at: usize, what: &'static str) -> Result<Matrix, Error> {
        self.floats(at, what)
    }
}

/// The class of a value that this decoder does not know in a file of `minor` (section 11).
pub(crate) const fn unknown_kind(minor: u16) -> ErrorKind {
    if minor > KNOWN_MINOR {
        ErrorKind::Unsupported
    } else {
        ErrorKind::Decode
    }
}

/// The index of the first byte that is not 0.
pub(crate) fn first_non_zero(bytes: &[u8]) -> Option<usize> {
    bytes.iter().position(|byte| *byte != 0)
}

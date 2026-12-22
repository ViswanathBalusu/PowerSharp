//! The glyph outlines that a context got from `get_glyph_outline` (spec 26 FR-NAT-028, T26.03.03).
//!
//! An outline ID is the index of a record of `GLYPH_OUTLINES`, so it means something only together with its display list.
//! The cache therefore files outlines under the identity of the list ([`PsDisplayList::identity`]), which stays unique as
//! long as the cache refers to it, even when the list is released and another one gets its address.
//!
//! The outlines count toward the memory budget of the context. They are discarded, all of them,
//!
//! - when a list they belong to was released, at the next prefetch;
//! - when the new outlines of a page or the page's display list do not fit in the budget. The prefetch then starts over
//!   with an empty cache, so the callback may be asked twice for an outline of that page. Nothing is discarded while a page
//!   is drawn.
//!
//! The managed encoder of PSDL 1.0 embeds every outline, so with it the cache stays empty.

use core::mem::size_of;
use core::ptr;
use std::sync::{Arc, Weak};

use ps_raster::Budget;

use crate::callbacks::Callbacks;
use crate::display_list::PsDisplayList;
use crate::error::Error;
use crate::limits;
use crate::path_sink::{Outline, PsPathSink, Refusal};

const WHAT: &str = "glyph outlines";

#[derive(Debug)]
struct Entry {
    /// The index of the list in `lists` and the outline ID; the entries are sorted by it.
    key: (usize, u32),
    outline: Outline,
}

/// The outlines of one context.
#[derive(Debug, Default)]
pub struct GlyphCache {
    lists: Vec<Weak<()>>,
    entries: Vec<Entry>,
    paid: u64,
}

impl GlyphCache {
    /// An empty cache.
    #[must_use]
    pub const fn new() -> Self {
        Self {
            lists: Vec::new(),
            entries: Vec::new(),
            paid: 0,
        }
    }

    /// The number of outlines.
    #[must_use]
    pub const fn len(&self) -> usize {
        self.entries.len()
    }

    /// Whether the cache holds nothing.
    #[must_use]
    pub const fn is_empty(&self) -> bool {
        self.entries.is_empty()
    }

    /// An outline that [`GlyphCache::prefetch`] obtained.
    #[must_use]
    pub fn get(&self, list: &PsDisplayList, outline: u32) -> Option<&Outline> {
        let list = self.position(list)?;
        let index = self.find((list, outline))?;
        self.entries.get(index).map(|entry| &entry.outline)
    }

    /// Discards every outline and returns their memory to the budget; whether there was any.
    pub fn clear(&mut self, budget: &Budget) -> bool {
        let had_outlines = !self.is_empty();
        self.lists.clear();
        self.entries = Vec::new();
        budget.release(core::mem::take(&mut self.paid));
        had_outlines
    }

    /// Makes sure that the cache has the given outlines of a list, whose IDs ascend.
    ///
    /// # Errors
    ///
    /// `PS_ERR_CALLBACK` when `get_glyph_outline` fails or delivers an invalid outline, `PS_ERR_CANCELLED`, and
    /// `PS_ERR_LIMIT` or `PS_ERR_OUT_OF_MEMORY` when the outlines of this page alone cannot be held.
    pub fn prefetch(
        &mut self,
        list: &PsDisplayList,
        outlines: &[u32],
        callbacks: &Callbacks,
        sink: &PsPathSink,
        budget: &Budget,
    ) -> Result<(), Error> {
        if self.lists.iter().any(|list| list.strong_count() == 0) {
            self.clear(budget);
        }
        if outlines.is_empty() {
            return Ok(());
        }
        let had_outlines = !self.is_empty();
        match self.request(list, outlines, callbacks, sink, budget) {
            Err(Error::Limit(_)) if had_outlines => {
                self.clear(budget);
                self.request(list, outlines, callbacks, sink, budget)
            }
            result => result,
        }
    }

    fn position(&self, list: &PsDisplayList) -> Option<usize> {
        self.lists
            .iter()
            .position(|known| ptr::eq(known.as_ptr(), Arc::as_ptr(list.identity())))
    }

    fn find(&self, key: (usize, u32)) -> Option<usize> {
        self.entries
            .binary_search_by_key(&key, |entry| entry.key)
            .ok()
    }

    fn request(
        &mut self,
        list: &PsDisplayList,
        outlines: &[u32],
        callbacks: &Callbacks,
        sink: &PsPathSink,
        budget: &Budget,
    ) -> Result<(), Error> {
        let position = match self.position(list) {
            Some(position) => position,
            None => {
                self.lists.try_reserve(1).map_err(|_| out_of_memory())?;
                self.lists.push(Arc::downgrade(list.identity()));
                self.lists.len().saturating_sub(1)
            }
        };
        let mut added = Vec::new();
        let mut result = Ok(());
        for &id in outlines {
            let key = (position, id);
            if self.find(key).is_none() {
                result = self.fetch(key, callbacks, sink, budget, &mut added);
                if result.is_err() {
                    break;
                }
            }
        }
        // What was delivered before a failure is as good as after a success.
        let room = self.entries.try_reserve(added.len());
        if room.is_err() {
            self.clear(budget);
            return Err(out_of_memory());
        }
        self.entries.append(&mut added);
        self.entries.sort_unstable_by_key(|entry| entry.key);
        result
    }

    /// Requests one outline.
    fn fetch(
        &mut self,
        key: (usize, u32),
        callbacks: &Callbacks,
        sink: &PsPathSink,
        budget: &Budget,
        added: &mut Vec<Entry>,
    ) -> Result<(), Error> {
        let (_, id) = key;
        let used = budget.used();
        callbacks.cancel().check()?;
        sink.begin(budget.limit().saturating_sub(used));
        let delivered = callbacks.deliver_glyph_outline(id, sink);
        let outline = sink.finish();
        delivered?;
        callbacks.cancel().check()?;
        let outline = outline.map_err(|refusal| match refusal {
            Refusal::Invalid(why) => {
                Error::callback(format!("get_glyph_outline: outline {id}: {why}"))
            }
            Refusal::TooLarge(bytes) => limits::limit_error(
                limits::TOKEN_MEMORY_BUDGET,
                used.saturating_add(bytes),
                budget.limit(),
                WHAT,
            ),
            Refusal::OutOfMemory => out_of_memory(),
        })?;
        added.try_reserve(1).map_err(|_| out_of_memory())?;
        let bytes = u64::try_from(size_of::<Entry>())
            .unwrap_or(u64::MAX)
            .saturating_add(outline.memory_bytes());
        budget
            .reserve(bytes)
            .map_err(|error| limits::budget_error(error, WHAT))?;
        self.paid = self.paid.saturating_add(bytes);
        added.push(Entry { key, outline });
        Ok(())
    }
}

fn out_of_memory() -> Error {
    Error::out_of_memory("could not allocate memory (glyph outlines)")
}

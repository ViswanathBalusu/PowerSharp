<script lang="ts">
  import { tick, untrack } from 'svelte';
  import type { Outline, OutlineSlide } from '../api/types';
  import { announcer } from '../shell/announcer.svelte';
  import Icon from '../shell/Icon.svelte';
  import { count } from '../shell/words';
  import { bulletLists, bulletsToText, fromDraft, kindName, moveSlide, removeSlide, slideCount, textToBullets, toDraft } from './outlineEdit';

  let {
    outline,
    replacedSlides,
    explanation,
    disabled,
    onrespond,
  }: { outline: Outline; replacedSlides: number; explanation: string | null; disabled: boolean; onrespond: (response: unknown) => void } = $props();

  const id = $props.id();
  // The review works on a copy of the plan that was sent; a plan that is sent anew comes with a new component.
  const original = untrack(() => toDraft(outline));
  let draft = $state(untrack(() => toDraft(outline)));
  let comment = $state('');
  let isDeclining = $state(false);
  let list = $state<HTMLElement>();

  const total = $derived(slideCount(draft));
  const order = $derived(draft.flatMap((group) => group.slides.map((item) => item.key)));
  const isEdited = $derived(JSON.stringify(fromDraft(outline, $state.snapshot(draft))) !== JSON.stringify(fromDraft(outline, original)));

  async function focus(key: number | undefined, control: string): Promise<void> {
    await tick();
    const row = list?.querySelector(`[data-key="${key}"]`);
    // At an end of the list the button for that direction is off, so the other one takes the focus.
    const target = [control, 'up', 'down', 'title'].map((name) => row?.querySelector<HTMLElement>(`[data-control="${name}"]:not(:disabled)`)).find((element) => element !== null && element !== undefined);
    target?.focus();
  }

  function move(key: number, direction: 1 | -1): void {
    if (!moveSlide(draft, key, direction)) return;
    announcer.say(`Slide ${order.indexOf(key) + 1} of ${total}.`);
    void focus(key, direction > 0 ? 'down' : 'up');
  }

  function remove(key: number): void {
    const at = order.indexOf(key);
    removeSlide(draft, key);
    announcer.say(`Removed. ${count(total, 'slide')} left.`);
    void focus(order[Math.min(at, order.length - 1)], 'remove');
  }

  function setBullets(owner: OutlineSlide['left'], text: string): void {
    if (owner !== null && owner !== undefined) owner.bullets = textToBullets(text);
  }

  /** Something to know about a slide that this review does not edit. */
  function rest(slide: OutlineSlide): string | null {
    if (typeof slide['subtitle'] === 'string' && slide['subtitle'] !== '') return slide['subtitle'];
    if (typeof slide['body'] === 'string' && slide['body'] !== '') return slide['body'];
    const chart = slide['chart'] as { series?: { name: string }[]; categories?: string[] } | null | undefined;
    if (chart) return `Chart of ${chart.series?.map((series) => series.name).join(', ') ?? 'data'}, ${count(chart.categories?.length ?? 0, 'category', 'categories')}`;
    const table = slide['table'] as { rows?: unknown[] } | null | undefined;
    if (table) return `Table with ${count(table.rows?.length ?? 0, 'row')}`;
    return null;
  }

  const respond = (approved: boolean) =>
    onrespond({
      approved,
      ...(comment.trim() === '' ? {} : { comment: comment.trim() }),
      ...(approved && isEdited ? { editedArgs: { outline: fromDraft(outline, $state.snapshot(draft)) } } : {}),
    });
</script>

{#if explanation !== null && explanation !== ''}<p>The agent says: “{explanation}”</p>{/if}
<p class="hint">
  Change the titles and points, and remove or move slides. Points that are further in stand below the one before.
  {#if replacedSlides > 0}<strong class="problem">This replaces the {count(replacedSlides, 'slide')} of the deck.</strong>{/if}
</p>

<div class="outline" bind:this={list}>
  {#each draft as group, g (g)}
    {#if group.name !== null}
      <div class="field">
        <label class="hint" for="{id}-section-{g}">Section</label>
        <input id="{id}-section-{g}" class="input" bind:value={group.name} {disabled} />
      </div>
    {/if}
    <ol>
      {#each group.slides as { key, slide } (key)}
        {@const number = order.indexOf(key) + 1}
        <li data-key={key}>
          <div class="head">
            <span class="number">{number}</span>
            <span class="hint kind">{kindName(slide)}</span>
            <button type="button" class="button plain icon" data-control="up" disabled={disabled || (g === 0 && number === 1)} aria-label="Move slide {number} up" onclick={() => move(key, -1)}><Icon name="up" /></button>
            <button type="button" class="button plain icon" data-control="down" disabled={disabled || (g === draft.length - 1 && number === total)} aria-label="Move slide {number} down" onclick={() => move(key, 1)}><Icon name="down" /></button>
            <button type="button" class="button plain icon" data-control="remove" disabled={disabled || total === 1} aria-label="Remove slide {number}" onclick={() => remove(key)}><Icon name="close" /></button>
          </div>
          <input class="input title" data-control="title" aria-label="Title of slide {number}" bind:value={() => slide.title ?? '', (value) => (slide.title = value)} {disabled} />
          {#each bulletLists(slide) as { heading, owner }, i (i)}
            {#if heading !== null}<span class="hint">{heading}</span>{/if}
            <textarea
              class="input"
              rows={Math.max(2, bulletsToText(owner.bullets).split('\n').length)}
              aria-label="Points of slide {number}{heading === null ? '' : `, ${heading}`}"
              value={untrack(() => bulletsToText(owner.bullets))}
              onchange={(event) => setBullets(owner, event.currentTarget.value)}
              {disabled}
            ></textarea>
          {/each}
          {#if rest(slide) !== null}<p class="hint">{rest(slide)}</p>{/if}
        </li>
      {/each}
    </ol>
  {/each}
</div>

{#if isDeclining}
  <div class="field">
    <label for="{id}-comment">What should be different? <span class="hint">(optional)</span></label>
    <textarea id="{id}-comment" class="input" rows="2" maxlength="2000" bind:value={comment} {@attach (node) => node.focus()}></textarea>
  </div>
  <div class="row">
    <button type="button" class="button danger main" {disabled} onclick={() => respond(false)}>Decline</button>
    <button type="button" class="button plain" {disabled} onclick={() => (isDeclining = false)}>Back</button>
  </div>
{:else}
  <div class="row">
    <button type="button" class="button main" {disabled} onclick={() => respond(true)}>{isEdited ? 'Build with my changes' : 'Build'} ({count(total, 'slide')})</button>
    <button type="button" class="button" {disabled} onclick={() => (isDeclining = true)}>Decline…</button>
  </div>
{/if}

<style>
  .outline,
  ol {
    display: grid;
    gap: var(--space-3);
  }

  li {
    display: grid;
    gap: var(--space-1);
    padding-block-end: var(--space-3);
    border-block-end: 1px solid var(--line);
  }

  .head {
    display: flex;
    align-items: center;
    gap: var(--space-1);
  }

  .number {
    min-inline-size: 1.5rem;
    font-weight: 650;
    font-variant-numeric: tabular-nums;
  }

  .kind {
    margin-inline-end: auto;
  }

  .title {
    font-weight: 600;
  }

  textarea {
    resize: vertical;
  }
</style>

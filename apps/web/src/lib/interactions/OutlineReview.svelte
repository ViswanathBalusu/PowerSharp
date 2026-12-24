<script lang="ts">
  import { tick, untrack } from 'svelte';
  import type { Outline, OutlineSlide } from '../api/types';
  import { list as inARow, t } from '../i18n/t';
  import { announcer } from '../shell/announcer.svelte';
  import Icon from '../shell/Icon.svelte';
  import { sortable, type Drop } from '../shell/sortable';
  import {
    addSlide,
    bulletLists,
    bulletsToText,
    columnsOf,
    fromDraft,
    hasSubtitle,
    kindOf,
    KINDS,
    kindsFor,
    moveSlide,
    order as orderOf,
    placeSlide,
    removeSlide,
    setKind,
    setText,
    slideCount,
    textToBullets,
    toDraft,
    type Kind,
  } from './outlineModel';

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
  let over = $state.raw<Drop | null>(null);

  const total = $derived(slideCount(draft));
  const order = $derived(orderOf(draft));
  const isEdited = $derived(JSON.stringify(fromDraft(outline, $state.snapshot(draft))) !== JSON.stringify(fromDraft(outline, original)));

  const rows = (): HTMLElement[] => [...(list?.querySelectorAll<HTMLElement>('[data-key]') ?? [])];

  async function focus(key: number | undefined, control: string): Promise<void> {
    await tick();
    const row = list?.querySelector(`[data-key="${key}"]`);
    // At an end of the list the button for that direction is off, so the other one takes the focus.
    const target = [control, 'up', 'down', 'title'].map((name) => row?.querySelector<HTMLElement>(`[data-control="${name}"]:not(:disabled)`)).find((element) => element !== null && element !== undefined);
    target?.focus();
  }

  const sayPlace = (key: number) => announcer.say(t('outline.moved', { number: order.indexOf(key) + 1, count: total }));

  function move(key: number, direction: 1 | -1): void {
    if (!moveSlide(draft, key, direction)) return;
    sayPlace(key);
    void focus(key, direction > 0 ? 'down' : 'up');
  }

  function drop(from: number, { index, isAfter }: Drop): void {
    const key = order[from]!;
    if (placeSlide(draft, key, order[index]!, isAfter)) sayPlace(key);
  }

  function add(after: number): void {
    const key = addSlide(draft, after);
    announcer.say(t('outline.added', { number: order.indexOf(key) + 1 }));
    void focus(key, 'title');
  }

  function remove(key: number): void {
    const at = order.indexOf(key);
    removeSlide(draft, key);
    announcer.say(t('outline.removed', { count: total }));
    void focus(order[Math.min(at, order.length - 1)], 'remove');
  }

  const setBullets = (owner: { bullets?: unknown }, text: string) => void (owner.bullets = textToBullets(text));

  /** Something to know about a slide that this review does not edit. */
  function rest(slide: OutlineSlide): string | null {
    if (typeof slide['body'] === 'string' && slide['body'] !== '') return slide['body'];
    const chart = slide['chart'] as { series?: { name: string }[]; categories?: string[] } | null | undefined;
    if (chart) return t('outline.chart', { series: inARow(chart.series?.map((series) => series.name) ?? []), count: chart.categories?.length ?? 0 });
    const table = slide['table'] as { rows?: unknown[] } | null | undefined;
    if (table) return t('outline.table', { count: table.rows?.length ?? 0 });
    return null;
  }

  const textOf = (value: unknown): string => (typeof value === 'string' ? value : '');

  const respond = (approved: boolean) =>
    onrespond({
      approved,
      ...(comment.trim() === '' ? {} : { comment: comment.trim() }),
      ...(approved && isEdited ? { editedArgs: { outline: fromDraft(outline, $state.snapshot(draft)) } } : {}),
    });
</script>

{#if explanation !== null && explanation !== ''}<p dir="auto">{t('outline.says', { text: explanation })}</p>{/if}
<p class="hint">
  {t('outline.hint')}
  {#if replacedSlides > 0}<strong class="problem">{t('outline.replaces', { count: replacedSlides })}</strong>{/if}
</p>

<div class="outline" bind:this={list}>
  {#each draft as group, g (g)}
    {#if group.name !== null}
      <div class="field">
        <label class="hint" for="{id}-section-{g}">{t('outline.section')}</label>
        <input id="{id}-section-{g}" class="input" dir="auto" bind:value={group.name} {disabled} />
      </div>
    {/if}
    <ol>
      {#each group.slides as { key, slide } (key)}
        {@const number = order.indexOf(key) + 1}
        {@const lists = bulletLists(slide)}
        <li data-key={key} class:before={over !== null && !over.isAfter && over.index === number - 1} class:after={over !== null && over.isAfter && over.index === number - 1}>
          <div class="head">
            <!-- The two arrow buttons do the same for the keyboard and for everybody who does not drag. -->
            <span
              class="grip"
              class:off={disabled}
              data-testid="grip"
              aria-hidden="true"
              {@attach disabled ? undefined : sortable(() => list?.querySelector(`[data-key="${key}"]`) ?? null, { items: rows, takesTouch: true, onpreview: (next) => (over = next), ondrop: drop })}
              ><Icon name="grip" /></span
            >
            <span class="number">{number}</span>
            <button type="button" class="button plain icon" data-control="up" disabled={disabled || (g === 0 && number === 1)} aria-label={t('outline.up', { number })} onclick={() => move(key, -1)}><Icon name="up" /></button>
            <button type="button" class="button plain icon" data-control="down" disabled={disabled || (g === draft.length - 1 && number === total)} aria-label={t('outline.down', { number })} onclick={() => move(key, 1)}><Icon name="down" /></button>
            <button type="button" class="button plain icon" data-control="add" {disabled} aria-label={t('outline.add', { number })} onclick={() => add(key)}><Icon name="plus" /></button>
            <button type="button" class="button plain icon" data-control="remove" disabled={disabled || total === 1} aria-label={t('outline.remove', { number })} onclick={() => remove(key)}><Icon name="close" /></button>
          </div>
          <select class="input kind" aria-label={t('outline.kind', { number })} {disabled} bind:value={() => kindOf(slide) ?? '', (value) => setKind(slide, value === '' ? null : (value as Kind))}>
            {#if kindOf(slide) === null}<option value="">{t('kind.auto')}</option>{/if}
            {#each kindsFor(slide) as kind (kind)}<option value={kind}>{t(KINDS[kind])}</option>{/each}
          </select>
          <input class="input title" dir="auto" data-control="title" aria-label={t('outline.title', { number })} bind:value={() => slide.title ?? '', (value) => setText(slide, 'title', value)} {disabled} />
          {#if hasSubtitle(slide)}
            <input class="input" dir="auto" aria-label={t('outline.subtitle', { number })} placeholder={t('outline.subtitleHint')} bind:value={() => textOf(slide['subtitle']), (value) => setText(slide, 'subtitle', value)} {disabled} />
          {/if}
          {#if lists.length > 0 || columnsOf(slide).length > 0}
            {#each lists as { heading, owner }, i (i)}
              {@const isColumn = owner !== slide}
              {#if isColumn && (heading !== null || slide.kind === 'comparison')}
                <input class="input" dir="auto" aria-label={t('outline.heading', { number, column: i + 1 })} placeholder={t('outline.headingHint')} bind:value={() => heading ?? '', (value) => setText(owner, 'heading', value)} {disabled} />
              {/if}
              <textarea
                class="input"
                dir="auto"
                rows={Math.max(2, bulletsToText(owner.bullets).split('\n').length)}
                aria-label={isColumn ? t('outline.columnPoints', { number, column: heading ?? i + 1 }) : t('outline.points', { number })}
                value={bulletsToText(owner.bullets)}
                onchange={(event) => setBullets(owner, event.currentTarget.value)}
                {disabled}
              ></textarea>
            {/each}
          {/if}
          {#if rest(slide) !== null}<p class="hint" dir="auto">{rest(slide)}</p>{/if}
          <details>
            <summary>{textOf(slide['notes']) === '' ? t('outline.addNotes') : t('outline.notes')}<span class="unseen">{t('outline.ofSlide', { number })}</span></summary>
            <textarea class="input" dir="auto" rows="3" aria-label={t('outline.notesOf', { number })} bind:value={() => textOf(slide['notes']), (value) => setText(slide, 'notes', value)} {disabled}></textarea>
          </details>
        </li>
      {/each}
    </ol>
  {/each}
</div>

{#if isDeclining}
  <div class="field">
    <label for="{id}-comment">{t('approval.comment')} <span class="hint">{t('field.optional')}</span></label>
    <textarea id="{id}-comment" class="input" dir="auto" rows="2" maxlength="2000" bind:value={comment} {@attach (node) => node.focus()}></textarea>
  </div>
  <div class="row">
    <button type="button" class="button danger main" {disabled} onclick={() => respond(false)}>{t('approval.decline')}</button>
    <button type="button" class="button plain" {disabled} onclick={() => (isDeclining = false)}>{t('action.back')}</button>
  </div>
{:else}
  <div class="row">
    <button type="button" class="button main" {disabled} onclick={() => respond(true)}>{isEdited ? t('outline.buildEdited', { count: total }) : t('outline.build', { count: total })}</button>
    <button type="button" class="button" {disabled} onclick={() => (isDeclining = true)}>{t('approval.declineMore')}</button>
  </div>
{/if}

<style>
  .outline,
  ol {
    display: grid;
    gap: var(--space-3);
  }

  li {
    position: relative;
    display: grid;
    gap: var(--space-1);
    padding-block-end: var(--space-3);
    border-block-end: 1px solid var(--line);
  }

  .before::before,
  .after::after {
    content: '';
    position: absolute;
    inset-inline: 0;
    block-size: 3px;
    border-radius: 2px;
    background: var(--accent);
  }

  .before::before {
    inset-block-start: calc(var(--space-3) / -2 - 1px);
  }

  .after::after {
    inset-block-end: calc(var(--space-3) / -2 - 1px);
  }

  .head {
    display: flex;
    align-items: center;
    gap: var(--space-1);
  }

  .grip {
    display: grid;
    place-items: center;
    inline-size: 1.75rem;
    block-size: var(--target);
    margin-inline-start: calc(var(--space-1) * -1);
    color: var(--muted);
    cursor: grab;
    touch-action: none;
  }

  .grip:active {
    cursor: grabbing;
  }

  .grip.off {
    visibility: hidden;
  }

  .number {
    min-inline-size: 1.5rem;
    margin-inline-end: auto;
    font-weight: 650;
    font-variant-numeric: tabular-nums;
  }

  .kind {
    inline-size: fit-content;
    max-inline-size: 100%;
    font-size: var(--size-small);
  }

  .title {
    font-weight: 600;
  }

  textarea {
    resize: vertical;
  }

  summary {
    min-block-size: 1.75rem;
    inline-size: fit-content;
    color: var(--muted);
    font-size: var(--size-small);
    cursor: pointer;
  }
</style>

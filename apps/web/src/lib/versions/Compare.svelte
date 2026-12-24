<script lang="ts">
  import { untrack } from 'svelte';
  import { isAbort, toApiError, type ApiError } from '../api/problem';
  import type { AgentUiState, Baseline, Ref, SlideDiff } from '../api/types';
  import { requestSize } from '../canvas/imageSizing';
  import { t } from '../i18n/t';
  import { getApp } from '../shell/context';
  import Dialog from '../shell/Dialog.svelte';
  import Failure from '../shell/Failure.svelte';
  import { slideName } from '../shell/words';
  import EmbeddedPicture from './EmbeddedPicture.svelte';

  // A slide as it was and as it is (FR-AGT-432).
  let {
    workspace,
    state: deck,
    title,
    baseline,
    slides,
    start,
    onclose,
  }: { workspace: string; state: AgentUiState; title: string; baseline: Baseline; /** Slides that the change named, also those that are gone. */ slides: Ref[]; start: Ref; onclose: () => void } = $props();

  const { api } = getApp();
  let chosen = $state(untrack(() => start));
  let diff = $state.raw<SlideDiff | null>(null);
  let error = $state.raw<ApiError | null>(null);

  const aspect = $derived(deck.workspace.slideSize.widthEmu / deck.workspace.slideSize.heightEmu);
  const gone = $derived(slides.filter((ref) => !deck.slides.some((slide) => slide.ref === ref)));
  const nameOf = (ref: Ref): string => {
    const slide = deck.slides.find((item) => item.ref === ref);
    return slide === undefined ? t('compare.goneSlide', { number: gone.indexOf(ref) + 1 }) : slideName(slide);
  };

  $effect(() => {
    void deck.workspace.etag;
    const [slide, request] = [chosen, new AbortController()];
    untrack(() => {
      diff = null;
      error = null;
      const size = requestSize({ width: 560, height: 560 / aspect }, window.devicePixelRatio, aspect);
      api.compare(workspace, slide, baseline, size, request.signal).then(
        (next) => {
          if (!request.signal.aborted) diff = next;
        },
        (thrown: unknown) => {
          if (!isAbort(thrown)) error = toApiError(thrown);
        },
      );
    });
    return () => request.abort();
  });
</script>

<Dialog {title} wide {onclose}>
  <div class="field">
    <label for="compare-slide">{t('compare.slide')}</label>
    <select id="compare-slide" class="input" bind:value={chosen}>
      {#each deck.slides as slide (slide.ref)}<option value={slide.ref}>{slideName(slide)}</option>{/each}
      {#each gone as ref (ref)}<option value={ref}>{nameOf(ref)}</option>{/each}
    </select>
  </div>
  <p role="status">{#if diff !== null}{diff.isSame ? t('compare.same') : t('compare.different', { count: diff.changed.length })}{:else if error === null}{t('state.loading')}{/if}</p>
  {#if error !== null}<div class="problem" role="alert"><Failure what={t('compare.failed')} {error} /></div>{/if}
  {#if diff !== null}
    <div class="sides" data-testid="comparison">
      {#each [{ image: diff.before, name: t('compare.Before'), alt: t('compare.beforeOf', { slide: nameOf(chosen) }), none: t('compare.notYet') }, { image: diff.after, name: t('compare.After'), alt: t('compare.afterOf', { slide: nameOf(chosen) }), none: t('compare.gone') }] as side (side.name)}
        <figure>
          <figcaption class="hint">{side.name}</figcaption>
          {#if side.image}<EmbeddedPicture image={side.image} alt={side.alt} />{:else}<span class="none" style:aspect-ratio={aspect}>{side.none}</span>{/if}
        </figure>
      {/each}
    </div>
  {/if}
</Dialog>

<style>
  .sides {
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(min(18rem, 100%), 1fr));
    gap: var(--space-4);
  }

  figure {
    display: grid;
    align-content: start;
    gap: var(--space-1);
    min-inline-size: 0;
  }

  .none {
    display: grid;
    place-content: center;
    background: var(--sunken);
    color: var(--muted);
  }
</style>

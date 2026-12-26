<script lang="ts">
  import { ApiError, toApiError } from '../api/problem';
  import type { AgentUiState } from '../api/types';
  import type { ChatSession } from '../chat/chatSession.svelte';
  import GoesWith from '../chat/GoesWith.svelte';
  import ModelNotice from '../chat/ModelNotice.svelte';
  import Attach from '../files/Attach.svelte';
  import { t, type MessageKey } from '../i18n/t';
  import { getApp } from '../shell/context';
  import Dialog from '../shell/Dialog.svelte';
  import Failure from '../shell/Failure.svelte';
  import Icon from '../shell/Icon.svelte';
  import { bytes, fileName } from '../shell/words';
  import type { DeckView } from '../workspaces/deckView.svelte';
  import { handOver } from './handover';
  import { languages } from './languages';
  import { requestOf, type Command, type CommandId } from './commandRequests.v1';

  // The features that use the model, as commands (FR-AGT-436). A command shows what it does and what goes to the model, and starts a run with a request of the app.
  let {
    workspace,
    state: deck,
    chat,
    view,
    isFree,
    onopen,
  }: {
    workspace: string;
    state: AgentUiState;
    chat: ChatSession;
    view: DeckView;
    /** Whether the agent can take a message now. */
    isFree: boolean;
    /** Goes to another deck. */
    onopen: (workspace: string) => void;
  } = $props();

  const COMMANDS: readonly { id: CommandId; name: MessageKey; hint: MessageKey }[] = [
    { id: 'generate', name: 'command.generate', hint: 'command.generateHint' },
    { id: 'altText', name: 'command.altText', hint: 'command.altTextHint' },
    { id: 'notes', name: 'command.notes', hint: 'command.notesHint' },
    { id: 'translate', name: 'command.translate', hint: 'command.translateHint' },
    { id: 'review', name: 'command.review', hint: 'command.reviewHint' },
    { id: 'ask', name: 'command.ask', hint: 'command.askHint' },
  ];

  const id = $props.id();
  const { api, config } = getApp();
  let isOpen = $state(false);
  let chosen = $state<CommandId | null>(null);
  // What was written stays when the dialog is closed or the server refuses the request.
  let topic = $state('');
  let question = $state('');
  let overwrite = $state(false);
  let language = $state('');
  let isCopying = $state(false);
  let isMissing = $state(false);
  let error = $state.raw<{ what: string; error: ApiError } | null>(null);

  const isEmpty = $derived(deck.slides.length === 0);
  const current = $derived(COMMANDS.find((item) => item.id === chosen) ?? null);
  const command = $derived<Command | null>(commandOf(chosen));
  const request = $derived(command === null ? null : requestOf(command));

  /** The command as it is filled in, or null while something is missing. */
  function commandOf(chosen: CommandId | null): Command | null {
    switch (chosen) {
      case null:
        return null;
      case 'generate':
        return topic.trim() === '' ? null : { id: chosen, topic: topic.trim(), hasFiles: chat.attachments.length > 0 };
      case 'notes':
        return { id: chosen, overwrite };
      case 'translate':
        return language === '' ? null : { id: chosen, language };
      case 'ask':
        return question.trim() === '' ? null : { id: chosen, question: question.trim() };
      default:
        return { id: chosen };
    }
  }

  function choose(next: CommandId | null): void {
    chosen = next;
    isMissing = false;
    error = null;
  }

  function close(): void {
    isOpen = false;
    choose(null);
  }

  async function start(): Promise<void> {
    const wanted = command;
    isMissing = wanted === null;
    if (wanted === null || isCopying) return;
    if (wanted.id === 'translate') return translate(wanted.language, requestOf(wanted));
    if (!isFree) return;
    const files = wanted.id === 'generate' ? chat.attachments : [];
    if (files.length > 0) chat.attachments = [];
    view.follows = true;
    // The dialog forgets the command when it closes.
    close();
    if (await chat.ask(requestOf(wanted), files)) {
      if (wanted.id === 'generate') topic = '';
      if (wanted.id === 'ask') question = '';
    } else if (files.length > 0 && chat.attachments.length === 0) chat.attachments = files;
  }

  /** Copies the deck and goes on there, so that this one stays as it is. */
  async function translate(language: string, request: string): Promise<void> {
    isCopying = true;
    error = null;
    try {
      const file = await api.deck(workspace);
      const most = config.limits.deckUploadBytes;
      if (file.size > most) throw new ApiError(t('upload.tooLarge', { size: bytes(file.size), most: bytes(most) }), { code: 'TOO-LARGE' });
      const name = languages().find((item) => item.tag === language)?.name ?? language;
      const copy = await api.createWorkspaceFrom(new File([file], fileName(t('command.copyName', { title: deck.workspace.title.slice(0, 60), language: name }), 'pptx')));
      if (!isOpen) {
        // The person closed the dialog meanwhile.
        await api.deleteWorkspace(copy.id);
        return;
      }
      close();
      handOver(copy.id, request);
      onopen(copy.id);
    } catch (thrown) {
      error = { what: t('command.copyFailed'), error: toApiError(thrown) };
    } finally {
      isCopying = false;
    }
  }

  const focus = (element: HTMLElement) => element.focus();
</script>

{#snippet missing()}
  {#if isMissing}<p class="problem" id="{id}-missing" role="alert">{t('command.missing')}</p>{/if}
{/snippet}

<button type="button" class="button plain" data-testid="open-commands" onclick={() => (isOpen = true)}>{t('command.title')}</button>

{#if isOpen}
  <Dialog title={current === null ? t('command.title') : t(current.name)} onclose={close}>
    {#if current === null}
      <ul class="list">
        {#each COMMANDS as item (item.id)}
          {@const isOff = isEmpty && item.id !== 'generate'}
          <li>
            <button type="button" class="button" disabled={isOff} aria-describedby="{id}-{item.id}" onclick={() => choose(item.id)}>{t(item.name)}</button>
            <span class="hint" id="{id}-{item.id}">{isOff ? t('command.needsSlides') : t(item.hint)}</span>
          </li>
        {/each}
      </ul>
    {:else}
      <form
        class="stack"
        novalidate
        onsubmit={(event) => {
          event.preventDefault();
          void start();
        }}
      >
        <!-- The control that was pressed is gone, so the focus goes to where the way back is. -->
        <div><button type="button" class="button plain back" {@attach focus} onclick={() => choose(null)}><Icon name="back" />{t('command.back')}</button></div>
        <p>{t(current.hint)}</p>
        {#if chosen === 'generate'}
          {#if !isEmpty}<p>{t('command.replaces')}</p>{/if}
          <div class="field">
            <label for="{id}-topic">{t('command.topic')}</label>
            <textarea id="{id}-topic" class="input" rows="4" dir="auto" maxlength="10000" aria-invalid={isMissing} aria-describedby={isMissing ? `${id}-missing` : undefined} bind:value={topic}></textarea>
            {@render missing()}
          </div>
          <div class="row">
            <span>{t('command.sources')}</span>
            <Attach
              {workspace}
              disabled={false}
              onattached={(file) => {
                error = null;
                chat.names.set(file.id, file.name);
                chat.attachments = [...chat.attachments, file];
              }}
              onfailed={(name, thrown) => (error = { what: t('attach.failed', { name }), error: toApiError(thrown) })}
            />
            {#if chat.attachments.length === 0}<span class="hint">{t('command.noSources')}</span>{/if}
          </div>
        {:else if chosen === 'notes'}
          <label class="row"><input type="checkbox" bind:checked={overwrite} />{t('command.overwrite')}</label>
        {:else if chosen === 'translate'}
          <div class="field">
            <label for="{id}-language">{t('command.language')}</label>
            <select id="{id}-language" class="input" aria-invalid={isMissing} aria-describedby={isMissing ? `${id}-missing` : undefined} bind:value={language}>
              <option value="">{t('command.choose')}</option>
              {#each languages() as { tag, name } (tag)}<option value={tag}>{name}</option>{/each}
            </select>
            {@render missing()}
          </div>
        {:else if chosen === 'ask'}
          <div class="field">
            <label for="{id}-question">{t('command.question')}</label>
            <textarea id="{id}-question" class="input" rows="3" dir="auto" maxlength="4000" aria-invalid={isMissing} aria-describedby={isMissing ? `${id}-missing` : undefined} bind:value={question}></textarea>
            {@render missing()}
          </div>
        {/if}
        <!-- A translation runs in the copy, where nothing is selected. -->
        {#if chosen !== 'translate'}<GoesWith {chat} {view} files={chosen === 'generate'} />{/if}
        {#if request !== null}
          <details>
            <summary>{t('command.request')}</summary>
            <p class="message" lang="en" dir="auto" data-testid="command-request">{request}</p>
          </details>
        {/if}
        <ModelNotice model={config.model} />
        {#if error !== null}<div class="problem" role="alert"><Failure what={error.what} error={error.error} /></div>{/if}
        <div class="row">
          <button type="submit" class="button main" disabled={isCopying || (!isFree && chosen !== 'translate')}>{isCopying ? t('command.copying') : t('command.start')}</button>
          <button type="button" class="button plain" onclick={close}>{t('action.cancel')}</button>
        </div>
        {#if !isFree && chosen !== 'translate'}<p class="hint" role="status">{t('command.busy')}</p>{/if}
      </form>
    {/if}
  </Dialog>
{/if}

<style>
  .list {
    display: grid;
    gap: var(--space-3);
  }

  li {
    display: grid;
    justify-items: start;
    gap: var(--space-1);
  }

  .back {
    margin-inline-start: calc(var(--space-3) * -1);
  }

  .message {
    padding-block-start: var(--space-2);
    font-size: var(--size-small);
    overflow-wrap: anywhere;
    white-space: pre-line;
  }

  textarea {
    resize: vertical;
  }
</style>

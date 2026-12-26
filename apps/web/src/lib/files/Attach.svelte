<script lang="ts">
  import { ApiError } from '../api/problem';
  import type { UploadInfo } from '../api/types';
  import { t } from '../i18n/t';
  import { getApp } from '../shell/context';
  import Icon from '../shell/Icon.svelte';
  import { notices } from '../shell/noticeList.svelte';
  import { bytes } from '../shell/words';

  let {
    workspace,
    disabled,
    onattached,
    onfailed = (name, error) => notices.add(t('attach.failed', { name }), error),
  }: {
    workspace: string;
    disabled: boolean;
    onattached: (file: UploadInfo) => void;
    /** Shows a failure where the person looks: a dialog covers the notices of the page. */
    onfailed?: (name: string, error: unknown) => void;
  } = $props();

  const { api, config } = getApp();
  let input = $state<HTMLInputElement>();
  let sending = $state(0);

  /** Takes files from the button, from a drop and from the clipboard. */
  export async function add(files: Iterable<File>): Promise<void> {
    for (const file of files) {
      sending++;
      try {
        // The server says the same, but only after all of the file has gone there.
        const most = config.limits.fileUploadBytes;
        if (file.size > most) throw new ApiError(t('upload.tooLarge', { size: bytes(file.size), most: bytes(most) }), { code: 'TOO-LARGE' });
        onattached(await api.upload(workspace, file));
      } catch (error) {
        onfailed(file.name, error);
      } finally {
        sending--;
      }
    }
  }
</script>

<input
  bind:this={input}
  type="file"
  multiple
  hidden
  data-testid="attach-input"
  onchange={(event) => {
    const files = [...(event.currentTarget.files ?? [])];
    event.currentTarget.value = '';
    void add(files);
  }}
/>
<button type="button" class="button plain icon" {disabled} onclick={() => input?.click()} aria-label={t('attach.title')} title={t('attach.title')}><Icon name="attach" /></button>
{#if sending > 0}<span class="hint" role="status">{t('attach.sending')}</span>{/if}

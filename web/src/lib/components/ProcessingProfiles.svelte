<script lang="ts">
  import { onMount } from 'svelte'
  import { api, type ProcessingProfile } from '../api'
  import { i18n } from '../i18n/i18n.svelte'
  import { presetName } from '../library-summary'

  let { onapply, video = true }: {
    onapply?: (profile: ProcessingProfile) => void
    video?: boolean
  } = $props()
  const labels = $derived(i18n.m.libraries)
  const presets = $derived(['ConservativeHevc', 'CompatibilityH264', 'ExperimentalAv1', 'ScottsSettings',
    ...(video ? ['RemuxCleanup', 'TrackCleanup'] : [])])
  let profiles = $state<ProcessingProfile[]>([])
  let selected = $state('')
  let error = $state('')
  let busy = $state(false)
  let draft = $state<ProcessingProfile>(blank())
  const mb = 1024 * 1024
  let size = $state<number | undefined>()

  function blank(preset = 'ConservativeHevc'): ProcessingProfile {
    return { name: '', preset, container: preset === 'RemuxCleanup' ? 'mkv' : null,
      minimumBytes: null, audioLanguages: null, subtitleLanguages: null }
  }

  function edit(profile: ProcessingProfile) {
    draft = { ...profile }
    size = profile.minimumBytes == null ? undefined : profile.minimumBytes / mb
  }

  async function refresh(change?: () => Promise<void>) {
    busy = true
    error = ''
    try {
      if (change) await change()
      profiles = await api.processingProfiles()
      if (change) edit(blank())
    } catch (e) {
      error = e instanceof Error ? e.message : labels.error_load
    } finally {
      busy = false
    }
  }

  function save() {
    const existing = profiles.find(p => p.name.toLowerCase() === draft.name.trim().toLowerCase())
    if (existing && !confirm(labels.save + ' ' + existing.name + '?')) return
    const profile = { ...draft, name: draft.name.trim(), minimumBytes: size == null || draft.preset === 'TrackCleanup' ? null : Math.round(size * mb) }
    void refresh(() => api.saveProcessingProfile(profile))
  }

  onMount(() => { if (onapply) void refresh() })
</script>

{#if onapply}
  <section class="card p-5" data-profile-assignment>
    <h2 class="font-semibold">{labels.processing_profiles}</h2>
    <p class="my-2 text-sm text-ink-3">{labels.profile_hint}</p>
    <div class="flex flex-wrap gap-2">
      <select class="input min-w-0 flex-1" disabled={busy} aria-label={labels.processing_profiles} bind:value={selected}>
        <option value="" disabled>{labels.base_preset}</option>
        {#each presets as preset}
          <option value={preset}>{presetName(preset, i18n.m)}</option>
        {/each}
        {#each profiles.filter(p => video && presets.includes(p.preset)) as profile}
          <option value={'saved:' + profile.name}>{profile.name}</option>
        {/each}
        <option value="ScanOnly">{labels.scan_only}</option>
      </select>
      <button type="button" class="btn" disabled={!selected || busy} onclick={() => {
        const chosen = profiles.find(p => 'saved:' + p.name === selected)
        onapply?.(chosen ?? blank(selected))
        selected = ''
      }}>{labels.use_profile}</button>
    </div>
  </section>
{:else}
  <details class="card mb-4 p-5" data-profiles ontoggle={e => {
    if (e.currentTarget.open) void refresh()
  }}>
    <summary class="cursor-pointer font-semibold">{labels.processing_profiles}</summary>
    <p class="my-3 text-sm text-ink-3">{labels.profile_hint}</p>
    <div class="mb-3 flex flex-wrap gap-2">
      <button type="button" class="btn" onclick={() => edit(blank())}>{labels.new_profile}</button>
      {#each profiles as profile}
        <button type="button" class="btn" onclick={() => edit(profile)}>{profile.name}</button>
      {/each}
    </div>
    <form aria-busy={busy} class="grid gap-3 md:grid-cols-2" onsubmit={e => { e.preventDefault(); save() }}>
      <label>{labels.name}<input class="input" required maxlength="80" bind:value={draft.name} /></label>
      <label>{labels.base_preset}
        <select class="input" value={draft.preset} onchange={e => {
          const base = blank(e.currentTarget.value)
          draft.preset = base.preset
          draft.container = base.container
          if (base.preset === 'TrackCleanup') size = undefined
        }}>
          {#each presets as preset}<option value={preset}>{presetName(preset, i18n.m)}</option>{/each}
        </select>
      </label>
      {#if draft.preset !== 'TrackCleanup'}
        <label>{labels.container}
          <select class="input" bind:value={draft.container}>
            <option value={null}>{labels.base_preset}</option>
            <option value="source">{labels.container_source}</option>
            <option value="mkv">MKV</option><option value="mp4">MP4</option>
          </select>
        </label>
        <label>{labels.min_file_size}<input class="input" type="number" min="0" step="any" bind:value={size} /></label>
      {/if}
      <label>{labels.keep_audio_langs}<input class="input" maxlength="256" placeholder={labels.keep_audio_langs_ph} bind:value={draft.audioLanguages} />
        <span class="block text-xs leading-5 text-ink-3">{labels.keep_audio_langs_tip}</span>
      </label>
      <label>{labels.keep_subtitle_langs}<input class="input" maxlength="256" placeholder={labels.keep_subtitle_langs_ph} bind:value={draft.subtitleLanguages} />
        <span class="block text-xs leading-5 text-ink-3">{labels.keep_subtitle_langs_tip}</span>
      </label>
      <div class="flex gap-2">
        <button class="btn" disabled={busy || !draft.name.trim()}>{labels.save}</button>
        {#if profiles.some(p => p.name === draft.name)}
          <button type="button" class="btn" disabled={busy} onclick={() => {
            if (confirm(labels.remove + ' ' + draft.name + '?')) void refresh(() => api.removeProcessingProfile(draft.name))
          }}>{labels.remove}</button>
        {/if}
      </div>
    </form>
  </details>
{/if}
{#if error}<p role="alert" class="callout tone-bad">{error}</p>{/if}

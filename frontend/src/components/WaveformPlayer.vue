<!-- wiki: frontend#components -->
<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, watch, type Ref } from 'vue'
import WaveSurfer from 'wavesurfer.js'
import TimelinePlugin from 'wavesurfer.js/dist/plugins/timeline.js'
import MinimapPlugin from 'wavesurfer.js/dist/plugins/minimap.js'
import HoverPlugin from 'wavesurfer.js/dist/plugins/hover.js'
import type { TranscriptionSegment } from '../types'

const props = withDefaults(defineProps<{
  audioUrl: string | null
  loading?: boolean
  showDownload?: boolean
  height?: number
  /** Reserved for the karaoke seam (Phase 8): word/segment highlighting. */
  segments?: TranscriptionSegment[]
}>(), {
  loading: false,
  showDownload: true,
  height: 60,
  segments: () => []
})

const emit = defineEmits<{
  download: []
  timeupdate: [currentTime: number]
}>()

const waveformHost: Ref<HTMLElement | null> = ref(null)
const timelineHost: Ref<HTMLElement | null> = ref(null)
const minimapHost: Ref<HTMLElement | null> = ref(null)

const isPlaying = ref(false)
const currentTime = ref(0)
const duration = ref(0)
const errorMessage = ref('')

let wavesurfer: WaveSurfer | null = null

const formatTime = (seconds: number): string => {
  if (!Number.isFinite(seconds) || seconds <= 0) return '0:00.0'
  const minutes = Math.floor(seconds / 60)
  const secondsPart = (seconds - minutes * 60).toFixed(1).padStart(4, '0')
  return `${minutes}:${secondsPart}`
}

const togglePlayPause = () => {
  if (!wavesurfer) return
  void wavesurfer.playPause()
}

onMounted(() => {
  if (!waveformHost.value || !timelineHost.value || !minimapHost.value) return

  wavesurfer = WaveSurfer.create({
    container: waveformHost.value,
    height: props.height,
    barWidth: 3,
    barGap: 2,
    barRadius: 2,
    normalize: true,
    minPxPerSec: 40,
    dragToSeek: true,
    waveColor: '#4d4d4d',
    progressColor: '#fbbf24',
    cursorColor: '#fbbf24',
    cursorWidth: 2,
    plugins: [
      TimelinePlugin.create({
        container: timelineHost.value as HTMLElement,
        height: 18,
        style: 'color: #666666; font-family: monospace;'
      }),
      MinimapPlugin.create({
        container: minimapHost.value as HTMLElement,
        height: 24,
        overlayColor: 'rgba(251, 191, 36, 0.14)',
        waveColor: '#333333',
        progressColor: '#fbbf24',
        barWidth: 2,
        barGap: 1
      }),
      HoverPlugin.create({
        lineColor: '#888888',
        labelColor: '#fbbf24',
        labelBackground: '#1a1a1a',
        labelSize: 10
      })
    ]
  })

  wavesurfer.on('ready', (length: number) => {
    duration.value = length
  })

  wavesurfer.on('timeupdate', (time: number) => {
    currentTime.value = time
    emit('timeupdate', time)
  })

  wavesurfer.on('play', () => {
    isPlaying.value = true
  })

  wavesurfer.on('pause', () => {
    isPlaying.value = false
  })

  wavesurfer.on('finish', () => {
    isPlaying.value = false
    currentTime.value = duration.value
  })

  wavesurfer.on('error', (error: Error) => {
    errorMessage.value = error.message
  })

  if (props.audioUrl) {
    void wavesurfer.load(props.audioUrl)
  }
})

watch(() => props.audioUrl, (newUrl) => {
  if (!wavesurfer) return

  isPlaying.value = false
  currentTime.value = 0
  duration.value = 0
  errorMessage.value = ''

  if (newUrl) {
    void wavesurfer.load(newUrl)
  } else {
    wavesurfer.empty()
  }
})

onBeforeUnmount(() => {
  wavesurfer?.destroy()
  wavesurfer = null
})
</script>

<template>
  <div class="waveform-player">
    <div v-if="loading" class="player-hint">Decoding audio&hellip;</div>
    <div v-else-if="!audioUrl" class="player-hint">No audio loaded</div>
    <div v-if="errorMessage" class="player-error">{{ errorMessage }}</div>

    <div class="player-transport">
      <button
        class="play-button"
        :class="{ playing: isPlaying }"
        :disabled="!audioUrl"
        @click="togglePlayPause"
      >
        <svg v-if="!isPlaying" width="20" height="20" viewBox="0 0 24 24" fill="currentColor">
          <path d="M8 5v14l11-7z"/>
        </svg>
        <svg v-else width="20" height="20" viewBox="0 0 24 24" fill="currentColor">
          <path d="M6 4h4v16H6V4zm8 0h4v16h-4V4z"/>
        </svg>
      </button>

      <div class="player-time">
        <span class="time-current">{{ formatTime(currentTime) }}</span>
        <span class="time-total">{{ formatTime(duration) }}</span>
      </div>

      <button
        v-if="showDownload"
        class="download-btn"
        title="Download audio file"
        @click="emit('download')"
      >
        <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2">
          <path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"></path>
          <polyline points="7 10 12 15 17 10"></polyline>
          <line x1="12" y1="15" x2="12" y2="3"></line>
        </svg>
      </button>
    </div>

    <div ref="waveformHost" class="waveform-host"></div>
    <div ref="timelineHost" class="timeline-host"></div>
    <div ref="minimapHost" class="minimap-host"></div>
  </div>
</template>

<style scoped>
.waveform-player {
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
}

.player-hint {
  color: #555555;
  font-size: 0.85rem;
}

.player-error {
  color: #fbbf24;
  font-size: 0.85rem;
}

.player-transport {
  display: flex;
  align-items: center;
  gap: 0.75rem;
}

.play-button {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 40px;
  height: 40px;
  border: 1px solid #333333;
  border-radius: 50%;
  background: #000000;
  color: #888888;
  cursor: pointer;
  transition: color 0.2s, border-color 0.2s;
}

.play-button:hover:not(:disabled) {
  color: #fbbf24;
  border-color: #fbbf24;
}

.play-button:disabled {
  cursor: not-allowed;
  color: #333333;
}

.play-button.playing {
  color: #fbbf24;
  border-color: #fbbf24;
}

.player-time {
  display: flex;
  gap: 0.5rem;
  flex: 1;
  font-family: 'Courier New', monospace;
  font-size: 0.85rem;
}

.time-current {
  color: #fbbf24;
}

.time-total {
  color: #555555;
}

.download-btn {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 40px;
  height: 40px;
  border: 1px solid #333333;
  border-radius: 4px;
  background: #000000;
  color: #888888;
  cursor: pointer;
  transition: color 0.2s, border-color 0.2s;
}

.download-btn:hover {
  color: #fbbf24;
  border-color: #fbbf24;
}

.waveform-host {
  width: 100%;
  background: #1a1a1a;
  border: 1px solid #333333;
  border-radius: 4px;
}

.waveform-host::part(scroll) {
  scrollbar-color: #333333 #1a1a1a;
  scrollbar-width: thin;
}

.timeline-host {
  width: 100%;
  color: #666666;
  font-family: 'Courier New', monospace;
}

.minimap-host {
  width: 100%;
  background: #0a0a0a;
  border: 1px solid #333333;
  border-radius: 4px;
  padding: 2px;
}
</style>

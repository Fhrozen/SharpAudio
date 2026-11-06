<!-- wiki: frontend#components -->
<script setup lang="ts">
import { computed, ref } from 'vue'
import type { TranscriptionMetrics, TranscriptionSegment, TranscriptionWord } from '../types'
import WaveformPlayer from './WaveformPlayer.vue'

const props = defineProps<{
  text: string | null
  metrics: TranscriptionMetrics
  segments?: TranscriptionSegment[]
  audioUrl?: string | null
  loading?: boolean
}>()

const copied = ref(false)
const currentTime = ref(0)

// Fixed palette so a speaker keeps the same colour across the whole transcript.
const speakerColors = ['#fbbf24', '#60a5fa', '#34d399', '#f87171', '#c084fc', '#22d3ee']

function formatTimestamp(seconds: number): string {
  const minutes = Math.floor(seconds / 60)
  const remainder = (seconds % 60).toFixed(1)
  return `${minutes}:${remainder.padStart(4, '0')}`
}

// -1 means the segment overlaps no diarized turn, so there is nothing to label.
function speakerLabel(segment: TranscriptionSegment): string | null {
  return segment.speaker === undefined || segment.speaker < 0 ? null : `S${segment.speaker}`
}

function speakerColor(speaker: number): string {
  return speakerColors[speaker % speakerColors.length]
}

// Words may be null for a segment, so the row falls back to plain text in that case.
function isWordActive(word: TranscriptionWord): boolean {
  return word.start <= currentTime.value && currentTime.value < word.end
}

const activeWordId = computed(() => {
  for (const segment of props.segments ?? []) {
    for (const word of segment.words ?? []) {
      if (isWordActive(word)) return word.id
    }
  }
  return -1
})

async function copyText() {
  if (!props.text) return
  try {
    await navigator.clipboard.writeText(props.text)
    copied.value = true
    setTimeout(() => {
      copied.value = false
    }, 2000)
  } catch {
    // Clipboard API unavailable (e.g. insecure context) - ignore, copy is a convenience only.
  }
}
</script>

<template>
  <div v-if="!text && !loading" class="demo-placeholder">
    <div class="demo-placeholder-icon">📝</div>
    <p>Your transcription will appear here</p>
  </div>

  <div v-if="text || audioUrl" class="transcription-result-container">
    <WaveformPlayer
      :audio-url="audioUrl ?? null"
      :loading="loading"
      :segments="segments"
      :show-download="false"
      @timeupdate="currentTime = $event"
    />

    <div class="audio-result-metrics">
      <div class="metric">
        <span class="metric-value">{{ metrics.processingTime }}</span>
        <span class="metric-label">Processing Time ↓</span>
      </div>
      <div class="metric">
        <span class="metric-value">{{ metrics.rtf }}</span>
        <span class="metric-label">RTF ↓</span>
      </div>
      <div class="metric">
        <span class="metric-value">{{ metrics.audioDuration }}</span>
        <span class="metric-label">Audio Duration</span>
      </div>
    </div>

    <div v-if="segments && segments.length > 0" class="transcription-segments">
      <div v-for="segment in segments" :key="segment.id" class="transcription-segment-row">
        <span v-if="speakerLabel(segment)" class="segment-speaker" :style="{ color: speakerColor(segment.speaker!) }">
          {{ speakerLabel(segment) }}
        </span>
        <span class="segment-timestamp">{{ formatTimestamp(segment.start) }}–{{ formatTimestamp(segment.end) }}</span>
        <span v-if="segment.words && segment.words.length > 0" class="segment-text segment-words">
          <span
            v-for="word in segment.words"
            :key="word.id"
            class="word"
            :class="{ 'word-active': word.id === activeWordId }"
          >{{ word.text }}</span>
        </span>
        <span v-else class="segment-text">{{ segment.text }}</span>
      </div>
      <div class="transcription-text-row">
        <button class="copy-btn" @click="copyText" :title="copied ? 'Copied!' : 'Copy full text'">
          {{ copied ? '✓' : '⍧' }} Copy full text
        </button>
      </div>
    </div>

    <div v-else class="transcription-text-row">
      <p class="transcription-text">{{ text }}</p>
      <button class="copy-btn" @click="copyText" :title="copied ? 'Copied!' : 'Copy text'">
        {{ copied ? '✓' : '⧉' }}
      </button>
    </div>
  </div>
</template>

<style scoped>
.demo-placeholder {
  text-align: center;
  color: #555555;
  padding: 3rem;
}

.demo-placeholder-icon {
  font-size: 3rem;
  margin-bottom: 1rem;
}

.demo-placeholder p {
  margin: 0;
  font-size: 1rem;
  font-weight: 300;
}

.transcription-result-container {
  width: 100%;
  background: #1a1a1a;
  border-radius: 0.25rem;
  padding: 1rem;
  display: flex;
  flex-direction: column;
  gap: 1rem;
}

.audio-result-metrics {
  display: flex;
  gap: 1.5rem;
  justify-content: center;
  flex-wrap: wrap;
}

.metric {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 0.25rem;
}

.metric-value {
  font-size: 1.1rem;
  font-weight: 600;
  color: #fbbf24;
  font-family: monospace;
}

.metric-label {
  font-size: 0.75rem;
  color: #888888;
}

.transcription-text-row {
  display: flex;
  align-items: flex-start;
  gap: 0.75rem;
  background: #000000;
  border: 1px solid #333333;
  border-radius: 0.25rem;
  padding: 1rem;
  /* Inside the capped segment list this row stays pinned at the bottom. */
  position: sticky;
  bottom: 0;
}

.transcription-text {
  margin: 0;
  flex: 1;
  color: #ffffff;
  font-family: monospace;
  white-space: pre-wrap;
  word-break: break-word;
}

.copy-btn {
  background: transparent;
  border: 1px solid #333333;
  border-radius: 0.25rem;
  color: #ffffff;
  cursor: pointer;
  padding: 0.4rem 0.6rem;
  font-size: 0.9rem;
  flex-shrink: 0;
}

.copy-btn:hover {
  border-color: #fbbf24;
  color: #fbbf24;
}

.transcription-segments {
  display: flex;
  flex-direction: column;
  gap: 0.5rem;
  /* Capped so a long transcript scrolls inside the panel instead of growing
     the page and adding an external scrollbar. */
  max-height: 40vh;
  overflow-y: auto;
  scrollbar-color: #333 #1a1a1a;
  scrollbar-width: thin;
}

.transcription-segment-row {
  display: flex;
  align-items: baseline;
  gap: 0.75rem;
  background: #000000;
  border: 1px solid #333333;
  border-radius: 0.25rem;
  padding: 0.6rem 0.75rem;
}

.segment-speaker {
  flex-shrink: 0;
  font-family: monospace;
  font-size: 0.8rem;
  font-weight: 600;
  border: 1px solid currentColor;
  border-radius: 0.25rem;
  padding: 0.1rem 0.35rem;
}

.segment-timestamp {
  flex-shrink: 0;
  color: #fbbf24;
  font-family: monospace;
  font-size: 0.8rem;
}

.segment-text {
  color: #ffffff;
  font-family: monospace;
  white-space: pre-wrap;
  word-break: break-word;
}

.word {
  margin-right: 0.35rem;
  color: #cccccc;
}

.word-active {
  color: #fbbf24;
  font-weight: 600;
}
</style>

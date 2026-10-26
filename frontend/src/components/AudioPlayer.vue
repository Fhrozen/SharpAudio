<!-- wiki: frontend#components -->
<script setup lang="ts">
import type { SynthesisMetrics } from '../types'
import WaveformPlayer from './WaveformPlayer.vue'

const props = defineProps<{
  audioUrl: string | null
  metrics: SynthesisMetrics
  loading?: boolean
}>()

const emit = defineEmits<{
  download: []
}>()
</script>

<template>
  <div v-if="!audioUrl && !loading" class="demo-placeholder">
    <div class="demo-placeholder-icon">🎙️</div>
    <p>Your generated speech will appear here</p>
  </div>

  <div v-if="audioUrl" class="audio-result-container">
    <!-- Metrics Display -->
    <div class="audio-result-metrics">
      <div class="metric">
        <span class="metric-value">{{ metrics.processingTime }}</span>
        <span class="metric-label">Processing Time ↓</span>
      </div>
      <div class="metric">
        <span class="metric-value">{{ metrics.charsPerSecond }}</span>
        <span class="metric-label">Chars/sec ↑</span>
      </div>
      <div class="metric">
        <span class="metric-value">{{ metrics.rtf }}</span>
        <span class="metric-label">RTF ↓</span>
      </div>
    </div>

    <!-- Audio Player -->
    <div class="audio-player-container">
      <WaveformPlayer
        :audio-url="audioUrl"
        :loading="loading"
        @download="emit('download')"
      />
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

.audio-result-container {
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
  justify-content: flex-end;
  gap: 1.5rem;
  flex-wrap: wrap;
}

.metric {
  display: flex;
  flex-direction: column;
  align-items: flex-end;
  gap: 0.125rem;
}

.metric-value {
  color: #fbbf24;
  font-size: 0.875rem;
  font-weight: 600;
  font-family: monospace;
}

.metric-label {
  color: #888888;
  font-size: 0.75rem;
  font-weight: 400;
}

.audio-player-container {
  width: 100%;
}
</style>

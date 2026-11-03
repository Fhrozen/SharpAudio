// wiki: frontend#types
export interface SpeakerMetadata {
  id: string
  name: string
  description: string
}

export interface TtsModel {
  name: string
  displayName: string
  description: string
  supportedLanguages: string[]
  speakers: string[]
  speakerMetadata?: SpeakerMetadata[]
}

export interface SynthesisRequest {
  model: string
  input: string
  speed: number
  speaker: string
  language: string
  response_format: string
  voice: string
  quality?: number
}

export interface SynthesisMetrics {
  processingTime: string
  charsPerSecond: string
  rtf: string
  audioDuration: string
  characterCount: string
}

export interface TextPreset {
  id: string
  label: string
  text: string
}

export type StatusType = 'loading' | 'success' | 'error' | ''

export interface AsrModel {
  name: string
  displayName: string
  description: string
  supportedLanguages: string[]
  supportsLanguageAutoDetect: boolean
  supportsVad: boolean
  supportsStreaming: boolean
}

export interface TranscriptionMetrics {
  processingTime: string
  rtf: string
  audioDuration: string
  characterCount: string
}

export interface TranscriptionWord {
  id: number
  start: number
  end: number
  text: string
  segmentId: number
}

export interface TranscriptionSegment {
  id: number
  start: number
  end: number
  text: string
  speaker?: number
  words?: TranscriptionWord[] | null
}

export interface MusicModel {
  name: string
  displayName: string
  description: string
  supportedResponseFormats: string[]
}

export interface MusicRequest {
  model: string
  prompt: string
  negative_prompt?: string
  duration?: number
  steps?: number
  seed?: number
  response_format: string
}

export interface MusicMetrics {
  processingTime: string
  rtf: string
  audioDuration: string
}

export interface ServerInfo {
  ttsEnabled: boolean
  asrEnabled: boolean
  musicEnabled?: boolean
  diarEnabled?: boolean
}

export interface StreamMessage {
  type: 'partial' | 'segment' | 'final'
  text: string
  endpoint_final?: boolean
}

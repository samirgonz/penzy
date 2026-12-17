import { useCallback, useEffect, useRef, useState } from "react";

// The browser's own speech recognition (Chrome, Edge, Safari). Nothing is installed or
// paid for; where it's missing, the mic button is simply not shown.

interface RecognitionResultEvent {
  results: ArrayLike<ArrayLike<{ transcript: string }>>;
}

interface Recognition {
  lang: string;
  interimResults: boolean;
  maxAlternatives: number;
  onresult: ((e: RecognitionResultEvent) => void) | null;
  onerror: ((e: { error: string }) => void) | null;
  onend: (() => void) | null;
  start(): void;
  stop(): void;
}

type RecognitionConstructor = new () => Recognition;

function recognitionClass(): RecognitionConstructor | undefined {
  const w = window as unknown as { SpeechRecognition?: RecognitionConstructor; webkitSpeechRecognition?: RecognitionConstructor };
  return w.SpeechRecognition ?? w.webkitSpeechRecognition;
}

export function useSpeech(onTranscript: (text: string) => void) {
  const supported = recognitionClass() !== undefined;
  const [listening, setListening] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const current = useRef<Recognition | null>(null);

  useEffect(() => () => current.current?.stop(), []);

  const start = useCallback(() => {
    const Recognition = recognitionClass();
    if (!Recognition) return;
    const r = new Recognition();
    r.lang = navigator.language || "en-US";
    r.interimResults = false;
    r.maxAlternatives = 1;
    r.onresult = (e) => {
      const text = Array.from(e.results).map((alternatives) => alternatives[0]?.transcript ?? "").join(" ").trim();
      if (text) onTranscript(text);
    };
    r.onerror = (e) =>
      setError(e.error === "not-allowed" ? "Allow the microphone to talk to Penzy." : e.error === "no-speech" ? "Didn't catch that. Try again." : "Couldn't listen. Type it instead.");
    r.onend = () => {
      setListening(false);
      current.current = null;
    };
    setError(null);
    setListening(true);
    current.current = r;
    r.start();
  }, [onTranscript]);

  const stop = useCallback(() => current.current?.stop(), []);

  return { supported, listening, error, start, stop };
}

'use client';

import { useCallback, useEffect, useRef, useState } from 'react';
import { motion, useReducedMotion, useScroll, useSpring, useTransform } from 'framer-motion';
import { Maximize2, Minimize2, Pause, Play, RotateCcw, VolumeX } from 'lucide-react';

type Chapter = {
  readonly id: string;
  readonly index: string;
  readonly title: string;
  readonly subtitle: string;
  readonly startSec: number;
  readonly endSec: number;
};

const CHAPTERS: readonly Chapter[] = [
  { id: 'problem', index: '01', title: 'The Problem', subtitle: 'Shared workspaces', startSec: 0, endSec: 8 },
  { id: 'reveal', index: '02', title: 'Reveal', subtitle: 'Your screen. Your privacy.', startSec: 8, endSec: 16 },
  { id: 'product', index: '03', title: 'Product', subtitle: 'Native Windows 11 shell', startSec: 16, endSec: 30 },
  { id: 'features', index: '04', title: 'Features', subtitle: 'Under 2 ms response', startSec: 30, endSec: 43 },
  { id: 'privacy', index: '05', title: 'Privacy', subtitle: 'Isolated volatile RAM', startSec: 43, endSec: 52 },
  { id: 'finale', index: '06', title: 'Open Source', subtitle: 'MIT licensed on GitHub', startSec: 52, endSec: 60 },
];

const TOTAL_SECONDS = 60;

function formatClock(sec: number): string {
  const whole = Math.max(0, Math.min(TOTAL_SECONDS, Math.floor(sec)));
  const mins = Math.floor(whole / 60);
  const rem = whole % 60;
  return `${mins.toString().padStart(2, '0')}:${rem.toString().padStart(2, '0')}`;
}

export function LaunchFilm() {
  const stageRef = useRef<HTMLDivElement | null>(null);
  const frameRef = useRef<HTMLDivElement | null>(null);
  const videoRef = useRef<HTMLVideoElement | null>(null);
  const userPausedRef = useRef(false);

  const [isPlaying, setIsPlaying] = useState(true);
  const [isFullscreen, setIsFullscreen] = useState(false);
  const [currentTime, setCurrentTime] = useState(0);
  const [duration, setDuration] = useState(TOTAL_SECONDS);

  const prefersReduced = useReducedMotion();

  // Scroll-driven subtle hardware perspective settle on entry
  const { scrollYProgress } = useScroll({
    target: stageRef,
    offset: ['start 92%', 'center 58%'],
  });

  const smoothProgress = useSpring(scrollYProgress, {
    stiffness: 130,
    damping: 26,
    mass: 0.6,
  });

  const frameScale = useTransform(smoothProgress, [0, 1], prefersReduced ? [1, 1] : [0.95, 1]);
  const frameRotateX = useTransform(smoothProgress, [0, 1], prefersReduced ? [0, 0] : [4, 0]);
  const frameOpacity = useTransform(smoothProgress, [0, 0.45, 1], prefersReduced ? [1, 1, 1] : [0.55, 0.9, 1]);

  // Enforce silent playback and track current time cleanly
  useEffect(() => {
    const vid = videoRef.current;
    if (!vid) return;

    vid.muted = true;
    vid.defaultMuted = true;

    const onTimeUpdate = () => setCurrentTime(vid.currentTime || 0);
    const onLoadedMeta = () => {
      if (Number.isFinite(vid.duration) && vid.duration > 0) {
        setDuration(vid.duration);
      }
    };
    const onPlay = () => setIsPlaying(true);
    const onPause = () => setIsPlaying(false);

    vid.addEventListener('timeupdate', onTimeUpdate);
    vid.addEventListener('loadedmetadata', onLoadedMeta);
    vid.addEventListener('play', onPlay);
    vid.addEventListener('pause', onPause);

    return () => {
      vid.removeEventListener('timeupdate', onTimeUpdate);
      vid.removeEventListener('loadedmetadata', onLoadedMeta);
      vid.removeEventListener('play', onPlay);
      vid.removeEventListener('pause', onPause);
    };
  }, []);

  // Auto-pause when scrolled offscreen and resume gently on return
  useEffect(() => {
    const vid = videoRef.current;
    const container = frameRef.current;
    if (!vid || !container) return;

    const observer = new IntersectionObserver(
      ([entry]) => {
        if (!vid) return;
        if (entry.isIntersecting) {
          if (!userPausedRef.current) {
            vid.muted = true;
            void vid.play().catch(() => {});
          }
        } else if (!vid.paused) {
          vid.pause();
        }
      },
      { threshold: 0.25 },
    );

    observer.observe(container);
    return () => observer.disconnect();
  }, []);

  useEffect(() => {
    const onFsChange = () => setIsFullscreen(Boolean(document.fullscreenElement));
    document.addEventListener('fullscreenchange', onFsChange);
    return () => document.removeEventListener('fullscreenchange', onFsChange);
  }, []);

  const togglePlay = useCallback(() => {
    const vid = videoRef.current;
    if (!vid) return;
    if (vid.paused) {
      userPausedRef.current = false;
      vid.muted = true;
      void vid.play().catch(() => {});
    } else {
      userPausedRef.current = true;
      vid.pause();
    }
  }, []);

  const jumpToSecond = useCallback((sec: number) => {
    const vid = videoRef.current;
    if (!vid) return;
    userPausedRef.current = false;
    vid.muted = true;
    vid.currentTime = Math.max(0, Math.min(duration - 0.1, sec + 0.05));
    setCurrentTime(vid.currentTime);
    void vid.play().catch(() => {});
  }, [duration]);

  const handleRestart = useCallback(() => {
    jumpToSecond(0);
  }, [jumpToSecond]);

  const handleScrub = useCallback(
    (e: React.MouseEvent<HTMLDivElement>) => {
      const rect = e.currentTarget.getBoundingClientRect();
      const ratio = Math.max(0, Math.min(1, (e.clientX - rect.left) / rect.width));
      jumpToSecond(ratio * duration);
    },
    [duration, jumpToSecond],
  );

  const toggleFullscreen = useCallback(() => {
    const target = frameRef.current;
    if (!target) return;
    if (document.fullscreenElement) {
      void document.exitFullscreen();
    } else {
      void target.requestFullscreen();
    }
  }, []);

  const activeChapter =
    CHAPTERS.find((c) => currentTime >= c.startSec && currentTime < c.endSec) ??
    CHAPTERS[CHAPTERS.length - 1];

  const overallPercent = Math.max(0, Math.min(100, (currentTime / duration) * 100));

  return (
    <div ref={stageRef} className="mx-auto max-w-6xl px-4 sm:px-6 lg:px-8">
      {/* Section Header */}
      <div className="mx-auto mb-10 max-w-2xl text-center lg:mb-12">
        <span className="font-mono text-xs font-semibold uppercase tracking-widest text-[#90A4B8]">
          60-Second Launch Film
        </span>
        <h2 className="mt-3 text-3xl font-bold tracking-tight text-[#FFFFE3] sm:text-4xl">
          See privacy in <span className="text-[#6D8196]">motion.</span>
        </h2>
        <p className="mt-3 text-base text-[#CBCBCB] sm:text-lg">
          Watch the complete silent product reel — from open-office shoulder surfing to instant hardware-frosted cover on Windows 11.
        </p>
      </div>

      {/* Perspective-Staged Widescreen Cinema Container */}
      <div style={{ perspective: '1400px' }}>
        <motion.div
          ref={frameRef}
          style={{
            scale: frameScale,
            rotateX: frameRotateX,
            opacity: frameOpacity,
          }}
          className="group relative mx-auto max-w-5xl overflow-hidden rounded-2xl border border-[#35373B] bg-[#08090C] p-1.5 shadow-[0_36px_110px_rgba(0,0,0,0.85)] sm:p-2"
        >
          {/* Specular hairline edge along top hardware rim */}
          <div
            aria-hidden="true"
            className="pointer-events-none absolute inset-x-10 top-0 h-px bg-gradient-to-r from-transparent via-[#FFFFE3]/25 to-transparent"
          />

          <div className="relative aspect-video w-full overflow-hidden rounded-xl bg-[#08090C]">
            <video
              ref={videoRef}
              src="/video/gaze-launch.mp4"
              poster="/images/frost-overlay.png"
              muted
              playsInline
              loop
              autoPlay
              preload="metadata"
              onClick={togglePlay}
              aria-label="GAZE 60-second silent product launch film"
              className="h-full w-full cursor-pointer object-cover"
            />

            {/* Top-right subtle silent status badge */}
            <div className="pointer-events-none absolute right-3 top-3 flex items-center gap-2 rounded-full border border-[#35373B]/90 bg-[#0D0F14]/80 px-3 py-1 backdrop-blur-sm sm:right-4 sm:top-4">
              <span
                className={`h-1.5 w-1.5 rounded-full ${
                  isPlaying ? 'bg-[#FFFFE3]' : 'bg-[#6D8196]'
                }`}
              />
              <VolumeX className="h-3 w-3 text-[#90A4B8]" />
              <span className="font-mono text-[10px] font-semibold uppercase tracking-wider text-[#CBCBCB]">
                Silent Reel
              </span>
            </div>

            {/* Subtle Center Pause State Indicator (only when paused) */}
            {!isPlaying && (
              <button
                type="button"
                onClick={togglePlay}
                aria-label="Resume silent launch film"
                className="absolute inset-0 flex items-center justify-center bg-[#08090C]/35 transition hover:bg-[#08090C]/25"
              >
                <span className="inline-flex h-16 w-16 items-center justify-center rounded-full border border-[#FFFFE3]/30 bg-[#161719]/90 text-[#FFFFE3] shadow-2xl transition-transform hover:scale-105">
                  <Play className="ml-1 h-7 w-7 fill-[#FFFFE3]" />
                </span>
              </button>
            )}

            {/* Bottom Floating Cinema Scrubber & HUD */}
            <div className="absolute inset-x-0 bottom-0 bg-gradient-to-t from-[#08090C]/95 via-[#08090C]/65 to-transparent px-3 pb-3 pt-10 opacity-95 transition-opacity sm:px-5 sm:pb-4">
              {/* Interactive Scrubbing Track with Chapter Markers */}
              <div
                role="slider"
                tabIndex={0}
                aria-label="Seek video timeline"
                aria-valuemin={0}
                aria-valuemax={Math.round(duration)}
                aria-valuenow={Math.round(currentTime)}
                onClick={handleScrub}
                onKeyDown={(e) => {
                  if (e.key === 'ArrowRight') jumpToSecond(currentTime + 5);
                  if (e.key === 'ArrowLeft') jumpToSecond(currentTime - 5);
                }}
                className="relative mb-3 flex h-3 cursor-pointer items-center"
              >
                <div className="relative h-1 w-full overflow-hidden rounded-full bg-[#FFFFE3]/15 transition-all group-hover:h-1.5">
                  <div
                    className="h-full rounded-full bg-[#FFFFE3] transition-[width] duration-100"
                    style={{ width: `${overallPercent}%` }}
                  />
                  {/* Chapter divider notches */}
                  {CHAPTERS.slice(1).map((ch) => (
                    <span
                      key={ch.id}
                      aria-hidden="true"
                      style={{ left: `${(ch.startSec / TOTAL_SECONDS) * 100}%` }}
                      className="absolute top-0 bottom-0 w-px bg-[#08090C]/90"
                    />
                  ))}
                </div>
              </div>

              {/* Compact Bottom Controls Row */}
              <div className="flex flex-wrap items-center justify-between gap-3">
                <div className="flex items-center gap-2 sm:gap-3">
                  <button
                    type="button"
                    onClick={togglePlay}
                    aria-label={isPlaying ? 'Pause video' : 'Play video'}
                    className="inline-flex h-8 w-8 items-center justify-center rounded-lg border border-[#35373B] bg-[#161719]/90 text-[#FFFFE3] transition hover:border-[#6D8196]"
                  >
                    {isPlaying ? (
                      <Pause className="h-3.5 w-3.5" />
                    ) : (
                      <Play className="ml-0.5 h-3.5 w-3.5" />
                    )}
                  </button>

                  <button
                    type="button"
                    onClick={handleRestart}
                    aria-label="Restart film from beginning"
                    className="inline-flex h-8 w-8 items-center justify-center rounded-lg border border-[#35373B] bg-[#161719]/90 text-[#CBCBCB] transition hover:border-[#6D8196] hover:text-[#FFFFE3]"
                  >
                    <RotateCcw className="h-3.5 w-3.5" />
                  </button>

                  <span className="font-mono text-xs tabular-nums text-[#CBCBCB]">
                    {formatClock(currentTime)} <span className="text-[#6D8196]">/</span>{' '}
                    {formatClock(duration)}
                  </span>

                  <span className="hidden items-center gap-1.5 rounded-md border border-[#35373B] bg-[#161719]/80 px-2.5 py-1 font-mono text-[11px] text-[#FFFFE3] sm:inline-flex">
                    <span className="text-[#90A4B8]">{activeChapter.index}</span>
                    <span>{activeChapter.title}</span>
                  </span>
                </div>

                <button
                  type="button"
                  onClick={toggleFullscreen}
                  aria-label={isFullscreen ? 'Exit fullscreen' : 'Enter fullscreen'}
                  className="inline-flex h-8 w-8 items-center justify-center rounded-lg border border-[#35373B] bg-[#161719]/90 text-[#CBCBCB] transition hover:border-[#6D8196] hover:text-[#FFFFE3]"
                >
                  {isFullscreen ? (
                    <Minimize2 className="h-3.5 w-3.5" />
                  ) : (
                    <Maximize2 className="h-3.5 w-3.5" />
                  )}
                </button>
              </div>
            </div>
          </div>
        </motion.div>
      </div>

      {/* Synchronized Interactive 6-Chapter Ribbon */}
      <div className="mx-auto mt-5 grid max-w-5xl grid-cols-2 gap-2.5 sm:grid-cols-3 lg:grid-cols-6">
        {CHAPTERS.map((ch) => {
          const isActive = activeChapter.id === ch.id;
          const chapterSpan = ch.endSec - ch.startSec;
          const chapterFill =
            currentTime >= ch.endSec
              ? 100
              : currentTime <= ch.startSec
                ? 0
                : ((currentTime - ch.startSec) / chapterSpan) * 100;

          return (
            <button
              key={ch.id}
              type="button"
              onClick={() => jumpToSecond(ch.startSec)}
              className={`relative overflow-hidden rounded-xl border px-3 py-2.5 text-left transition ${
                isActive
                  ? 'border-[#6D8196] bg-[#1E2024]'
                  : 'border-[#2B2D31] bg-[#161719]/90 hover:border-[#4A4A4A]'
              }`}
            >
              {/* Top fill progress hairline inside each chapter button */}
              <div
                aria-hidden="true"
                className="absolute inset-x-0 top-0 h-0.5 bg-[#FFFFE3]/10"
              >
                <div
                  className="h-full bg-[#FFFFE3] transition-[width] duration-150"
                  style={{ width: `${chapterFill}%` }}
                />
              </div>

              <div className="flex items-center justify-between font-mono text-[10px] font-semibold uppercase tracking-wider">
                <span className={isActive ? 'text-[#FFFFE3]' : 'text-[#90A4B8]'}>
                  {ch.index}
                </span>
                <span className="tabular-nums text-[#8C9097]">
                  {formatClock(ch.startSec)}
                </span>
              </div>
              <div
                className={`mt-1 text-xs font-semibold ${
                  isActive ? 'text-[#FFFFE3]' : 'text-[#CBCBCB]'
                }`}
              >
                {ch.title}
              </div>
              <div className="mt-0.5 truncate text-[11px] text-[#8C9097]">
                {ch.subtitle}
              </div>
            </button>
          );
        })}
      </div>
    </div>
  );
}

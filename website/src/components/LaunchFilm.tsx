'use client';

import { useCallback, useEffect, useRef, useState } from 'react';
import { motion, useReducedMotion } from 'framer-motion';
import { Maximize2, Minimize2, Pause, Play, RotateCcw } from 'lucide-react';

const TOTAL_SECONDS = 60;

function formatClock(sec: number): string {
  const whole = Math.max(0, Math.min(TOTAL_SECONDS, Math.floor(sec)));
  const mins = Math.floor(whole / 60);
  const rem = whole % 60;
  return `${mins.toString().padStart(2, '0')}:${rem.toString().padStart(2, '0')}`;
}

export function LaunchFilm() {
  const frameRef = useRef<HTMLDivElement | null>(null);
  const videoRef = useRef<HTMLVideoElement | null>(null);
  const userPausedRef = useRef(false);

  const [isPlaying, setIsPlaying] = useState(true);
  const [isFullscreen, setIsFullscreen] = useState(false);
  const [currentTime, setCurrentTime] = useState(0);
  const [duration, setDuration] = useState(TOTAL_SECONDS);

  const prefersReduced = useReducedMotion();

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
      { threshold: 0.2 },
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

  const seekTo = useCallback(
    (sec: number) => {
      const vid = videoRef.current;
      if (!vid) return;
      userPausedRef.current = false;
      vid.muted = true;
      vid.currentTime = Math.max(0, Math.min(duration - 0.1, sec));
      setCurrentTime(vid.currentTime);
      void vid.play().catch(() => {});
    },
    [duration],
  );

  const handleScrub = useCallback(
    (e: React.MouseEvent<HTMLDivElement>) => {
      const rect = e.currentTarget.getBoundingClientRect();
      const ratio = Math.max(0, Math.min(1, (e.clientX - rect.left) / rect.width));
      seekTo(ratio * duration);
    },
    [duration, seekTo],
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

  const progressPercent = Math.max(0, Math.min(100, (currentTime / duration) * 100));

  return (
    <div className="w-full min-w-0">
      <motion.div
        ref={frameRef}
        initial={prefersReduced ? false : { opacity: 0, y: 14, scale: 0.985 }}
        animate={{ opacity: 1, y: 0, scale: 1 }}
        transition={{ duration: 0.45, ease: [0.16, 1, 0.3, 1] }}
        className="group relative w-full overflow-hidden rounded-2xl border border-[#4A4A4A] bg-[#08090C] p-1.5 shadow-[0_30px_90px_rgba(0,0,0,0.75)]"
      >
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
            preload="auto"
            onClick={togglePlay}
            aria-label="GAZE 60-second silent launch film"
            className="h-full w-full cursor-pointer object-cover"
          />

          {!isPlaying && (
            <button
              type="button"
              onClick={togglePlay}
              aria-label="Resume silent launch film"
              className="absolute inset-0 flex items-center justify-center bg-[#08090C]/35 transition hover:bg-[#08090C]/20"
            >
              <span className="inline-flex h-14 w-14 items-center justify-center rounded-full border border-[#FFFFE3]/30 bg-[#161719]/90 text-[#FFFFE3] shadow-2xl transition-transform hover:scale-105">
                <Play className="ml-0.5 h-6 w-6 fill-[#FFFFE3]" />
              </span>
            </button>
          )}

          {/* Hairline progress indicator always pinned softly along bottom edge */}
          <div
            aria-hidden="true"
            className="pointer-events-none absolute inset-x-0 bottom-0 h-[2px] bg-[#FFFFE3]/10 transition-opacity duration-200 group-hover:opacity-0"
          >
            <div
              className="h-full bg-[#FFFFE3]/80 transition-[width] duration-150"
              style={{ width: `${progressPercent}%` }}
            />
          </div>

          {/* Subtle controls shown on hover / focus / pause */}
          <div
            className={`absolute inset-x-0 bottom-0 bg-gradient-to-t from-[#08090C]/92 via-[#08090C]/55 to-transparent px-3.5 pb-3 pt-10 transition-opacity duration-200 ${
              isPlaying ? 'opacity-0 focus-within:opacity-100 group-hover:opacity-100' : 'opacity-100'
            }`}
          >
            <div
              role="slider"
              tabIndex={0}
              aria-label="Seek video timeline"
              aria-valuemin={0}
              aria-valuemax={Math.round(duration)}
              aria-valuenow={Math.round(currentTime)}
              onClick={handleScrub}
              onKeyDown={(e) => {
                if (e.key === 'ArrowRight') seekTo(currentTime + 5);
                if (e.key === 'ArrowLeft') seekTo(currentTime - 5);
              }}
              className="mb-2.5 flex h-3 cursor-pointer items-center"
            >
              <div className="h-1 w-full overflow-hidden rounded-full bg-[#FFFFE3]/20">
                <div
                  className="h-full rounded-full bg-[#FFFFE3] transition-[width] duration-100"
                  style={{ width: `${progressPercent}%` }}
                />
              </div>
            </div>

            <div className="flex items-center justify-between gap-2">
              <div className="flex items-center gap-2">
                <button
                  type="button"
                  onClick={togglePlay}
                  aria-label={isPlaying ? 'Pause video' : 'Play video'}
                  className="inline-flex h-7 w-7 items-center justify-center rounded-md border border-[#35373B] bg-[#161719]/90 text-[#FFFFE3] transition hover:border-[#6D8196]"
                >
                  {isPlaying ? (
                    <Pause className="h-3.5 w-3.5" />
                  ) : (
                    <Play className="ml-0.5 h-3.5 w-3.5" />
                  )}
                </button>

                <button
                  type="button"
                  onClick={() => seekTo(0)}
                  aria-label="Restart video"
                  className="inline-flex h-7 w-7 items-center justify-center rounded-md border border-[#35373B] bg-[#161719]/90 text-[#CBCBCB] transition hover:border-[#6D8196] hover:text-[#FFFFE3]"
                >
                  <RotateCcw className="h-3 w-3" />
                </button>

                <span className="font-mono text-[11px] tabular-nums text-[#CBCBCB]">
                  {formatClock(currentTime)} <span className="text-[#6D8196]">/</span>{' '}
                  {formatClock(duration)}
                </span>
              </div>

              <button
                type="button"
                onClick={toggleFullscreen}
                aria-label={isFullscreen ? 'Exit fullscreen' : 'Enter fullscreen'}
                className="inline-flex h-7 w-7 items-center justify-center rounded-md border border-[#35373B] bg-[#161719]/90 text-[#CBCBCB] transition hover:border-[#6D8196] hover:text-[#FFFFE3]"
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

      <p className="mt-3 text-center text-xs text-[#A6AAB0] sm:text-left">
        60-second silent launch film · Captured directly from GAZE on Windows 11.
      </p>
    </div>
  );
}

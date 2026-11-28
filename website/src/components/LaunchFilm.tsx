'use client';

import { useEffect, useRef, useState } from 'react';
import { motion, useReducedMotion } from 'framer-motion';

const TOTAL_SECONDS = 60;

export function LaunchFilm() {
  const frameRef = useRef<HTMLDivElement | null>(null);
  const videoRef = useRef<HTMLVideoElement | null>(null);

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

    vid.addEventListener('timeupdate', onTimeUpdate);
    vid.addEventListener('loadedmetadata', onLoadedMeta);

    return () => {
      vid.removeEventListener('timeupdate', onTimeUpdate);
      vid.removeEventListener('loadedmetadata', onLoadedMeta);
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
          vid.muted = true;
          void vid.play().catch(() => {});
        } else if (!vid.paused) {
          vid.pause();
        }
      },
      { threshold: 0.2 },
    );

    observer.observe(container);
    return () => observer.disconnect();
  }, []);

  const progressPercent = Math.max(0, Math.min(100, (currentTime / duration) * 100));

  return (
    <div className="w-full min-w-0">
      <motion.div
        ref={frameRef}
        initial={prefersReduced ? false : { opacity: 0, y: 14, scale: 0.985 }}
        animate={{ opacity: 1, y: 0, scale: 1 }}
        transition={{ duration: 0.45, ease: [0.16, 1, 0.3, 1] }}
        className="relative w-full overflow-hidden rounded-2xl border border-[#4A4A4A] bg-[#08090C] p-1.5 shadow-[0_30px_90px_rgba(0,0,0,0.75)]"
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
            aria-label="GAZE 60-second silent launch film"
            className="h-full w-full object-cover"
          />

          <div
            aria-hidden="true"
            className="pointer-events-none absolute inset-x-0 bottom-0 h-[3px] bg-[#FFFFE3]/10"
          >
            <div
              className="h-full bg-[#FFFFE3]/85 transition-[width] duration-200 ease-linear"
              style={{ width: `${progressPercent}%` }}
            />
          </div>
        </div>
      </motion.div>
    </div>
  );
}

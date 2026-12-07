import { useCallback, useEffect, useState, type ReactNode } from "react";
import classNames from "classnames";

export interface HeroSlide {
  id: string;
  // a short name for the dots, read by screen readers
  label: string;
  // extra background class for the slide, such as "hero-slide-journey"
  className?: string;
  content: ReactNode;
}

const INTERVAL_MS = 8000;

// the home page hero as slides: moves on by itself every few seconds, pauses while the pointer or focus is on it,
// and stays still for people who ask for reduced motion
export default function HeroCarousel({ slides }: { slides: HeroSlide[] }) {
  const [index, setIndex] = useState(0);
  const [paused, setPaused] = useState(false);
  const count = slides.length;

  const go = useCallback((i: number) => setIndex(((i % count) + count) % count), [count]);

  // restarts after every change, so a click on a dot gets a full 8 seconds too
  useEffect(() => {
    if (paused || count < 2 || window.matchMedia("(prefers-reduced-motion: reduce)").matches) return;
    const timer = setTimeout(() => setIndex((i) => (i + 1) % count), INTERVAL_MS);
    return () => clearTimeout(timer);
  }, [paused, count, index]);

  return (
    <section
      className="hero-bg border-b border-white/10"
      aria-roledescription="carousel"
      aria-label="Featured"
      onMouseEnter={() => setPaused(true)}
      onMouseLeave={() => setPaused(false)}
      onFocus={() => setPaused(true)}
      onBlur={() => setPaused(false)}
      onKeyDown={(e) => {
        if (e.key === "ArrowRight") go(index + 1);
        if (e.key === "ArrowLeft") go(index - 1);
      }}
    >
      {/* every slide sits in the same grid cell, so the hero is as tall as the tallest one and nothing jumps */}
      <div className="grid">
        {slides.map((s, i) => (
          <div
            key={s.id}
            role="group"
            aria-roledescription="slide"
            aria-label={`${i + 1} of ${count}: ${s.label}`}
            aria-hidden={i !== index}
            inert={i !== index}
            className={classNames("hero-slide [grid-area:1/1]", s.className, i === index && "is-active")}
          >
            {s.content}
          </div>
        ))}
      </div>

      {count > 1 && (
        <div className="absolute bottom-6 left-0 right-0 z-10">
          <div className="mx-auto max-w-[1136px] px-4 flex items-center gap-3">
            <button type="button" className="hero-arrow" aria-label="Previous slide" onClick={() => go(index - 1)}>‹</button>
            <div className="flex gap-2">
              {slides.map((s, i) => (
                <button key={s.id} type="button" aria-label={`Show ${s.label}`} aria-current={i === index}
                  className={classNames("hero-dot", i === index && "is-active")} onClick={() => go(i)} />
              ))}
            </div>
            <button type="button" className="hero-arrow" aria-label="Next slide" onClick={() => go(index + 1)}>›</button>
          </div>
        </div>
      )}
    </section>
  );
}

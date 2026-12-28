import { useEffect, useRef, type CSSProperties } from "react";
import "./meet-the-elite.css";

/*
 * "Meet the Elite" coaches section, from design-handoff/meet-the-elite.
 * Assets are in public/coaches/. Values still in [brackets] are placeholders: they're hidden on the page
 * until they're filled in (see the TODOs).
 */

// a stat still waiting for a real value, such as "[0]"
const isPlaceholder = (s: string) => /\[[^\]]*\]/.test(s);

type Stat = { value: string; label: string; accent?: boolean };

type Coach = {
  name: string;
  role: string;
  accent: string;
  highlight: { strong: string; rest: string };
  stats: Stat[];
};

const coaches: Record<"dopamine" | "awaken", Coach> = {
  dopamine: {
    name: "Dopamine",
    role: "Mage specialist · NA · English",
    accent: "#3fc7eb",
    highlight: { strong: "5th place", rest: "AWC 2022 NA Circuit with Novus" },
    stats: [
      { value: "10×", label: "Rank 1 titles", accent: true },
      { value: "3516", label: "Peak rating" },
      { value: "[0]+ yrs", label: "Coaching" }, // TODO: fill in
    ],
  },
  awaken: {
    name: "Awaken",
    role: "Multi-class healer · NA · English",
    accent: "#ffc93c",
    highlight: { strong: "4th place · Grand Finalist", rest: "AWC The War Within Season 3" },
    stats: [
      { value: "5×", label: "Rank 1 titles", accent: true },
      { value: "3346", label: "Peak rating" },
      { value: "[0]", label: "Healers at R1" }, // TODO: fill in
    ],
  },
};

function TrophyIcon({ color }: { color: string }) {
  return (
    <svg width="20" height="20" viewBox="0 0 24 24" fill="none" stroke={color} strokeWidth="2"
      strokeLinecap="round" strokeLinejoin="round" aria-hidden="true" className="mte-icon-trophy">
      <path d="M8 21h8M12 17v4M7 4h10v5a5 5 0 0 1-10 0V4z" />
      <path d="M17 5h3v2a3 3 0 0 1-3 3M7 5H4v2a3 3 0 0 0 3 3" />
    </svg>
  );
}

function CoachBody({ c }: { c: Coach }) {
  const stats = c.stats.filter((s) => !isPlaceholder(s.value));
  return (
    <div className="mte-body" style={{ "--mte-accent": c.accent } as CSSProperties}>
      <div className="mte-title">
        <h3 className="mte-name">{c.name}</h3>
        <span className="mte-badge">Elite coach</span>
      </div>
      <span className="mte-role">{c.role}</span>

      <div className="mte-stats" style={{ "--mte-stat-count": stats.length } as CSSProperties}>
        {stats.map((s) => (
          <div className="mte-stat" key={s.label}>
            <span className="mte-stat-value" style={s.accent ? { color: c.accent } : undefined}>{s.value}</span>
            <span className="mte-stat-label">{s.label}</span>
          </div>
        ))}
      </div>

      <div className="mte-highlight">
        <TrophyIcon color={c.accent} />
        <span>
          <strong>{c.highlight.strong}</strong> · {c.highlight.rest}
        </span>
      </div>
    </div>
  );
}

// Awaken's MP4 is 840×720; the top 240px is a black band with only her head in it, the scene starts below
const VIDEO_W = 840;
const BAND_H = 240;
// the band's last row is a bright edge left by compression: the upper canvas stops short of it, or it shows as a line
const ABOVE_END = BAND_H - 1;
// the only part of the band with anything in it (she stays inside it for the whole loop), plus the few rows below that
// the upper canvas shows. Only these pixels have their black removed
const KEY = { x: 316, y: 90, w: 392, h: 156 };

// How each brightness becomes transparency: black is clear, KEY_SOLID and up is solid. In between, the colour is
// brightened by as much as it's faded, so smoke and soft edges keep their look on a dark page.
const KEY_CLEAR = 3, KEY_SOLID = 32;
const keyAlpha = new Uint8ClampedArray(256);
const keyGain = new Float32Array(256);
for (let v = 0; v < 256; v++) {
  const a = Math.min(1, Math.max(0, (v - KEY_CLEAR) / (KEY_SOLID - KEY_CLEAR)));
  keyAlpha[v] = a * 255;
  keyGain[v] = a ? 1 / a : 0;
}

function removeBlack({ data }: ImageData) {
  for (let i = 0; i < data.length; i += 4) {
    const v = Math.max(data[i], data[i + 1], data[i + 2]);
    if (v >= KEY_SOLID) continue;
    const gain = keyGain[v];
    data[i] *= gain;
    data[i + 1] *= gain;
    data[i + 2] *= gain;
    data[i + 3] = keyAlpha[v];
  }
}

/**
 * Awaken's head rises above the card. One hidden <video> is painted into two canvases every frame: one above the card
 * (the band, where her head is) and one inside the rounded card (the scene). Drawing both from the same frame means
 * the two halves can never drift apart and tear across her figure, as two separate <video>s did.
 * The band's black is made transparent here, pixel by pixel. It used to be hidden with mix-blend-mode, which phones
 * don't always apply, leaving a black box around her head.
 */
function AwakenMedia() {
  const video = useRef<HTMLVideoElement>(null);
  const above = useRef<HTMLCanvasElement>(null);
  const inside = useRef<HTMLCanvasElement>(null);

  useEffect(() => {
    const v = video.current, top = above.current, body = inside.current;
    if (!v || !top || !body) return;
    const topCtx = top.getContext("2d"), bodyCtx = body.getContext("2d");
    const keyed = document.createElement("canvas");
    keyed.width = KEY.w;
    keyed.height = KEY.h;
    const keyedCtx = keyed.getContext("2d", { willReadFrequently: true });
    if (!topCtx || !bodyCtx || !keyedCtx) return;

    let stopped = false;
    let visible = true;
    let handle = 0;
    let still: HTMLImageElement | null = null;

    // sizes a canvas to its box (sharp on high-DPI screens, up to twice the CSS size: the video has no more detail
    // than that) and clears it. False while the box has no size
    const dpr = () => Math.min(window.devicePixelRatio || 1, 2);
    const fit = (ctx: CanvasRenderingContext2D) => {
      const { canvas } = ctx;
      const w = Math.round(canvas.clientWidth * dpr()), h = Math.round(canvas.clientHeight * dpr());
      if (!w || !h) return false;
      if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h; }
      ctx.clearRect(0, 0, w, h);
      return true;
    };
    const paint = () => {
      // the still stands in until the video has a frame
      const source = v.readyState >= 2 ? v : still;
      if (stopped || !visible || !source || !fit(topCtx) || !fit(bodyCtx)) return;
      // video pixels per CSS pixel of card width
      const scale = VIDEO_W / body.clientWidth;

      // above the card: the band, lined up with the canvas's bottom edge. It reaches one CSS pixel into the card (see
      // the CSS), so it shows one pixel's worth of extra rows and her face carries on without a gap
      keyedCtx.drawImage(source, KEY.x, KEY.y, KEY.w, KEY.h, 0, 0, KEY.w, KEY.h);
      const pixels = keyedCtx.getImageData(0, 0, KEY.w, KEY.h);
      removeBlack(pixels);
      keyedCtx.putImageData(pixels, 0, 0);
      const zoom = top.width / VIDEO_W;
      topCtx.drawImage(keyed, KEY.x * zoom, top.height - (ABOVE_END + scale - KEY.y) * zoom, KEY.w * zoom, KEY.h * zoom);

      // inside the card: the scene, from its first row down
      bodyCtx.drawImage(source, 0, BAND_H, VIDEO_W, body.clientHeight * scale, 0, 0, body.width, body.height);
    };

    const hasFrameCallback = "requestVideoFrameCallback" in v;
    const schedule = () => {
      handle = hasFrameCallback ? v.requestVideoFrameCallback(draw) : requestAnimationFrame(draw);
    };
    const draw = () => {
      if (stopped) return;
      paint();
      schedule();
    };

    // autoplay can be refused (iOS Low Power Mode): show a still, and start the video at the first tap
    const play = () => { v.play().then(stopWaiting, () => {}); };
    const stopWaiting = () => {
      document.removeEventListener("touchend", play);
      document.removeEventListener("click", play);
    };
    v.muted = true;
    v.play().catch(() => {
      if (stopped) return;
      const img = new Image();
      img.onload = () => { still = img; paint(); };
      img.src = "/coaches/awaken-still.webp";
      document.addEventListener("touchend", play);
      document.addEventListener("click", play);
    });

    // a video that isn't playing has no new frames to repaint it
    v.addEventListener("loadeddata", paint);
    const resized = new ResizeObserver(paint);
    resized.observe(body);
    // nothing is painted while she's off screen
    const seen = new IntersectionObserver((entries) => {
      visible = entries[entries.length - 1].isIntersecting;
      paint();
    }, { rootMargin: "200px" });
    seen.observe(body);
    schedule();

    return () => {
      stopped = true;
      stopWaiting();
      v.removeEventListener("loadeddata", paint);
      resized.disconnect();
      seen.disconnect();
      if (hasFrameCallback) v.cancelVideoFrameCallback(handle);
      else cancelAnimationFrame(handle);
    };
  }, []);

  return (
    <div className="mte-media mte-media-awaken">
      <video ref={video} className="mte-awaken-source" src="/coaches/awaken-loop.mp4"
        autoPlay muted loop playsInline preload="auto" aria-hidden="true" />
      <div className="mte-awaken-above" aria-hidden="true"><canvas ref={above} /></div>
      <div className="mte-awaken-inside" aria-hidden="true"><canvas ref={inside} /></div>
    </div>
  );
}

export default function MeetTheElite() {
  return (
    <section id="coaches" className="mte scroll-mt-16" aria-labelledby="mte-heading">
      <div className="mte-wrap">
        <header className="mte-header">
          <div className="mte-intro">
            <span className="mte-eyebrow">Our coaches</span>
            <h2 id="mte-heading" className="mte-h">Meet the elite</h2>
            <p className="mte-lede">
              Every lead coach has competed in the Arena World Championship and holds multiple Rank 1 titles.
            </p>
          </div>
          <div className="mte-totals">
            <div><span className="mte-total-value">15×</span><span className="mte-total-label">Combined Rank 1</span></div>
            <div><span className="mte-total-value">100+</span><span className="mte-total-label">Clients coached</span></div>
          </div>
        </header>

        <div className="mte-grid">
          <article className="mte-card">
            <div className="mte-media mte-media-dopamine">
              <img src="/coaches/dopamine-banner.png"
                alt="Dopamine banner: his Mage character in gold armor, with his Twitter handle dopaminex_ and Twitch channel ttv/dopaminex" />
            </div>
            <CoachBody c={coaches.dopamine} />
          </article>

          <article className="mte-card mte-card-overflow">
            <AwakenMedia />
            <CoachBody c={coaches.awaken} />
          </article>
        </div>
      </div>
    </section>
  );
}

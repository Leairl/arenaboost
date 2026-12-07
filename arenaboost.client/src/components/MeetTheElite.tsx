import { useEffect, useRef, type CSSProperties } from "react";
import "./meet-the-elite.css";

/*
 * "Meet the Elite" coaches section, from design-handoff/meet-the-elite.
 * Assets are in public/coaches/. Values still in [brackets] are placeholders: they're hidden on the page
 * until they're filled in (see the TODOs).
 */

// a stat or sentence still waiting for a real value, such as "[0]"
const isPlaceholder = (s: string) => /\[[^\]]*\]/.test(s);

type Stat = { value: string; label: string; accent?: boolean };

type Coach = {
  name: string;
  role: string;
  accent: string;
  badge: { text: string; bg: string; border: string };
  highlight: { strong: string; rest: string; bg: string; border: string; text: string };
  stats: Stat[];
  bio: string;
  tags: string[];
  vodsUrl: string;
};

const coaches: Record<"dopamine" | "awaken", Coach> = {
  dopamine: {
    name: "Dopamine",
    role: "Mage specialist · NA · English",
    accent: "#3FC7EB",
    badge: { text: "#9FDDF0", bg: "#10283A", border: "#22506A" },
    highlight: {
      strong: "5th place",
      rest: "AWC 2022 NA Circuit with Novus",
      bg: "#12202C",
      border: "#22506A",
      text: "#D4E6F0",
    },
    stats: [
      { value: "10×", label: "Rank 1 titles", accent: true },
      { value: "3516", label: "Peak rating" },
      { value: "[0]+ yrs", label: "Coaching" }, // TODO: fill in
    ],
    bio: "A 10× Rank 1 Mage and AWC competitor who has helped many clients earn the PvP rewards they were chasing. Specializes in [setups, kiting, crowd-control chains].", // TODO: fill in specialties
    tags: ["Frost", "Fire", "2v2 & 3v3", "Solo Shuffle"],
    vodsUrl: "https://www.twitch.tv/dopaminex/videos",
  },
  awaken: {
    name: "Awaken",
    role: "Multi-class healer · NA · English",
    accent: "#4ADE80",
    badge: { text: "#A7EFC2", bg: "#0F2A1B", border: "#245A3A" },
    highlight: {
      strong: "3rd place",
      rest: "AWC The War Within Season 3, NA Cup #1 (2025)",
      bg: "#10241A",
      border: "#245A3A",
      text: "#D4F0DE",
    },
    stats: [
      { value: "5×", label: "Rank 1 titles", accent: true },
      { value: "3346", label: "Peak rating" },
      { value: "[0]", label: "Healers at R1" }, // TODO: fill in
    ],
    bio: "A 5× Rank 1 healer and AWC top-3 finisher across multiple classes, so Awaken can coach whichever healer you play and show your DPS how to play around you.",
    tags: ["Discipline", "Holy Priest", "Mistweaver", "Holy Paladin", "2v2 & 3v3", "Solo Shuffle"],
    vodsUrl: "https://www.twitch.tv/awakentv/videos",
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
  // drop any sentence of the bio that still has a placeholder in it
  const bio = c.bio.split(/(?<=\.)\s+/).filter((sentence) => !isPlaceholder(sentence)).join(" ");
  return (
    <div className="mte-body">
      <div className="mte-title">
        <h3 className="mte-name">{c.name}</h3>
        <span className="mte-badge" style={{ color: c.badge.text, background: c.badge.bg, borderColor: c.badge.border }}>
          Elite coach
        </span>
      </div>
      <span className="mte-role">{c.role}</span>

      <div className="mte-stats" style={{ "--mte-stat-count": stats.length } as CSSProperties}>
        {stats.map((s) => (
          <div className="mte-stat" key={s.label}>
            <span className="mte-stat-value" style={{ color: s.accent ? c.accent : "#FFFFFF" }}>{s.value}</span>
            <span className="mte-stat-label">{s.label}</span>
          </div>
        ))}
      </div>

      <div className="mte-highlight" style={{ background: c.highlight.bg, borderColor: c.highlight.border }}>
        <TrophyIcon color={c.accent} />
        <span style={{ color: c.highlight.text }}>
          <strong>{c.highlight.strong}</strong> · {c.highlight.rest}
        </span>
      </div>

      <p className="mte-bio">{bio}</p>

      <div className="mte-tags">
        {c.tags.map((t) => <span className="mte-tag" key={t}>{t}</span>)}
      </div>

      <a className="mte-vods" href={c.vodsUrl} target="_blank" rel="noopener noreferrer">Watch VODs</a>
    </div>
  );
}

// Awaken's MP4 is 840×720; the top 240px is a black band with only her head in it, the scene starts below
const VIDEO_W = 840;
const BAND_H = 240;
// where the head canvas stops and the in-card scene starts. A few rows above the band's end, because compression
// smears the lighter scene into the band's last rows; those aren't pure black, so above the card they'd show as a line
const SPLIT = BAND_H - 6;

/**
 * Awaken's head rises above the card. One hidden <video> is painted into two canvases every frame: one above the card
 * (the band, where her head is) and one inside the rounded card (the scene). Drawing both from the same frame means
 * the two halves can never drift apart and tear across her figure, as two separate <video>s did.
 */
function AwakenMedia() {
  const video = useRef<HTMLVideoElement>(null);
  const above = useRef<HTMLCanvasElement>(null);
  const inside = useRef<HTMLCanvasElement>(null);

  useEffect(() => {
    const v = video.current, top = above.current, body = inside.current;
    if (!v || !top || !body) return;
    v.muted = true;
    v.play().catch(() => {});

    let stopped = false;
    let handle = 0;
    // sizes a canvas to its box (sharp on high-DPI screens) and copies video rows sy..sy+sh into it at the video's
    // own proportions, lined up with the canvas's bottom edge
    const paint = (canvas: HTMLCanvasElement, sy: number, sh: number, scale: number) => {
      const dpr = window.devicePixelRatio || 1;
      const w = Math.round(canvas.clientWidth * dpr), h = Math.round(canvas.clientHeight * dpr);
      if (!w || !h) return;
      if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h; }
      const ctx = canvas.getContext("2d");
      if (!ctx) return;
      const dh = Math.round((sh / scale) * dpr);
      ctx.clearRect(0, 0, w, h);
      ctx.drawImage(v, 0, sy, VIDEO_W, sh, 0, h - dh, w, dh);
    };
    const draw = () => {
      if (stopped) return;
      if (v.readyState >= 2) {
        // video pixels per CSS pixel of card width
        const scale = VIDEO_W / (body.clientWidth || 1);
        // above the card: as much of the band as fits in its box, ending at the split
        const aboveH = Math.min(SPLIT, top.clientHeight * scale);
        paint(top, SPLIT - aboveH, aboveH, scale);
        // inside the card: from the split down, so the scene's smeared top rows stay inside the rounded card
        paint(body, SPLIT, body.clientHeight * scale, scale);
      }
      schedule();
    };
    const schedule = () => {
      handle = "requestVideoFrameCallback" in v
        ? v.requestVideoFrameCallback(draw)
        : requestAnimationFrame(draw);
    };
    schedule();
    return () => {
      stopped = true;
      if ("cancelVideoFrameCallback" in v) v.cancelVideoFrameCallback(handle);
      cancelAnimationFrame(handle);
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
    <section id="coaches" className="mte scroll-mt-16 border-t border-white/10" aria-labelledby="mte-heading">
      <div className="mte-wrap">
        <header className="mte-header">
          <div className="mte-intro">
            <span className="mte-eyebrow">Our coaches</span>
            <h2 id="mte-heading" className="mte-h">Meet the elite</h2>
            <p className="mte-lede">
              Every lead coach has competed in the Arena World Championship and holds multiple Rank 1 titles.
              We hold every session to that standard, so you get started faster and reach your goal sooner.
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

        <div className="mte-values">
          <div className="mte-value">
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="#6FA8FF" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d="M12 21s-7-4.5-7-10a4 4 0 0 1 7-2.6A4 4 0 0 1 19 11c0 5.5-7 10-7 10z" /></svg>
            <div><span className="mte-value-title">Respectful, every session</span></div>
          </div>
          <div className="mte-value">
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="#6FA8FF" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d="M4 19V5M4 19h16M8 15l4-4 3 3 5-6" /></svg>
            <div><span className="mte-value-title">Feedback that sticks</span></div>
          </div>
          <div className="mte-value">
            <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="#6FA8FF" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><circle cx="12" cy="12" r="9" /><path d="M12 7v5l3 2" /></svg>
            <div><span className="mte-value-title">Current-patch knowledge</span></div>
          </div>
        </div>
      </div>
    </section>
  );
}

import { useEffect, useRef } from "react";
import { Link } from "react-router";
import arenaVideo from "../assets/hero/arena-bright.mp4";
import arenaVideoSmall from "../assets/hero/arena-bright-small.mp4";
import arenaPoster from "../assets/hero/arena-bright.jpg";

// the front page's opening: arena footage that fades into the page, with the headline over it
export default function ArenaHero() {
  const video = useRef<HTMLVideoElement>(null);

  // the footage stays on its still picture for people who ask for reduced motion
  useEffect(() => {
    const v = video.current;
    if (!v) return;
    const reduced = matchMedia("(prefers-reduced-motion: reduce)");
    const sync = () => {
      v.muted = true;
      if (reduced.matches) v.pause();
      else v.play().catch(() => {});
    };
    sync();
    reduced.addEventListener("change", sync);
    return () => reduced.removeEventListener("change", sync);
  }, []);

  return (
    <section className="hp hp-hero" aria-labelledby="hp-h1">
      <video ref={video} className="hp-video" poster={arenaPoster} muted loop playsInline preload="auto"
        aria-hidden="true" tabIndex={-1}>
        <source media="(max-width: 640px)" src={arenaVideoSmall} type="video/mp4" />
        <source src={arenaVideo} type="video/mp4" />
      </video>
      <div className="hp-wrap hp-stage">
        <div className="hp-copy">
          <h1 id="hp-h1">Coaching for <span>serious players</span></h1>
          <p className="hp-lead">Personal guidance from Arena World Championship competitors.</p>
          <div className="hp-cta">
            <a className="hp-btn hp-gold" href="#services">See services</a>
            <Link className="hp-btn hp-ghost" to="/track">Track a ticket</Link>
          </div>
        </div>
      </div>
    </section>
  );
}

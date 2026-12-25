import { useEffect, useRef } from "react";
import { useLocation, useNavigationType } from "react-router";

// how long to follow a section while the page loads, such as the reviews, which show once their data is here
const WAIT = 3000;

// following a link opens the page at the top, or at the #section it names. Going back is left to the browser, which
// returns to where you were.
export default function ScrollOnNavigate() {
  const { key, pathname, hash } = useLocation();
  const type = useNavigationType();
  const shown = useRef<string | null>(null);

  useEffect(() => {
    const first = shown.current === null;
    const samePage = shown.current === pathname;
    shown.current = pathname;
    if (type === "POP" && !(first && hash)) return;
    // a new page opens at the top right away, even where links within the page scroll smoothly
    if (!samePage) window.scrollTo({ top: 0, behavior: "instant" });
    // only the ?query changed: stay put
    if (!hash) return;
    const find = () => document.getElementById(decodeURIComponent(hash.slice(1)))?.scrollIntoView();
    find();
    // on a page that's still loading, content above the section can push it down: follow it until things settle or
    // the visitor scrolls
    if (samePage) return;
    const observer = new ResizeObserver(find);
    observer.observe(document.body);
    const input = ["wheel", "touchstart", "pointerdown", "keydown"];
    const stop = () => {
      observer.disconnect();
      clearTimeout(timer);
      input.forEach((e) => removeEventListener(e, stop));
    };
    const timer = setTimeout(stop, WAIT);
    input.forEach((e) => addEventListener(e, stop, { passive: true }));
    return stop;
  }, [key, pathname, hash, type]);

  return null;
}

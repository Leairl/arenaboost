import { useEffect, useRef } from "react";
import { useLocation, useNavigationType } from "react-router";

// how long to wait for a section that shows once its data has loaded, such as the reviews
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
    const find = () => {
      const el = document.getElementById(decodeURIComponent(hash.slice(1)));
      el?.scrollIntoView();
      return !!el;
    };
    if (find()) return;
    const observer = new MutationObserver(() => { if (find()) stop(); });
    const timer = setTimeout(() => stop(), WAIT);
    const stop = () => { observer.disconnect(); clearTimeout(timer); };
    observer.observe(document.body, { childList: true, subtree: true });
    return stop;
  }, [key, pathname, hash, type]);

  return null;
}

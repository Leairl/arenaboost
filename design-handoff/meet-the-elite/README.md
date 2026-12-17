# Meet the Elite: coaches section handoff

This is the redesigned "Meet the Elite" coaches section, designed in Claude and ready to drop into `arenaboost.client`.
Design mockup: https://claude.ai/artifact/DSRsb46sJ3Z4Pdbdn8yZQi

## Files

| File | Where it goes |
| --- | --- |
| `MeetTheElite.tsx` | `arenaboost.client/src/components/MeetTheElite.tsx` (or wherever sections live) |
| `meet-the-elite.css` | next to the component (it is imported by the component) |
| `assets/dopamine-banner.png` | `arenaboost.client/public/coaches/dopamine-banner.png` |
| `assets/awaken-loop.mp4` | `arenaboost.client/public/coaches/awaken-loop.mp4` |

## Steps to implement

1. Copy the files to the locations above.
2. Add the Google Fonts `<link>` tags from the top of `meet-the-elite.css` to `index.html`, or swap `Barlow Condensed` / `Inter` for the site's existing fonts.
3. Render `<MeetTheElite />` on the page where the coaches section belongs (likely `src/pages/Home.tsx`). If an old "Meet the Elite" section exists, replace it.
4. Run `npm run lint` and `npm run build` in `arenaboost.client`.

## Gotchas

- **Awaken's pop-out.** Her head rises above the card. The MP4's top band is black apart from her head, and `mix-blend-mode: lighten` hides that black against the dark page. Don't add `clip-path`, `filter`, `opacity`, `transform` or `isolation` to the Awaken media wrappers, because any of them makes the black return. The section background must stay dark.
- **One video, two canvases.** A hidden `<video>` is painted every frame into a canvas above the card (the head) and one inside the rounded card (the scene), so the two halves can't drift apart and tear across her. Only the head canvas uses `mix-blend-mode: lighten`; the card itself is exactly like Dopamine's. Both cards have a 1px black border (`#000`), the same black as the video's frame, so the media and the card edge meet with no visible seam.
- **For true transparency later:** export the animation with an alpha channel (WebM VP9 alpha + HEVC-with-alpha `.mov` for Safari). Then one `<video>` can do it without the blend trick or the canvases.
- `awaken-loop.mp4` is 7.5 MB for 6 seconds. Consider re-encoding it smaller (e.g. `ffmpeg -i awaken-loop.mp4 -c:v libx264 -crf 26 -preset slow -an -movflags +faststart out.mp4`).

## Placeholders still to fill (marked `TODO` in the component)

- Dopamine: years coaching, specialties in the bio
- Awaken: "Healers at R1" stat (peak rating 3346 filled in)

## Facts used (verify before publishing)

- Dopamine: 10× R1 Mage, 3516 peak, 5th place AWC 2022 NA Circuit with Novus (Liquipedia), NA, English
- Awaken: 5× R1 multi-class healer, AWC Grand Finalist (4th place, The War Within Season 3), NA, English
- 100+ clients coached
- VODs: twitch.tv/dopaminex/videos, twitch.tv/awakentv/videos

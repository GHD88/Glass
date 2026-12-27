# Glass 1.0.0.31 — motion optimization

Full .30 source retained. Removed only the globally following cursor spotlight on browser and site. Browser: pointer batches with read-before-write, no class mutation or geometry polling per pointer frame, no work over irrelevant targets, compositor transform wallpaper gradients, opacity halo and clipped transform sheen. Site: bounded backing canvas, 30 Hz time-scaled slow stars, one pointer frame for local interactions, offscreen and hidden continuous effects pause/resume.

Isolated real WebView2 test, 180 synthetic pointer events, before and after (single run; duration isn't a network/FPS benchmark):
- Geometry calls: 740 to 100.
- Inline style mutations: 475 to 261.
- Class mutations: 180 to 0.
- Elapsed for test sequence: 6242 to 3823 ms.

Motion behavior, site desktop/mobile, generator and fresh home-pin regression passed. Tests are isolated from actual user data. The reused candidate test profile had one transient initial pin fit failure; a fresh profile passed all four sizes and mouse/keyboard actions. No real site latency or universal GPU improvement claimed.

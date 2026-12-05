# SliceRing Design Roadmap

Goal: take SliceRing from "tidy dark dashboard" (≈7/10) to something that feels premium, with a point of view of its own.

Status of what exists: dashboard restyled on tokens (`Themes/Tokens.xaml`, `Themes/Controls.xaml`); the wheel, toast, trim dialog, legacy settings window and tray are not redesigned. See [DESIGN.md](../DESIGN.md) for the technical constraints this roadmap must respect.

---

## 1. What we took from the four references

SliceRing is a **native WPF desktop app**. GSAP, 21st.dev and ThreeUI are web tools (JavaScript / React / Three.js), so none of them can be dropped in. We borrow *ideas*, then rebuild them natively.

| Resource | What it actually offers | What we borrow | Native WPF equivalent |
|---|---|---|---|
| **Taste Skill** (tasteskill.dev) | A design skill for AI coding agents: 20 art directions "dealt" per page, real imagery, and a **browser inspector** that fails pages on "slop" at 1440 / 768 / 390 px, then fixes them. Since v2.1 it has separate rules for **app screens**: *quiet panels, aligned figures, colour spent on data*. Its "default" anti-example: purple gradient, emoji, gradient text, three glass cards. | (1) Pick **one art direction** on purpose. (2) Its slop checklist. (3) The app-screen rules. (4) Automated visual QA at multiple sizes. | Our offscreen render harness, promoted into a repo tool that screenshots every page at several window sizes / DPIs and flags problems. |
| **GSAP** (gsap.com) | Professional animation: eases (incl. custom curves), choreographed timelines, scroll storytelling, SVG morphing, text effects, accessible UI interactions. | Easing personality, *sequenced* motion (not everything at once), number/text reveals, morphing. | `Storyboard` + `DoubleAnimation` with `CubicEase` / `BackEase` / `ElasticEase` / custom spring easing; `BeginTime` offsets for stagger; animated `PathGeometry` for morphs. |
| **21st.dev** | 12,000+ React components in categories: animated heroes, shaders, backgrounds, buttons, cards, nav, plus themes you "re-skin your whole app" with, and 29k icons. | Component *patterns*: hover-preview cards, command-palette search, polished segmented controls / toggles; the **theme-in-one-paste** idea; icon sets. | Re-implement the patterns as WPF `ControlTemplate`s; one theme dictionary swap; icons as XAML `Path` geometry. |
| **ThreeUI** (threeui.com) | Three.js hero sections, shaders, 3D assets, landing pages, motion design, backgrounds. | The "one striking hero visual" idea: a living, slightly 3D focal object. | Animated gradient / noise background via a WPF `ShaderEffect` (HLSL), or a lightweight depth illusion (parallax layers + soft shadows). Real 3D (`Viewport3D`) only if it earns its cost. |

**Licensing check before copying anything:** each site has its own terms. Use them for reference and patterns; do not paste third-party components into SliceRing without confirming the licence.

---

## 2. Direction: one idea, chosen on purpose

Taste Skill's core lesson is that "premium" comes from committing to **one** direction instead of the average of all of them. From its list, three fit a radial launcher:

- **One motif: "one shape runs it all."** The ring/wheel is SliceRing's whole identity. It should appear in the logo, the loading state, the hub, progress, the toast, the tray icon.
- **The product performs: "the product, working."** Show the real wheel, live, as the hero, not a screenshot or a placeholder.
- **The dark room: "lit things in the dark."** Quiet near-black surfaces; light and colour used sparingly, only where something is active.

**Recommended direction: "The dark room + one motif."** Calm, near-black, with the ring as the only decorative idea and light as the only emphasis. It also matches the product (a tool you summon for a second and dismiss).

### Design principles (the rules every screen is checked against)

1. **Quiet panels.** Surfaces separate by tone and spacing, not by borders on everything.
2. **Colour is spent on meaning.** Accent = active/selected/primary. Status colours = status only. Category colours = file type only.
3. **Aligned figures.** Numbers use tabular figures and align to a grid.
4. **One focal point per screen.**
5. **Motion explains, never decorates.** Every animation answers "what just changed / where did it go?".
6. **Native-fast.** The wheel stays under ~30 ms to open (see DESIGN.md); no effect that costs frames.

### Anti-slop checklist (adapted from Taste Skill)

- [ ] No emoji as icons (one consistent vector set instead)
- [ ] No gradient text; no purple/blue "AI" gradient wash
- [ ] No row of three identical glass cards as the main layout
- [ ] No more than one accent colour competing on a screen
- [ ] No default-looking controls (scrollbars, checkboxes, tooltips)
- [ ] Contrast ≥ 4.5:1 for text, ≥ 3:1 for UI edges
- [ ] Looks intentional at 100 / 125 / 150 / 200 % DPI

---

## Progress

| Phase | Status | Notes |
|---|---|---|
| 0 Direction | Done (adopted recommendations) | "Dark room + ring motif"; teal accent; no WebView2 / no 3D |
| 1 Foundations v2 | **Done** | Neutral near-black tokens + teal accent; layered surfaces; display/UI/icon fonts; motion tokens; toggle switch, segmented control, search box, thin dark scrollbars, tooltips; emoji replaced by one Fluent glyph set (`Themes/ActionIcons.cs`) |
| 2 Wheel as hero | **Done** | Rounded slices (`UI/WheelGeometry.cs`), category colour tabs, "lit" active slice with hover lift, sub-ring grows out of its parent slice, tooltip placed beside the ring, ring-motif hub, six themes generated from 3-colour specs (`Themes/WheelTheme.cs`) |
| 3 Dashboard hero | **Done** | Overview hero (real wheel + theme-coloured glow + steps) with one slim status strip; reusable `UI/MiniWheel.cs`; Designs page is a picker of live wheels; Actions grouped into collapsible categories with `Ctrl+F` search, designed empty state, quiet status text (colour only for a missing tool); page fade/slide transitions; stats count up on entry. Not yet verified in motion in the live app. |
| 4 Other surfaces | **Done** | Toast (status edge, ring-motif progress badge, per-state colour/glyph, fade/slide in); TrimDialog (tokens, validated inputs via tested `Core/TimeInput`, live range bar); legacy `SettingsWindow` retired (it was unused; backup kept outside the repo); ring-motif app/tray icon as a multi-size `.ico` (exe, tray, installer); dark tray menu with glyphs and accent tick; dark native title bar on the main window and trim dialog. Not yet verified live in the running app. |
| 5 Motion system | **Done** | Single spec (`Core/Design/MotionSpec.cs` + `Themes/Motion.cs`, parity-tested against `Tokens.xaml`); wheel opens hub-first with slices fanning in clockwise; per-slice host canvases; hero wheel replays the same intro on Overview; toast has an exit animation; buttons have a press scale; every code-driven animation honours Windows "Show animations"; `BitmapCache` removed after measuring. See DESIGN.md "Motion System". Optional animated shader background intentionally skipped. |
| 6 Visual QA | **Done** (release rebuild pending) | `tools/SliceRing.UiSnapshots`: renders dashboard (3 window sizes, 4 DPI scales), every wheel theme/state, toast and trim states; checks contrast, clipped text/elements, overflow, hit targets, type size, emoji, resource keys and wheel palettes; has a self-test proving each check can fail; opt-in `--probe` frame timing. Gated in `build-release.ps1`; `docs/RELEASE_CHECKLIST.md` holds the anti-slop and manual steps. First run found and fixed real defects (cut-off headline and Undo button at minimum width, clipped theme thumbnails, 22 px sliders, Daylight contrast, leftover emoji). |

## 3. Roadmap

Effort is relative (S ≈ ½ day, M ≈ 1–2 days, L ≈ 3–5 days). Phases are ordered by how much they change the first impression per unit of work.

### Phase 0: Direction and audit (S)
- Confirm the direction above (or pick another).
- Make a one-page brand sheet: logo mark (ring), accent colour decision, type pairing, icon style.
- Inventory every surface: dashboard (5 pages), wheel + sub-ring, toast, trim dialog, legacy settings window, tray icon/menu, installer, README imagery.
- **Done when:** direction + brand sheet approved; surface list agreed.

### Phase 1: Foundations v2 (M)
- **Tokens v2:** layered surfaces (base / raised / overlay), elevation shadows, a second accent decision, semantic colours, spacing scale.
- **Type:** one UI font + weights; tabular numerals for stats; real hierarchy (display / title / body / caption).
- **Icons:** replace all emoji with one vector icon set stored as XAML geometry (nav, action list, wheel, toast).
- **Controls:** dark thin scrollbars, tooltips, toggle switches (replace checkboxes for settings), segmented control for theme/mode, search box with placeholder, focus rings.
- **Motion tokens:** 3–4 durations and 2–3 easings used everywhere (see Phase 5).
- **Done when:** no default-looking control remains in the dashboard; emoji count = 0.

### Phase 2: The wheel is the hero (L)
This is the product, so it gets the most design effort.
- **Visual language:** slimmer ring, tighter gaps, a luminous active-slice edge, quieter inactive slices (dark-room idea).
- **Icons + colour:** vector icons per action; subtle **category tint** (video / image / audio / PDF / archive) so slices are recognisable by peripheral vision.
- **Hover feedback:** active slice lifts slightly and its icon scales; neighbours dim a touch.
- **Sub-ring:** grows out of the parent slice (not a separate fade-in).
- **Tooltip:** moves next to the hovered slice (currently fixed at the bottom).
- **Hub:** shows what will be affected ("3 files · MP4"), and a clear state for "needs a tool".
- **Themes:** replace six hand-copied palettes (15 brushes each) with one generated palette from *accent + light/dark*; keep 3–4 curated looks. Rename "Frosted Glass" or implement honestly (no true blur with `AllowsTransparency`).
- **Constraints:** keep the zero-shader halo, no per-slice `DropShadowEffect`, keep 120 fps animation and non-activating window behaviour.
- **Done when:** a side-by-side with today's wheel is clearly more refined; open latency unchanged.

### Phase 3: Dashboard with a hero (M–L)
- **Overview:** replace the three-card stat row with one focal element: a large **live wheel preview** (real wheel, hoverable) next to a short status column.
- **Data-coloured stats:** colour only where it means something (missing tool = amber, healthy = quiet); animated count-up on first view.
- **Page transitions:** short fade + 8–12 px slide between pages.
- **Designs page:** theme picker as large live previews (the wheel itself, not tagline cards).
- **Actions page:** collapsible categories, per-row toggle switches, a command-palette style search.
- **Empty / error / missing states:** designed, not default.
- **Done when:** Overview has exactly one hero; every page has a designed empty state.

### Phase 4: Every other surface (M)
- **Toast:** match the new language; ring-shaped progress; clearer action buttons.
- **Trim dialog:** adopt the new controls and tokens.
- **Legacy `SettingsWindow`:** migrate or retire so there is one settings experience.
- **Tray icon and menu:** icon from the ring motif; dark-styled menu.
- **App icon, installer, README:** consistent branding and screenshots.
- **Done when:** no window in the app uses the old styling.

### Phase 5: Motion system (M)
Borrowing GSAP's *discipline*, not its code:
- **Motion spec:** `fast 90 ms · base 140 ms · slow 240 ms`; one ease-out for entrances, one ease-in for exits, one spring for "playful" moments.
- **Choreography:** stagger slices in around the ring (≈10–15 ms apart) instead of fading all at once; sequence the hub → ring → sub-ring.
- **Micro-interactions:** toggle thumb slide, button press, number count-ups, progress ring.
- **Reduced motion:** every animation reads the Windows "show animations" setting (started on the wheel already).
- **Optional "wow" (decide later):** subtle animated background via an HLSL `ShaderEffect` on the Overview hero only. Skip if it costs idle CPU/GPU.
- **Done when:** all animations use the shared tokens; reduced-motion verified.

### Phase 6: Visual QA and ship (M)
Borrowing Taste Skill's *inspector*:
- Promote the offscreen render harness into a repo tool (`tools/UiSnapshots`) that renders every page and the wheel at **several window sizes, 100/125/150/200 % DPI, dark and light**, and saves PNGs.
- Add automated checks: text contrast, text clipped at minimum width, controls below 24 px hit size, emoji present, missing resource keys.
- Add the anti-slop checklist to the PR/release checklist.
- Rebuild the release package; update screenshots in the README.
- **Done when:** the snapshot tool runs clean and is part of the build checklist.

---

## 4. Decisions needed from you

| # | Decision | Options | Recommendation |
|---|---|---|---|
| 1 | Art direction | Dark room + ring motif / lighter "quiet instrument" / bolder "loud and flat" | Dark room + ring motif |
| 2 | Accent colour | Keep sky blue / move to a distinct brand colour | A distinct brand colour (blue is the default-dashboard look) |
| 3 | Light theme | Keep, redo, or drop | Redo after Phase 2; don't spend on it first |
| 4 | Animated shader background | Yes / no | No for now; revisit after Phase 5 |
| 5 | WebView2 for web-built visuals | Yes / no | No; it conflicts with the lightweight design goal and adds ~100 MB |
| 6 | Real 3D (Viewport3D) | Yes / no | No; fake depth with layers and shadows |

## 5. Suggested order and size

`Phase 0 (S) → Phase 1 (M) → Phase 2 (L) → Phase 3 (M–L) → Phase 4 (M) → Phase 5 (M) → Phase 6 (M)`

Phases 1 + 2 deliver most of the "premium" jump. Phase 5 can be pulled forward in pieces as each surface is finished, and Phase 6's snapshot tool is worth building early because it makes every later phase safer.

## 6. How we'll judge it

Re-score against the same checklist after each phase using the snapshot tool's screenshots. Target: the anti-slop checklist is fully ticked, the wheel and Overview each have one clear focal point, and a stranger can tell SliceRing from a generic dark dashboard at a glance.

# Porting notes: deliberate differences from the Rust code

Source: gpui-kit 0.8.0 (`crates/base/src`). Read-only reference lives in `../gpui-kit-0.8.0`.

## Provenance
- The previous session's scaffold (plan, CSVs, `GpuiKit/`) was **not found on disk**, so nothing was
  "verified"; Phase 1 was rewritten from the Rust sources.
- No Rust toolchain on this machine: Rust behaviour was determined by **reading** the code and tests,
  never by running `cargo test`. `text_boundary.rs` has no Rust tests; its C# tests are hand-traced.

## General
| Rust | C# | Notes |
|---|---|---|
| `usize` | `int` | Negative values are not representable in Rust. `MaxEntries`/`MaxUndos` throw on negative input. |
| `Option<T>` | `Option<T>` struct (History) / nullable ref (UndoHistory) | `T?` can't express "None" for `int` generics. |
| Builder methods consuming `self` (`max_entries`, `group_interval`) | Mutate and return `this` | Same call shape; aliasing differs (the original object is mutated). |
| `Iterator` accessors (`entries()`, `forward_entries()`) | `IReadOnlyList<T>` | `Entries` is a live view; `ForwardEntries` is a snapshot copy. |
| `serde` enums | `LowerCaseEnumConverter<T>` | Strict: case-sensitive, strings only. |
| `f32` `Pixels` | `float` | Same precision. |

## history / undo_history
- `UndoHistory` clock: `Func<long>` milliseconds (default `Environment.TickCount64`), replacing
  `instant::Instant`. Elapsed is compared with `<=`, as in Rust. Millisecond resolution (Rust is ns).
- `is_ignoring()/set_ignoring()` became the `IsIgnoring` property; `can_*` became properties.
- `undo()/redo()` return `null` instead of `None`.

## index_path
- `IndexPath` is a `readonly record struct`. Builders `section()/row()/column()` are `WithSection/WithRow/WithColumn`
  (C# can't have a method and property sharing a name). `IndexPath::new(row)` is `IndexPath.New(row)`.
- `From<IndexPath> for ElementId` became `ToElementId()` returning the string; there is no `ElementId` type.
- Rust's `eq_row` is `EqRow`.

## geometry / list_settings
- `Axis` is defined locally (GPUI's is not available). `AxisExt`/`PlacementExt` are extension methods.
- `LengthExt` (GPUI `Length`/`AbsoluteLength`) is **not ported**; it is GPUI-specific.
- `Edges<T>` is a `sealed record` with no `Clone/Default/PartialEq` constraints. All four fields are required on
  deserialize (serde has no field defaults). JSON field order is top, right, bottom, left.
- `ListSettings`: `active_highlight` defaults to `true`. Unlike serde, a missing field also yields `true`
  (serde would error as there is no `#[serde(default)]`). **Unverified difference; revisit if strictness matters.**
- `JsonSchema` derivations are not ported.

## text_boundary
- **Offsets are UTF-16 code units**, not UTF-8 bytes. The 128 flank limit counts Unicode scalars (Rust `char`s).
- Offsets inside a surrogate pair clip left (Rust `clip_offset_left`); offsets clamp to `[0, length]`.
- Lone surrogates (impossible in Rust `&str`) are treated as one-unit "Other" characters.
- Scalar-based like Rust; not grapheme-aware. The Word ranges are copied verbatim (not "improved"): Greek, CJK,
  Arabic are *not* word characters.
- `char::is_whitespace` is replicated with an explicit Unicode White_Space table (not `char.IsWhiteSpace`).
- `pub(crate)` functions are public here. Rust's `word_range_at` returns `None` for empty/at-end offsets; so does the port.

## positioner
- Only the pure resolution logic is ported (`resolve`, `resolve_placement`, `side_origin`, `clamp`, `frame_insets`).
  The GPUI `Element` impl (layout, prepaint, paint, hitbox occlusion, `on_position`, tracked corner `Rc<Cell>`)
  is **not** ported; it belongs in the Avalonia layer. `PositionerSpec` mirrors the builder surface only.
- Local `Point/Size/Rect/Anchor/Tiling` structs. `Rect.FromAnchorAndSize` semantics were **inferred** from
  `scrollbar.rs` usage and the Anchor names; gpui's source wasn't available. Covered by tests that pin my assumption.
- `frame_insets` takes `Tiling?` (null = server decorations) instead of GPUI's `Decorations` enum.
- Rust rounds the final child offset (`.round()`) in prepaint; that lives in the element and isn't ported.

## Theming (Core + Avalonia spike)
- Packages: Avalonia 12.1.4, Avalonia.Themes.Fluent 12.1.4, Avalonia.Controls.DataGrid 12.1.2 (all MIT, net8.0).
  The UI test project uses xunit v3 + Avalonia.Headless.XUnit 12.1.4 (v12 headless requires xunit v3 and an Exe test project);
  the Core test project stays on xunit 2.9.3.
- Colours are 8-bit RGBA (`Rgba`), not HSLA. Rust does lightness maths on f32 HSLA; here `Darken` round-trips through
  HSL and re-quantises to bytes, so results can differ by 1 per channel.
- `ThemeColors.Parse` ports `try_parse_color`. Difference: an unparsable opacity after `/` is an error here; Rust ignores it.
- `ThemeDerivation` ports only hover/active fallbacks for primary, secondary, danger (schema.rs ~L787-950). The other
  ~100 fallbacks (list, table, tab, sidebar, ...) are NOT ported. `Over()` approximates gpui `blend` (source-over in sRGB);
  gpui's source was unavailable, so it may differ.
- Only solid colours; `ThemeToken.background` gradients/patterns are not supported. Highlight (syntax) themes not ported.
- Semantic tokens: only the scalars (radius/spacing/typography/shadow) are ported; shadow colour is a fixed 16% black.
- `GkPopover` positions via the ported `Positioner`. Differences from the Rust element: no `occlude` hitbox, no
  animation, repositions on popup size change and on property change only (not when the trigger moves or the window resizes).

## Batch 1 controls (Badge, Alert, Card, Avatar, Skeleton, Spinner, Gauge)
- Verified by headless tests (26 pass) plus real rendered screenshots from the demo (`--screenshot out.png [dark]`).
  Headless tests cannot check pixels; the Gauge arcs, spinner and skeleton were only checked by eye in the screenshots.
- Dark theme contrast comes straight from the Rust default theme: `danger.foreground` is `red-600` on `red-400`, so
  Danger badges/buttons are red-on-red in dark mode. Success/Warning badges are also low contrast. Not "fixed" because
  it is the upstream palette; decide whether to deviate.
- `GkAvatar` uses `DisplayName` (not `Name`, which collides with `StyledElement.Name`).
- `GkAlert` passes the accent colour to its template via `Tag`; a dedicated styled property would be cleaner.
- Gauge, Tile, Clock ideas come from ReaLTaiizor (WinForms, MIT). No code was reused, only the concept.

## Pure logic ported with Rust tests (Batch 3)
- `PaginationState`, `TimeSegmentEditor` (SegmentEditor), `ToastManager` + `ToastStackGeometry`, `SliderModel`/`SliderValue`,
  `InputRules.StepValue` (number_input) and `InputRules.OtpEditValue` (otp_input), `ColorPickerRules` (hex parse/format),
  `CalendarRules` (days_in_month, picker grid). Each Rust `#[test]` has a same-named xUnit test; `#[gpui::test]` tests that need a
  GPUI window were either ported against the model without the window or replaced by Avalonia control tests.
- `Instant` -> explicit `long` millisecond ticks (toast, undo history). `chrono::NaiveTime` -> `TimeOnly` (sub-second part not modelled).
- `SliderValue` stays unclamped when stored (as Rust); only the thumb position is clamped.
- `step_value` parity risk: Rust's `f64::to_string()` and `{:.digits$}` were mirrored with "R" and "F{n}" formatting. .NET `F` uses
  round-half-away-from-zero on the decimal representation while Rust rounds the exact binary value, so a few edge inputs could
  differ in the last digit. Not verified against Rust.
- `hex_string` truncates floats like Rust; `parse_hex` returns float RGBA, not HSLA, so the hue-equality assertion in the Rust test
  is checked via the byte-RGBA -> HSL conversion in `ColorOps`.
- Toasts: lifecycle is faithful; the collapsed/stacked spring layout of `ToastStack` is NOT ported (plain expanded column).
- See "Second pass" below for what has been ported since; the list of components still NOT ported is at the end of this file.

## Integrations (Batch 4)
- `GkCodeEditor` (AvaloniaEdit + TextMate), `GkMarkdown` (Markdown.Avalonia, headings via Markdig), `GkDiffView` (DiffPlex unified view),
  `GkChart` (ScottPlot, series colours from `chart.1..5`), `GkDockLayout` (Dock.Avalonia model builder).
- Unified diff only (no side-by-side, no intra-line highlights). Dock layout persistence and floating windows are not wrapped.
- The diff row tint and Dock's own theme are not yet aligned with the Gk theme (Dock uses its stock Fluent look).
- Not interacted with in a live window; verified by headless construction tests and screenshots only.

## Extensions
- `GpuiKit.Extensions`: Roslyn scripting for `.csx` and a collectible `AssemblyLoadContext` for compiled plugins. Capabilities (fs,
  clipboard, process, http) are interfaces handed out via an allow-list. **Convention, not security**: a test documents that a script
  with no capabilities can still write files. Real isolation would need a separate process.
- Plugin unload is verified by a weak-reference test; any strong reference from host code into plugin types would keep it alive.

## Overlays (Dialog, Sheet, Toaster)
- `OverlayLayer` is a Canvas: children are not stretched. `GkOverlay.FillTopLevel` sizes the host to the TopLevel client area and
  re-sizes on `ClientSize` changes. **Resize tracking is unverified**: the headless platform cannot simulate a resize, so only the
  initial size, centring (dialog) and edge anchoring (sheet) are tested. Please resize the demo window by hand to confirm.
- Found by screenshot, not by tests: an earlier version rendered the dialog at the top-left corner with no scrim. The layout tests
  added afterwards now pin centring, full-window scrim, edge anchoring, and that a `TextBlock` style does not recolour button labels.
- The toast host is non-hit-testable (only the toast column is), so it does not block the app underneath.

## Second pass (this iteration)
Ported with their Rust tests (same-named xUnit tests, extras marked "Extra"):
- `motion.rs` + `motion/*`: `Easing` (CSS keywords, cubic Bezier solver, steps, linear stops, custom), `Timing`, `Keyframes`, `Discrete`, `Stagger`;
  `ValueTransition<T>` (retargeting, reversal shortening, reduced motion) and `PresenceTracker`. GPUI's frame clock is an explicit
  millisecond tick. NOT ported: `Spring` (needs GPUI's integrator), `Sequence`, `MotionReveal`.
- `virtual_list.rs::visible_range`, `auto_scroll.rs::compute_delta` -> `Scrolling`.
- `tree.rs` -> `TreeModel`/`TreeItem` (selection, expand/collapse, keyboard, reveal). Mouse/drag Rust tests are covered at control level.
- `command/` -> `CommandModel` (search, groups, separators, disabled-skipping navigation, set-by-path, cancel). Row *measuring* is UI.
- `sidebar/` -> `SidebarLayout`, `SidebarAnimationState`, `SidebarMenuItemInfo`.
- `input/base/mask_pattern.rs` -> `MaskPattern` (pattern + number masks, full-width normalization). Scalars (not UTF-16 units) are positions.
- `input/base/cursor.rs`, `undo_manager.rs` -> `Selections`/`CursorSelection`, `UndoManager`. Offsets are UTF-16 units.
  Not ported: the `Position` line/column test, `AutoClosedPairs` internals (carried as opaque objects).
- `dock/dock_placement.rs`, `dock/active.rs` -> `DockSizing`, `Dock`, `ActiveTracker`; `DockPlacement` JSON tags asserted.
- `dock/layout/{tree,edit,normalize}.rs` -> `PaneTree` (insert/remove/move/split/set_active/set_sizes + the 5 normalization rules, idempotent, converges in <=2 passes
  on the adversarial tree). One process-wide node-id counter (Interlocked), as in Rust. `RootKind.Any` root collapse clones the child (Rust clones too).
  `builder.rs` (`DockLayout`, GPUI-test-only) and `state_convert.rs`/`dock_area.rs` (entity reconciliation, serialization) are NOT ported.
- Controls on these models: `GkTree`, `GkCommand`, `GkSidebar`.

Known divergences found this pass:
- `TreeItem`: Rust `Clone` deep-copies children but keeps shared flags (`Rc<RefCell>`); here `Clone()` shares the child list too.
- `GkCommand` observes `TextBox.TextProperty`; `TextChanged` was not raised for programmatic edits in the headless platform.
- `GkSidebar` width animation is a `Transitions` entry, so its interpolated frames are untested (headless runs no animations);
  tests assert the target width and hide/restore logic via `TargetWidth` and `CompletePendingHide()`.

## Still NOT ported (honest list)
Rust modules with logic that remain unported: `scrollbar` (23 tests, thumb geometry + motion), `overscroll`/`scroll_bounce` (rubber-banding physics),
`Spring` and `Sequence`, `resizable`, `input/base` element/state/rope/movement/layout (the editing engine), `dock/dock_area`, `tab_group`,
`state_convert`, `drag`, `carousel/state`, `questionnaire/state`, `color_picker` state, `form`, `tooltip`, `hover_card`, `popup`, `focus_trap`,
`nav_stack`, `menu/*`, `setting`, `title_bar`, `marker`, `description_list`, `message_scroller`, `plot/*` (custom chart engine), `highlighter`, `diff`.
Controls with no Avalonia counterpart yet: menu/context menu, tooltip, hover card, carousel, toggle group, toolbar, color picker UI, form, title bar,
status bar, description list, scrollbar skin, resizable panels.

## Third pass
Ported with their Rust tests (same-named xUnit tests; extras marked "Extra"):
- `scrollbar.rs::ThumbGeometry` -> `ThumbGeometry` (both Rust tests exact). Visibility/hover/idle motion is ported in the fourth pass.
- `carousel/state.rs` -> `CarouselModel`: selection, silent vs user setters, snap targets, duplicate-snap-point navigation, loop runway/virtual targets.
  Gesture tracking, settle timers and wheel bursts are ported in the fourth pass (explicit ms clock via `Advance`). GPUI `ScrollHandle` is `ScrollOffset`/`MaxScrollOffset`.
- `questionnaire/state.rs` -> `QuestionnaireModel`: schema validation, answers, validation/external errors, navigation among enabled items, skip, submit,
  shortcuts, single-choice hold-then-confirm (`PendingConfirm`/`CompletePendingConfirm`; Rust's 150ms task is the UI's timer), event order.
  Focus logic is ported in the fourth pass (`QuestionnaireModel.Focus` replaces GPUI focus handles).
- `motion::Spring`/`spring()` -> `Spring`, `SpringValue`. **The integrator is NOT a port**: Rust delegates to GPUI's `SpringConfig::step` (separate repo, not
  available). It is an independent exact analytic damped-oscillator step using the same parameters (stiffness (2*pi/response)^2, damping 2*zeta*(2*pi/response)).
  Numbers can differ from GPUI's; tests assert qualitative behaviour only (monotonic approach, overshoot, velocity carry, settling) plus integrator properties.
- `motion/sequence.rs` -> `SequenceTracker` (all 9 scenarios, exact values).
- `color_picker.rs` state -> `ColorPickerModel`, `Hsla` (+ HSL<->RGB conversion written fresh, standard formulas), `HslaHex`. Sliders are plain numbers.

Now NOT ported (remaining): overscroll/scroll_bounce physics, resizable, the text-input engine (`input/base` element/state/rope/movement/layout),
`dock_area`/`tab_group`/`state_convert`/`drag`, `form`, `tooltip`, `hover_card`, `popup`, `focus_trap`, `nav_stack`, `menu/*`, `setting`, `title_bar`, `marker`,
`description_list`, `message_scroller`, `plot/*`, `highlighter`, `diff`, `MotionReveal`.
No Avalonia controls were built on the third-pass models yet (Carousel, Questionnaire, ColorPicker UI).

## Fourth pass
- `CarouselModel` gestures: pointer drag with axis lock, trackpad scroll phases, settle timer, wheel bursts, deferral to an ancestor, loop wrapping
  (`CarouselGestureTests`, 23 tests). Time is an explicit millisecond tick fed through `Advance`.
- `QuestionnaireModel` focus: `Focus`, `FocusNextAnswer`/`FocusPreviousAnswer`, `FocusInvalidItem`, focus-driven `MoveCurrentRadio`, and `HandleKey`
  (port of `keyboard.rs::handle_key_down`, which has no Rust tests; the C# tests are mine). The old parameter-based `MoveCurrentRadio` was removed.
- `scrollbar.rs` motion -> `ScrollbarMotion.cs` (`VisibilityAnimation`, `WidthAnimation`, `ScrollbarPolicy`, `ScrollbarInteraction`). Pure logic only;
  the drawn scrollbar, mouse handling and frame requests are not ported. Tests follow the Rust names, but I ported them from reading the code, not by running it.
- Still not achievable here: GPUI's own HSL<->RGB conversion (GPUI source unavailable; mine uses standard formulas), a Rust toolchain run, and any manual run.
  All verification is headless tests.
- Avalonia controls now exist: `GkCarousel`, `GkQuestionnaire`, `GkColorPicker` (headless tests + demo gallery section + light/dark screenshots, no manual run).
  Differences: no snap animation and no looping render in the carousel; the colour picker has a fixed 12-colour palette (mine) and no S/L canvas or tabs;
  the questionnaire, carousel arrows and colour swatch now use Gk themes (radio/check box, GkTextBox, GkButton). Real key/pointer/trackpad input is not exercised by tests, only the model.

## Fifth pass
- `GkCarousel` gaps closed: eased snap (ease-out-cubic, `SnapDuration`, default 250ms, 0 = jump), looping (`IsLooping`) rendered with the model's runway and per-item
  cycle shifts (`LoopItemOffset`), wraps animate to the model's virtual target in the adjacent cycle. Assumes no gap between items, which the control guarantees by
  sizing items to the viewport. The easing curve is my choice (Rust animates in the host's motion layer). Not verified by hand: real drag/wheel/trackpad input.
- `crates/fps/src/sampler.rs` -> `FrameSampler.cs`: `FrameSampler`, `ResourceHistory`, `ResourceSample`, all 23 Rust tests (+4 extras for `Tick`).
  Rust `Instant` becomes a `TimeSpan` offset (sub-millisecond draw times need finer than the ms ticks used elsewhere). NOT ported: GPUI's `FrameTimingCollector`
  (hosts feed `FrameEvent`s to `Tick`) and the sysinfo `ResourceProbe` / GPU / memory probes. `f32::EPSILON` is spelled out in tests (C# `float.Epsilon` is not it).
- Why this one: `focus_trap`, `nav_stack` and `hover_card` have no Rust tests, `tooltip` has one, and `range_highlight`/`attachment` are tied to GPUI types.
- `plot/scale/*` -> `PlotScales.cs`: `ScaleLinear<T>`, `ScaleBand<T>`, `ScalePoint<T>`, `ScaleOrdinal<D,R>`, `IScale<T>`; all 25 Rust tests (+4 extras).
  Differences: Rust's sealed `PlotValue` (f32/f64/Decimal) becomes `IFloatingPoint<T>` (float/double/decimal; also Half, which Rust does not allow); Rust builders that
  consume `self` are fluent mutators; `Option<f32>` is `float?`. Rust `as` casts saturate (NaN -> 0), which C# leaves unspecified, so `SaturatingCast` reproduces them
  (the extras cover infinity/NaN, which the Rust tests do not). Built and tested on net8.0: the net11.0 switch is NOT done (no .NET 11 SDK installed; the install was blocked).
- **Target framework is now net11.0** (`Directory.Build.props`). The SDK in use is 11.0.100-rc.3.26522.148, a release candidate, installed at
  `C:\Users\dickson\.dotnet11` and NOT on PATH: set `DOTNET_ROOT` and put that folder first on PATH (or call its `dotnet.exe`) to build. All four test projects
  pass on it (Core 575, Extensions 15, Integrations 10, Avalonia 111). Avalonia 12.1.4 and the other packages still target net8.0 and ran without changes.
  Re-run everything when .NET 11 goes final.

## Sixth pass
- `base/src/hover_card.rs` -> `HoverCardModel` (all 3 Rust tests) and `base/src/tooltip.rs` lifecycle -> `TooltipModel.cs` (`TooltipDefaults`, `TooltipRequest`,
  `TooltipTransition`, `TooltipOverlayModel`; all 4 Rust tests), plus 14 extras. The Rust tests are GPUI window tests (mouse moves, a fake clock, draws); the C#
  versions drive the model directly with the same delays and assert the same outcomes ("content is drawn" == the model is open). Delays run on an explicit
  millisecond clock (`Advance`), as for the carousel.
- Controls: `GkTooltip` (attached `Tip`/`Placement`/`ShowDelay` on any control, host per window) and `GkHoverCard` (trigger = `Content`, card = `CardContent`,
  positioned by `GkPopover`). 12 control tests. Real pointer hover is not simulated by headless Avalonia, so those tests raise the same pointer events the handlers
  subscribe to and step the lifecycle clock. Not tested: the timer cadence, how the animations look, a real mouse.
- Differences: the Avalonia tooltip is separate from Avalonia's own `ToolTip.Tip`. Not ported: the key-binding hint (`Kbd`) beside the tooltip text; touch detection for
  the tooltip (Rust disables it on iOS/Android; here `OperatingSystem.IsAndroid/IsIOS` is used); the unstyled `Tooltip`/`TooltipPositioner` elements (Positioner is called
  directly); the 7 component-layer GPUI tests that exercise trigger wiring (press dismissal, removed triggers, drift) are covered by 6 control tests of my own, not ported
  one-to-one. A hover card's popover also closes on Escape or a press outside in hover mode, which Rust does only in tap mode. The card is anchored by Placement/Align
  rather than GPUI `Anchor`.
- Repo check: every `Gk*` control class and source file that existed before this pass was already tracked and pushed.

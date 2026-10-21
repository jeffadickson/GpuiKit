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

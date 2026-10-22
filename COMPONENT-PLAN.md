# Component plan and design contract

Sources of ideas: gpui-kit 0.8.0 (the **spec**; behaviour and tokens) and ReaLTaiizor (WinForms; **ideas only**, MIT,
no code reused). ReaLTaiizor ships ~7 unrelated visual styles; we deliberately use exactly one.

## Design contract (every control follows this)
1. **Colours** only from `Gk*` brush resources (theme JSON keys). Never hard-coded, except the scrim.
2. **Shape** from `GkRadius*` (controls `Md`, containers `Lg`, pills/avatars `Full`). **Spacing** from `GkPad*` / `GkSpace*`.
3. **Type** from `GkFontSize*`. Body = `Sm`.
4. **States** are pseudo-classes styled in the ControlTheme: `:pointerover` -> `*Hover` brush, `:pressed` -> `*Active`,
   `:focus-visible` -> 2px `GkRing` border, `:disabled` -> 50% opacity.
5. **Variants** share one enum (`GkVariant`: Default, Secondary, Success, Warning, Danger, Info, Outline) and the same
   `X.background` / `X.foreground` token pairs, so a Badge, Alert and Button of one variant always match.
6. **Elevation** only via `GkShadowSm/Md/Lg`. Overlays live in the TopLevel overlay layer.
7. **Motion** is short (<=200 ms) and must be skippable: honour a `GkReduceMotion` flag (gpui `reduce_motion.rs`) - TODO.
8. One ControlTheme per control, styled in `Controls/*.axaml`, no per-instance colours in samples.

## Batch 1 (in progress): pure-visual, token-only
| Control | From | Approach | Status |
|---|---|---|---|
| Badge | gpui `badge`; Rln `Badge` | `GkBadge : ContentControl` + `Variant` | building |
| Alert | gpui `alert` | `GkAlert` (Variant, Title, content) | building |
| Card | gpui `group_box`; Rln `Card` | `GkCard` (Title, content) | building |
| Separator | gpui `separator`; Rln `Divider` | theme for `Separator` | building |
| Avatar | gpui `avatar` | `GkAvatar` (initials / image, circle) | building |
| Skeleton | gpui `skeleton` | `GkSkeleton` + pulse | building |
| Spinner | gpui `spinner` | `GkSpinner` (arc rotation) | building |
| Gauge | **Rln `Gauge`** (new idea) | owner-drawn `GkGauge` (arc, thresholds) | building |

## Batch 2: stock-control re-skins (ControlThemes over Avalonia controls)
Switch, Checkbox, Radio, Slider, ProgressBar, TextBox (`input`), NumberInput (NumericUpDown), Select/Combobox,
Tabs (+ Rln `TabSelector` underline indicator), Toggle / ToggleGroup (+ Rln `Segment`), Tooltip, Scrollbar, Menu.

## Batch 3: composites needing real work
Toast/Snackbar queue (gpui `toast`; Rln `SnackBar`/`Notify`), Sheet/Drawer (gpui `sheet`; Rln `Drawer`), Accordion/Collapsible,
Breadcrumb, Pagination, Stepper, Rating, Tag input, Calendar/DatePicker/TimeField (+ Rln `Clock` as an analog clock face),
Tree, Command palette, Sidebar, Title bar, Status bar (+ Rln battery/signal "Percentage" -> `GkSignalBars`, `GkBattery`).

## Batch 4: integrations (existing packages, per the agreed decisions)
Editor (AvaloniaEdit + TextMateSharp), Dock (Dock.Avalonia), Markdown, Charts (LiveCharts2/ScottPlot), Diff (DiffPlex),
Table upgrades (TreeDataGrid), Color picker.

## Genuinely new ideas taken from ReaLTaiizor (not in gpui-kit)
Gauge, Tile / KPI stat card, analog Clock, battery/signal indicators, chat-bubble tails. Skipped: its form chrome
(`ControlBox`, `Handle`, custom `Window`), `FileSystemWatcher` wrapper, joystick, `SpaceQuest` and other non-UI pieces,
and every alternate-theme duplicate (Material/Metro/Poison/Crown/Forever/Hope variants).

## Status (end of this pass)
- Batch 1 done: Badge, Alert, Card, Avatar, Skeleton, Spinner, Gauge, Separator theme.
- Batch 2 done: Switch, CheckBox, Radio, Slider, ProgressBar, TextBox, Tabs, Expander (accordion).
- Batch 3 done: Pagination, TimeField, Toaster, Rating, Breadcrumb, Stepper, Tag, Kbd, Empty, Sheet, Calendar, DatePicker, NumberInput,
  OtpInput, Select. Popover/Dialog/Table from the earlier spike.
- Batch 4 done (first cut): code editor, markdown, diff, chart, dock.
- Extensions host done (not a UI component).
- Second pass done: motion engine, scrolling maths, tree, command palette, sidebar, mask patterns, text selections + undo manager, dock sizing.
- Third pass done (models only): thumb geometry, carousel, questionnaire, spring, sequence, color-picker state.
- Remaining (not started): see "Third pass" at the end of PORTING-NOTES.md.

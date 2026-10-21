# Open questions (for discussion)

Newest first within each section. "Decided" items are what I did in the meantime; say so if you want any reversed.

## Licensing / dependencies
1. **TreeDataGrid** (`Avalonia.Controls.TreeDataGrid` 12.3.2): the NuGet metadata has **no licence expression**, and Avalonia
   publishes it under its own terms. I did **not** adopt it. Tree + table is built from `TreeView` and `DataGrid` instead.
   Do you want to review its licence and allow it?
2. **LiveCharts2** has no Avalonia 12 package (`LiveChartsCore.SkiaSharpView.Avalonia` 2.0.5 depends on Avalonia 11). Decided: use
   **ScottPlot.Avalonia** (MIT, Avalonia 12) for charts. OK?
3. **Avalonia 12 vs 11.** You said "Avalonia 11" originally, then "Avalonia 12 sounds great". Everything targets 12.1.4.
   Packages with only Avalonia 11 builds were skipped (LiveCharts2).
4. **gpui-kit is Apache-2.0**, and the theme JSON files and colour palette are copied from it. `LICENSE-APACHE` and `NOTICE` need to
   be carried into any distributed port. Has a licence plan been decided? (ReaLTaiizor is MIT; no code was copied from it.)
5. **Markdig is BSD-2-Clause, DiffPlex is Apache-2.0**: both fine for most uses, but add attributions if you ship.

## Design decisions
6. **Dark-mode contrast** in the upstream default theme is weak for Danger/Success/Warning badges (red-600 text on red-400).
   Kept faithful. Should we deviate for accessibility?
7. **Theme fallbacks**: Rust computes ~100 derived colours when a theme omits keys. Only primary/secondary/danger hover and active
   are ported (`ThemeDerivation`). I add more only as controls need them. Is full parity required?
8. **Gradients/Background tokens** (`ThemeToken.background`) are unsupported (solid colours only).
9. **Extensions**: you decided on Roslyn scripting + collectible `AssemblyLoadContext`. Not started (not a UI component). Should it be
   next after the components? The Rust `gpui-shell` crate is explicitly not ported.
10. **Naming**: controls are `Gk*`. OK, or should they drop the prefix / use a namespace instead?
11. **Accessibility**: gpui-kit has an a11y test guide (`ACCESSIBILITY-UI-TESTING.md`). Avalonia automation peers are used where stock
    controls give them for free; custom controls (Gauge, Skeleton) have none yet.
12. **Reduce-motion**: spinner/skeleton animate unconditionally. The Rust code honours a reduce-motion flag.

## Verification gaps
13. No Rust toolchain was available, so every Rust behaviour is from reading code. Installing Rust would allow running the original
    `cargo test` and diffing outputs (especially colour maths and `text_boundary`). Worth doing?
14. `Rect.FromAnchorAndSize` (GPUI) semantics were inferred, not read.
15. Headless tests have no renderer. Visual checks are screenshots by eye; there is no pixel-diff regression suite yet.
16. The demo has not been exercised by real mouse/keyboard input in a live window.

## Scope
17. "All components" in gpui-kit includes `webview`, `shell`, `fps`, `assets`, `kit` crates. Not planned; confirm they stay out.
18. gpui-kit's plot module is a custom charting engine; the port uses ScottPlot, so chart look and API will differ.

## Added during Batch 4 (please confirm)
19. **`AvaloniaEdit.TextMate` 12.0.0** (MIT) was added. It is the official bridge between AvaloniaEdit and TextMateSharp, so the
    named pair cannot work together without it. Also pulled in transitively: `Onigwrap`, `ColorDocument.Avalonia`, `ColorTextBlock.Avalonia`,
    `Markdown.Avalonia.*` helpers (SyntaxHigh/Svg/Html/Tight), `Avalonia.Skia`. Licences of these transitive packages were not individually checked.
20. **Version skew**: AvaloniaEdit/ScottPlot 12.0.0 declare Avalonia 12.0.0 while the app uses 12.1.4. NuGet resolves up; no runtime
    problems seen in tests, but it has not been exercised beyond construction.

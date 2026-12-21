# Tangent

A graphing calculator for Windows, built for calculus. It works like the handheld graphing calculators used in high-school math class: Y=, WINDOW, ZOOM, TRACE, GRAPH, the CALC menu, TABLE, and 2nd/ALPHA keys. It also adds what a desktop does better: a large screen, mouse pan and zoom, and a typing keyboard.

![Graph with a shaded integral](docs/graph.png)

## Features

**Like the handheld you know**
- Home screen with history: arrow up to reuse earlier entries or answers, `Ans`, `→` to store into A–Z, ENTER on an empty line repeats the last entry, and 2nd ENTER (ENTRY) recalls earlier entries.
- Operators on an empty line start with `Ans` (press − then 5 to get `Ans-5`).
- Missing closing parentheses are fine: `sin(π/2` works.
- Errors look like the handheld's (`ERR:SYNTAX`, `ERR:DIVIDE BY 0`, `ERR:NONREAL ANSWER`…), with **1:Quit 2:Goto**. Goto puts the cursor on the problem.
- **Y=** editor with 10 functions. Toggle each one on or off with its `=`. Line styles: line, thick, dotted, shade above, shade below.
- **WINDOW** and **TBLSET** take expressions (`2π`, `-e^2`).
- **ZOOM**: ZBox, Zoom In/Out, ZDecimal, ZSquare, ZStandard, ZTrig, ZInteger, ZoomFit, ZPrevious, ZoomSto/ZoomRcl.
- **TRACE** steps across the screen in 264 even steps, the same step size as the TI-84 CE, so ZDecimal gives ΔX = 0.05. Up/down switches functions. Type a number to jump to that X. ENTER re-centres the window on the cursor.
- **CALC**: value, zero, minimum, maximum, intersect, dy/dx, ∫f(x)dx. Each one prompts in order: Left Bound? → Right Bound? → Guess?.
- **TABLE** scrolls without limit in both directions.
- `nDeriv(`, `fnInt(`, `fMin(`, `fMax(`, `Σ(`, `solve(`, `►Frac`, `nPr`, `nCr`, `!`, `logBASE(`, plus MATH, TEST, VARS and CATALOG menus.
- RADIAN/DEGREE, FLOAT/FIX 0–9, NORMAL/SCI/ENG.

**Beyond the handheld**
- **Accurate calculus.** Derivatives use Richardson extrapolation. Integrals use adaptive Gauss–Kronrod. Minima and maxima are refined to full precision, so you see `X=-1`, not `X=-0.9999996`.
- **dy/dx knows when the derivative doesn't exist**: at corners like |x| at 0, at cusps, and at vertical tangents like ∛x at 0. A TI would show 0 for `nDeriv(abs(X),X,0)`.
- **tangent** and **inflection** are in the CALC menu. The tangent tool draws the line and shows its equation, `y=3.75x-6.75`.
- **dy/dx draws a live tangent line** that follows the cursor.
- **Clean graphs.** The plotter refines steep parts of the curve, so there are no fake vertical lines at asymptotes (tan, 1/x). Curves like √x start exactly at the edge of their domain.
- **Labelled axes**, in multiples of π when Xscl is a fraction of π (ZTrig).
- `sec(`, `csc(`, `cot(` built in. Real cube roots of negatives work: `(-8)^(1/3) = -2`.
- **Mouse**: drag to pan, wheel to zoom, right-drag to box-zoom. Click a curve to trace it.
- Light or dark screen (MODE).
- Everything is kept between sessions: functions, window, variables and history.

![Tangent line on a dark screen](docs/tangent-dark.png)

## Keyboard

| Key | Does | | Key | Does |
|---|---|---|---|---|
| F1 | Y= | | F7 | CALC |
| F2 | WINDOW | | F8 | MODE |
| F3 | ZOOM | | F9 | MATH |
| F4 | TRACE | | F11 | FORMAT |
| F5 | GRAPH | | F12 | TBLSET |
| F6 | TABLE | | Esc | CLEAR |
| Ctrl+Q | QUIT (home) | | Shift+Enter | ENTRY |
| Ctrl+V / Ctrl+C | paste / copy last answer | | Ctrl+K | show/hide keypad |

Typing works as you'd expect: `x^2`, `sqrt(`, `pi`, `->` (becomes `→`), `<=`, `!=`.

## Build and run

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download) on Windows 10 or 11.

```powershell
dotnet run --project src/Tangent              # run
dotnet test                                   # engine tests
dotnet publish src/Tangent -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o dist
```

## Layout

```
src/Tangent.Engine   math engine: lexer, parser, evaluator, numerics, number formatting (no UI)
src/Tangent          WPF app: views (home, Y=, graph, table, menus), keypad, rendering
tests/               xUnit tests for the engine
```

## Acknowledgements

Tangent's design was inspired by [NumWorks Epsilon](https://github.com/numworks/epsilon), with its clean graphing workflow and calculate panel, and by [Microsoft Calculator](https://github.com/microsoft/calculator), with its Windows-native look. It contains no code from either project. Their licenses differ: NumWorks Epsilon is CC BY-NC-SA, Microsoft Calculator is MIT, and Microsoft Calculator's graphing engine is not open source. TI-84 is a trademark of Texas Instruments. Tangent is not affiliated with Texas Instruments, NumWorks or Microsoft.

## License

MIT

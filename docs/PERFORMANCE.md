# Resource budget and observed results

The live measurements below were recorded against version 0.1. Version 0.2 adds a logo, drag/keyboard editing, installed-mode settings storage, and four-edge physical routing. The background architecture still has no recurring application timer or UI framework, but the old movement measurements must not be treated as a new benchmark of the extended engine. Packaging/design tooling and the SDK validation helpers are not installed with the program.

The goal is a background engine that is effectively idle when there is no input, uses single-digit MiB of working memory, and stays responsive during continuous mouse movement. The fresh native process met the initial memory target, but its working set after interactive use is about 12 MiB and exceeds that target. Private memory remains under 2 MiB. Long-run stability, latency and hardware-specific polling-rate behavior remain to be measured.

## Live movement and idle comparison

Recorded on the existing user-launched engine (PID 5404), with its real saved physical layout, on 2026-11-17 UTC. The user was asked to move continuously and cross screens during the movement phase, then leave the mouse still for the idle phase. No cursor input was generated, no memory was trimmed, and the engine was not restarted, paused or reconfigured by the observer.

| Metric | Movement / crossings | Following idle phase |
|---|---:|---:|
| Duration | 30.007 s | 30.01 s |
| Process CPU-time increment | 125.000 ms | 0.000 ms reported |
| Average CPU, total of 24 logical processors | 0.01736% | 0.00000% reported |
| Average CPU, relative to one logical processor | 0.41657% | 0.00000% reported |
| Working set | 11.88 MiB | 11.83-11.88 MiB |
| Private bytes | 1.91 MiB | 1.79-1.91 MiB |
| Process cycle increment | 1,489,073,404 | 111,571,693 |

125 ms over 30 seconds is about 4.17 ms of process CPU time per second. The raw process-cycle counts show that the idle phase was not literally free of execution despite the reported zero CPU-time increment. CPU time has accounting granularity. Cycles are not converted to milliseconds because clock frequency and scheduling vary.

The observer could read process counters but could not see the user app's hidden control window from its restricted desktop. Engine-state and mouse-callback fields are therefore **unavailable**, not zero. The movement phase is user-assisted; it is not a verified 1,000/8,000 Hz workload. These measurements do not capture all system-wide hook delivery costs or establish input latency. They do not prove crossings occurred at any particular frequency or that their alignment was correct.

Raw reports (each with a matching per-second CSV):

- `artifacts\live-benchmarks\20261117-032648.json` - movement/crossings.
- `artifacts\live-benchmarks\20261117-032737.json` - following idle phase.

Running engine SHA-256: `F630DBF022CA1EEEDF05721D722D255841C3DBA4EBE832CC394326C70EC48517`.

Run `bin\SeamlessMice.Observe.exe 30 label` to repeat. The read-only observer runs outside the measured process. The initial recorder checks failed on desktop visibility/default process-handle access; the final recorder uses `PROCESS_QUERY_LIMITED_INFORMATION` and records unavailable fields explicitly. Only completed samples above are used for this comparison.

## Native engine observation

Built with MSVC from Visual Studio Build Tools 2026, optimized x64 with the C runtime statically linked. Measured with the real low-level mouse hook installed and the settings editor closed. No memory trimming or synthetic mouse input was used.

| Metric | Observed |
|---|---:|
| Duration | 15.01 s |
| Mouse-move callbacks during observation | 0 |
| Reported process CPU-time increment | 0.000 ms |
| Working set | 8.71 MiB |
| Private bytes | 1.61 MiB |
| Handles | 120 |
| Threads | 4 |
| Logical processors | 24 |
| Windows Forms loaded in engine | No |

Compared with the initial managed observation below, the native process used about 54% less working memory and 85% fewer private bytes. This is a comparison between this project's two engines; it is not a benchmark against LittleBigMouse or physmouse. Zero reported CPU time is limited by OS accounting resolution and does not establish cost during movement.

The raw native observation is recorded in `artifacts\native-validation\metrics.txt`. The background engine is a roughly 158 KiB executable. Only the separate editor requires the .NET Framework already included in Windows 11.

## Managed baseline observation

Measured with the real low-level mouse hook installed, settings editor closed, two attached displays, and no synthetic input. This is a short observation on one machine, not a stability or high polling rate benchmark.

| Metric | Observed |
|---|---:|
| Duration | 15.01 s |
| Mouse-move callbacks during observation | 0 |
| Reported process CPU-time increment | 0.000 ms |
| Working set | 19.07 MiB |
| Private bytes | 10.54 MiB |
| Handles | 227 |
| Threads | 9 |
| Logical processors | 24 |
| Windows Forms loaded in engine | No |

Zero reported CPU time is bounded by the OS accounting resolution. It does not mean the cost is mathematically zero. These figures **do not establish CPU use during movement**. Working set and private bytes measure different things; both are included, and neither was artificially reduced by trimming memory.

The C# baseline misses the memory goal. The native engine removes the CLR from the persistent process.

## Managed geometry microbenchmark

Initial optimized x64 run, 10,000,000 iterations each:

- Interior geometry: approximately 10.5 ns/event; zero Gen0 collections during the loop.
- Seam geometry: approximately 23.3 ns/event; zero Gen0 collections during the loop.

This measures the pure coordinate calculation only. It excludes Win32 hook delivery, context switching, `CallNextHookEx`, clipping/full-screen checks, and `SetCursorPos`. It must not be extrapolated into an end-to-end CPU or input-latency claim. Zero collections alone is not proof that every code path allocates nothing; the callback and geometry were also inspected to avoid allocation on ordinary mouse movement.

## Hook callback microbenchmark

Recorded 2026-12-19 on an Intel Core Ultra 9 275HX, Windows 11 build 26300, MSVC 19.52 (x64, Release flags: `/O2 /MT /GL /sdl /guard:cf`, `/LTCG`). `native\hook-bench.cpp` calls the engine's real `mouse_proc` with synthetic `MSLLHOOKSTRUCT` events on a fixed two-screen layout. It installs no hook, creates no window, reads no settings, does not start or signal the engine, and never moves the cursor: every scenario is checked beforehand to end without `SetCursorPos`, and a warp aborts the run. The Shift, clipping and full-screen queries it reaches are the real, read-only Win32 calls. Each figure is the median of 9 trials of 200,000 events; "before" is the same harness built against `engine.cpp`/`geometry.hpp` at commit `bbc2a34`, run alternately with "after" three times (the spread between runs was within about 5%).

| Scenario (per event) | Before | After |
|---|---:|---:|
| Interior movement | 9.4-10.5 ns, 29-30 cycles | 9.8-10.0 ns, 30-31 cycles |
| Repeated push against the outer top edge | ~1,350 ns, ~3,870 cycles | ~50 ns, ~150 cycles |
| Repeated push into an outer corner | ~1,355 ns, ~3,900 cycles | ~65 ns, ~190 cycles |
| Repeated push against the outer bottom (taskbar) edge | ~1,350 ns, ~3,870 cycles | ~51 ns, ~152 cycles |
| Repeated push against the exposed part of an internal seam | ~1,350 ns, ~3,870 cycles | ~50 ns, ~150 cycles |

**What changed.** Previously every event whose edge probe left the source screen ran the Shift/clipping/full-screen checks (`GetAsyncKeyState`, `GetClipCursor`, `GetForegroundWindow`, `GetShellWindow`, `GetDesktopWindow`, `GetClientRect`, `ClientToScreen`) before the pure geometry. Holding the pointer against an edge that leads nowhere (screen corners, the taskbar edge, the uncovered part of a seam) is common and repeats at the device's polling rate, so at 1,000-8,000 Hz this cost roughly 1.3-11 ms of CPU per second of pushing. `sm::route` (`native\geometry.hpp`) now evaluates the pure geometry first and consults the bypass only when its answer can change the outcome: a warp, or a change of the tracked screen. When the cursor would stay on the same screen either way, the result is identical and no system call is made. Real crossings make the same queries in the same order as before; a crossing that the bypass then cancels (Shift held, clipped cursor, full-screen window) additionally runs the ~10 ns pure geometry before its ~1.3 microseconds of queries. The seam path lives in a separate non-inlined function so the interior path keeps its previous code size and cost.

**Equivalence.** `checks.cpp` keeps a verbatim copy of the previous decision as an oracle and compares it with `sm::route` for every point in a 6-pixel band inside and outside each screen edge, every neighbouring previous position (including a repeated push) and both bypass answers, on five layouts (offset pair, vertical pair, reordered pair, a three-screen mixed-orientation layout with physical gaps, and a single screen): 7,447,860 cases, identical results, never more bypass queries (4,281,840 queries before, 3,827,328 after across the sweep). A deliberately wrong reordering fails this check. Geometry (`sm::move`) is unchanged, and all 21,792 managed/native parity vectors still replay exactly.

**Limits.** This measures the callback body in-process. It excludes Win32 hook delivery, the context switch into the engine, and the system-wide cost of `WH_MOUSE_LL`, which dominate end-to-end cost; it is not an input-latency or whole-engine CPU measurement. The crossing path itself cannot be timed by this harness without moving the real cursor and is not measured. Absolute numbers depend on the CPU, Windows build and what owns the foreground window. The managed engine (`src\Engine.cs`, kept only as `SeamlessMice.Managed.exe`) still uses the previous order; its observable decisions are the same.

Reproduce (any scratch directory, not `bin`; `build-native.cmd` does not build the benchmark):

```bat
cl /nologo /std:c++17 /O2 /MT /W4 /WX /EHsc /sdl /guard:cf /GL /DNDEBUG /D_CRT_SECURE_NO_WARNINGS /DUNICODE /D_UNICODE native\hook-bench.cpp /Fo<dir>\ /Fe<dir>\hook-bench.exe /link /LTCG /guard:cf /CETCOMPAT /SUBSYSTEM:CONSOLE user32.lib shell32.lib wtsapi32.lib crypt32.lib
<dir>\hook-bench.exe [events-per-trial] [trials]
```

To get the "before" column, copy `hook-bench.cpp` beside `git show bbc2a34:native/engine.cpp` and `git show bbc2a34:native/geometry.hpp` in another directory and build it there.

## Minimized editor

Two 30-second samples on 2026-12-19 compared the local pre-change editor with the new editor in separate .NET Framework processes. A small test host loaded each settings assembly, opened its form with zero opacity, minimized it, and allowed three seconds for startup. Neither process reported a CPU time increment in either sample. Private memory was 26.5 MiB before and 26.3–26.4 MiB after, including the host. The difference is small enough to treat as noise. Windows process-time resolution limits this measurement. It does not measure mouse input, the native engine, or memory during calibration. Closing the editor releases its entire process.

## Architecture budget

- Block in `GetMessage` when no event is available.
- No recurring application timer, display polling, foreground-window polling, or file watcher.
- One debounced, one-shot timer following display/resume notifications; cancel it after use.
- Keep the settings editor in a separate process that exits when closed.
- Keep display queries, configuration IO, process startup, and UI rendering outside the installed hook.
- Precompute panel scales when loading a layout.
- Use direct struct access for mouse events; no boxing, formatting, logging, allocations, or locks on ordinary movement.
- Only check bypass modifiers, clipping, and full-screen state when a move at an edge would warp the cursor or change the tracked screen; pushing against an edge that leads nowhere makes no system calls.
- Honor injected input and cursor clipping.

## Remaining measurements

1. Record full-engine CPU time, callback count, and latency during real 125/1,000/8,000 Hz movement, including movement along seams.
2. Validate crossings and window dragging in both directions on the actual desk layout.
3. Exercise real unplug/replug, sleep/wake, lock/unlock, full-screen games, pointer clipping, and elevated applications.
4. Run an extended session to assess stability and hook loss.

The native geometry executable passes 30,413 assertions including 21,792 golden-vector parity moves generated from the managed implementation and replayed in C++ (managed side: the 39-test xUnit suite; see README "Verification" for the full matrix). It also replays 7,447,860 hook-routing cases against the previous decision order. Simulated lifecycle notifications pass, but do not validate actual hardware transitions. Native geometry and hook-callback microbenchmarks exclude Win32 hook delivery and must not be used as an end-to-end CPU or latency claim.

Measurement contracts: [GetProcessTimes](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-getprocesstimes), [QueryProcessCycleTime](https://learn.microsoft.com/en-us/windows/win32/api/realtimeapiset/nf-realtimeapiset-queryprocesscycletime).

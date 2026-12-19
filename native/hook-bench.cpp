// Reproducible microbenchmark of the real low-level mouse hook callback (mouse_proc).
//
// Drives the engine's actual hook function with synthetic MSLLHOOKSTRUCT events on a
// fixed two-screen layout. It never installs a hook, creates a window, reads or writes
// settings, starts or signals the engine, or moves the cursor: every scenario is checked
// beforehand to end without SetCursorPos, and any warp aborts the run. Win32 queries made
// by the seam path (GetAsyncKeyState, GetClipCursor, GetForegroundWindow, ...) are real
// and read-only. CallNextHookEx is called with no installed chain, as the engine does.
//
// Not wired into build-native.cmd. Build into any scratch directory from a
// "x64 Native Tools" prompt (flags mirror the Release configuration):
//   cl /nologo /std:c++17 /O2 /MT /W4 /WX /EHsc /sdl /guard:cf /GL /DNDEBUG ^
//      /D_CRT_SECURE_NO_WARNINGS /DUNICODE /D_UNICODE native\hook-bench.cpp ^
//      /Fo<dir>\ /Fe<dir>\hook-bench.exe /link /LTCG /guard:cf /CETCOMPAT /SUBSYSTEM:CONSOLE ^
//      user32.lib shell32.lib wtsapi32.lib crypt32.lib
//   <dir>\hook-bench.exe [events-per-trial] [trials]
// To compare against an older engine, copy this file beside that revision's engine.cpp
// and geometry.hpp and build it there (it only uses mouse_proc, g, sm::prepare and sm::move).
#include <algorithm>
#include <chrono>
#include <cstdio>
#include "engine.cpp"

namespace {
sm::Panel bench_layout[] = {  // prepared once in wmain
    { { -2560, 300, 0, 1900 }, 344.6, 215.4, 100, 0, 0, 0 },
    { { 0, 0, 2560, 1440 }, 597.7, 336.2, 0, 0, 0, 344.6 },
};

struct Scenario {
    const char* name;
    int source;
    // Returns the event position for step i (the previous event becomes g.last).
    sm::Point (*point)(int i);
    // For a repeated push at the same pixel: the probe the engine derives from it.
    bool push; sm::Point probe;
};

sm::Point interior(int i) { return { 100 + (i % 2000), 100 + ((i * 7) % 1200) }; }
sm::Point top_edge(int) { return { 1280, 0 }; }
sm::Point top_right_corner(int) { return { 2559, 0 }; }
sm::Point taskbar_edge(int) { return { 1280, 1439 }; }
sm::Point exposed_seam(int) { return { 0, 10 }; }

const Scenario scenarios[] = {
    { "interior movement", 1, interior, false, { 0, 0 } },
    { "push: outer top edge", 1, top_edge, true, { 1280, -1 } },
    { "push: outer corner", 1, top_right_corner, true, { 2560, -1 } },
    { "push: outer bottom edge", 1, taskbar_edge, true, { 1280, 1440 } },
    { "push: exposed part of seam", 1, exposed_seam, true, { -1, 10 } },
};

bool never_warps(const Scenario& s) {
    if (!s.push) {
        for (int i = 0; i < 4000; ++i) {
            const sm::Point p = s.point(i);
            const sm::Rect& b = bench_layout[s.source].pixels;
            if (p.x <= b.left || p.x >= b.right - 1 || p.y <= b.top || p.y >= b.bottom - 1) return false;
        }
        return true;
    }
    const sm::Point p = s.point(0);
    const sm::Transition t = sm::move(bench_layout, 2, s.source, s.probe);
    return !t.reposition || (t.point.x == p.x && t.point.y == p.y);
}

void reset(const Scenario& s) {
    std::memcpy(g.panels, bench_layout, sizeof(bench_layout));
    g.count = 2;
    g.config.pause_fullscreen = true;
    g.paused = false; g.warping = false;
    g.source = s.source;
    g.last = s.point(0);
}

// Returns false if the callback ever reported a warp (it must not).
bool run(const Scenario& s, int events, double& ns, double& cycles) {
    MSLLHOOKSTRUCT input = {};
    ULONG64 c0 = 0, c1 = 0;
    QueryThreadCycleTime(GetCurrentThread(), &c0);
    const auto t0 = std::chrono::steady_clock::now();
    for (int i = 0; i < events; ++i) {
        const sm::Point p = s.point(i);
        input.pt.x = p.x; input.pt.y = p.y;
        if (mouse_proc(HC_ACTION, WM_MOUSEMOVE, reinterpret_cast<LPARAM>(&input)) == 1) return false;
    }
    const auto t1 = std::chrono::steady_clock::now();
    QueryThreadCycleTime(GetCurrentThread(), &c1);
    ns = std::chrono::duration<double, std::nano>(t1 - t0).count() / events;
    cycles = static_cast<double>(c1 - c0) / events;
    return g.source == s.source;
}
} // namespace

int wmain(int argc, wchar_t** argv) {
    const int events = argc > 1 ? _wtoi(argv[1]) : 200000;
    const int trials = argc > 2 ? _wtoi(argv[2]) : 9;
    if (events < 1000 || trials < 1 || trials > 99) return 2;
    for (auto& panel : bench_layout) sm::prepare(panel);
    std::printf("mouse_proc microbenchmark: %d events x %d trials per scenario (median / min ns, median cycles per event)\n", events, trials);
    for (const Scenario& s : scenarios) {
        if (!never_warps(s)) { std::fprintf(stderr, "ABORT: scenario '%s' could move the cursor\n", s.name); return 1; }
        double ns[99], cycles[99], unused_ns, unused_cycles;
        reset(s);
        if (!run(s, events / 10, unused_ns, unused_cycles)) { std::fprintf(stderr, "ABORT: '%s' warped or lost its screen\n", s.name); return 1; }
        for (int t = 0; t < trials; ++t) {
            reset(s);
            if (!run(s, events, ns[t], cycles[t])) { std::fprintf(stderr, "ABORT: '%s' warped or lost its screen\n", s.name); return 1; }
        }
        double sorted_ns[99], sorted_cycles[99];
        std::copy(ns, ns + trials, sorted_ns); std::copy(cycles, cycles + trials, sorted_cycles);
        std::sort(sorted_ns, sorted_ns + trials); std::sort(sorted_cycles, sorted_cycles + trials);
        std::printf("  %-28s %9.1f / %9.1f ns  %10.0f cycles\n", s.name, sorted_ns[trials / 2], sorted_ns[0], sorted_cycles[trials / 2]);
    }
    std::printf("Callbacks counted by the engine: %lu. Excludes Win32 hook delivery and context switches.\n",
        static_cast<unsigned long>(g.mouse_events));
    return 0;
}

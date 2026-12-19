#include "geometry.hpp"
#include <cstdio>
#include <climits>
#include <chrono>
#include <cstring>

namespace {
int assertions = 0;
bool check(bool value, const char* label) {
    ++assertions;
    if (!value) std::fprintf(stderr, "FAIL: %s\n", label);
    return value;
}
// Verbatim copy of the hook decision as shipped before sm::route: Shift/clipping/full-screen
// queries first, pure geometry second. Kept as the oracle for the reordered decision.
template <class Bypass>
sm::Step reference_route(const sm::Panel* panels, int count, int source, sm::Point last, sm::Point point, Bypass&& bypass) {
    const sm::Rect& bounds = panels[source].pixels;
    sm::Point probe = point;
    if (point.x == bounds.right - 1 && (last.x < point.x || (last.x == point.x && last.y == point.y))) ++probe.x;
    else if (point.x == bounds.left && (last.x > point.x || (last.x == point.x && last.y == point.y))) --probe.x;
    if (point.y == bounds.bottom - 1 && (last.y < point.y || (last.x == point.x && last.y == point.y))) ++probe.y;
    else if (point.y == bounds.top && (last.y > point.y || (last.x == point.x && last.y == point.y))) --probe.y;
    if (bounds.contains(probe)) return { false, source, point };
    if (bypass(bounds)) return { false, sm::find(panels, count, point), point };
    const sm::Transition move = sm::move(panels, count, source, probe);
    if (!move.reposition || (move.point.x == point.x && move.point.y == point.y)) return { false, source, point };
    return { true, move.screen, move.point };
}
struct RouteSweep { long long cases = 0, reference_queries = 0, route_queries = 0; bool ok = true; };
// Every point in a 6-pixel band around each source edge (inside and outside), every
// neighbouring previous position (including a repeated push), both bypass answers.
void sweep_routes(const sm::Panel* panels, int count, RouteSweep& sweep) {
    for (int source = 0; source < count && sweep.ok; ++source) {
        const sm::Rect& b = panels[source].pixels;
        auto visit = [&](sm::Point p) {
            for (int dx = -1; dx <= 1; ++dx) for (int dy = -1; dy <= 1; ++dy) for (int answer = 0; answer < 2; ++answer) {
                const sm::Point last = { p.x + dx, p.y + dy };
                int reference_calls = 0, route_calls = 0;
                const sm::Step r = reference_route(panels, count, source, last, p, [&](const sm::Rect& bounds) {
                    ++reference_calls; return answer != 0 && &bounds == &b; });
                const sm::Step n = sm::route(panels, count, source, last, p, [&](const sm::Rect& bounds) {
                    ++route_calls; return answer != 0 && &bounds == &b; });
                ++sweep.cases; sweep.reference_queries += reference_calls; sweep.route_queries += route_calls;
                if (r.warp != n.warp || r.source != n.source || r.last.x != n.last.x || r.last.y != n.last.y || route_calls > reference_calls) {
                    if (sweep.ok) std::fprintf(stderr, "FAIL: route source %d point (%d,%d) last (%d,%d) bypass %d: reference warp=%d screen=%d (%d,%d) route warp=%d screen=%d (%d,%d) queries %d/%d\n",
                        source, p.x, p.y, last.x, last.y, answer, r.warp ? 1 : 0, r.source, r.last.x, r.last.y, n.warp ? 1 : 0, n.source, n.last.x, n.last.y, reference_calls, route_calls);
                    sweep.ok = false;
                }
            }
        };
        for (int x = b.left - 3; x < b.right + 3; ++x) {
            if (x == b.left + 3) x = b.right - 3;
            for (int y = b.top - 3; y < b.bottom + 3; ++y) visit({ x, y });
        }
        for (int y = b.top - 3; y < b.bottom + 3; ++y) {
            if (y == b.top + 3) y = b.bottom - 3;
            for (int x = b.left + 3; x < b.right - 3; ++x) visit({ x, y });
        }
        visit({ (b.left + b.right) / 2, (b.top + b.bottom) / 2 });
    }
}
}
int main(int argc, char** argv) {
    sm::Panel panels[] = {
        { { -2560, 300, 0, 1900 }, 344.6, 215.4, 100, 0, 0 },
        { { 0, 0, 2560, 1440 }, 597.7, 336.2, 0, 0, 0 }
    };
    panels[0].left_mm = 0; panels[1].left_mm = 344.6;
    for (auto& p : panels) sm::prepare(p);
    bool ok = check(sm::valid_panel(panels[0]), "valid laptop geometry");
    ok &= check(!sm::move(panels, 2, 0, { -100, 900 }).reposition, "interior passes through");
    auto move = sm::move(panels, 2, 0, { 0, 1100 });
    ok &= check(move.reposition && move.screen == 1 && move.point.x == 0, "right crossing");
    const auto back = sm::move(panels, 2, 1, { -1, move.point.y });
    ok &= check(back.screen == 0 && std::abs(back.point.y - 1100) <= 2, "round trip");
    move = sm::move(panels, 2, 1, { -1, 10 });
    ok &= check(move.reposition && move.screen == 1 && move.point.x == 0, "exposed edge blocks");
    move = sm::move(panels, 2, 0, { INT_MAX, 1100 });
    ok &= check(move.screen == 1 && move.point.x == 2559, "positive overshoot clamps");
    move = sm::move(panels, 2, 1, { INT_MIN, 800 });
    ok &= check(move.screen == 0 && move.point.x == -2560, "negative overshoot clamps");
    ok &= check(sm::move(panels, 1, 0, { 0, 1100 }).screen == 0, "single monitor cannot cross");
    ok &= check(!sm::move(panels, 2, -1, { 0, 1100 }).reposition, "unknown source");
    sm::Panel vertical[] = {
        { {0,0,1000,1000},200,200,0,0,0,0 },
        { {1000,0,2000,1000},200,200,250,0,0,0 }
    };
    for (auto& p : vertical) sm::prepare(p);
    auto down = sm::move(vertical,2,0,{500,1000});
    ok &= check(down.screen == 1 && down.point.x == 1500 && down.point.y == 0,"vertical crossing follows dragged physical position");
    auto up = sm::move(vertical,2,1,{1500,-1});
    ok &= check(up.screen == 0 && up.point.x == 500 && up.point.y == 999,"reverse vertical crossing");
    auto reversed = panels[0]; reversed.left_mm = 1000;
    sm::Panel reordered[] = {reversed,panels[1]};
    ok &= check(sm::move(reordered,2,0,{-2561,1100}).screen == 1,"horizontal position overrides pixel monitor order");
    // Hook routing: the reordered decision must match the original one exactly while
    // never making more Shift/clipping/full-screen queries.
    sm::Panel trio[] = {
        { { 0, 0, 1920, 1080 }, 527, 296, 0, 0, 0, 0 },
        { { 1920, -200, 4480, 1240 }, 597, 336, -20, 0, 0, 540 },
        { { -1080, 0, 0, 1920 }, 170, 302, -50, 0, 0, -175 }
    };
    for (auto& p : trio) sm::prepare(p);
    RouteSweep sweep;
    sweep_routes(panels, 2, sweep);
    sweep_routes(vertical, 2, sweep);
    sweep_routes(reordered, 2, sweep);
    sweep_routes(trio, 3, sweep);
    sweep_routes(panels, 1, sweep);
    ok &= check(sweep.ok, "reordered hook routing matches the original decision");
    ok &= check(sweep.route_queries < sweep.reference_queries, "reordered hook routing skips redundant queries");
    int edge_queries = 0;
    const auto pushed = sm::route(panels, 2, 1, { 1280, 0 }, { 1280, 0 }, [&](const sm::Rect&) { ++edge_queries; return false; });
    ok &= check(!pushed.warp && pushed.source == 1 && edge_queries == 0, "pushing an outer edge makes no Win32 queries");
    const auto crossing = sm::route(panels, 2, 0, { -2, 1100 }, { -1, 1100 }, [&](const sm::Rect&) { ++edge_queries; return false; });
    ok &= check(crossing.warp && crossing.source == 1 && edge_queries == 1, "a real crossing still consults the bypass");
    const auto bypassed = sm::route(panels, 2, 0, { -2, 1100 }, { -1, 1100 }, [](const sm::Rect&) { return true; });
    ok &= check(!bypassed.warp && bypassed.source == 0 && bypassed.last.x == -1, "a bypassed crossing passes through");
    std::printf("Hook routing equivalence cases: %lld (bypass queries %lld -> %lld)\n", sweep.cases, sweep.reference_queries, sweep.route_queries);
    for (int source = 0; source < 2; ++source) {
        const auto& from = panels[source]; const auto& to = panels[1 - source];
        for (int y = from.pixels.top; y < from.pixels.bottom; ++y) {
            const double mm = from.top_mm + (y - from.pixels.top) * from.mm_per_y;
            move = sm::move(panels, 2, source, { source == 0 ? from.pixels.right : from.pixels.left - 1, y });
            ok &= check(panels[move.screen].pixels.contains(move.point), "correction lands inside a screen");
            if (mm >= to.top_mm && mm < to.top_mm + to.height_mm) {
                ok &= check(move.screen == 1 - source, "connected physical edge crosses");
                const double actual = to.top_mm + (move.point.y - to.pixels.top) * to.mm_per_y;
                ok &= check(std::abs(actual - mm) < to.mm_per_y + 0.000001, "physical height error below one target pixel");
            } else ok &= check(move.screen == source, "disconnected physical edge blocks");
        }
    }
    // Golden-vector parity replay: expected results were generated from the managed
    // Layout.Move (tools\GenerateParityVectors.cs). Any drift between the two
    // geometry implementations fails here with the exact vector line.
    int parity_moves = 0;
    if (argc < 2) {
        std::printf("Parity vectors skipped (pass tests\\parity-vectors.txt).\n");
    } else {
        FILE* vectors = std::fopen(argv[1], "r");
        ok &= check(vectors != nullptr, "parity vectors file opens");
        if (vectors) {
            char line[256];
            sm::Panel parsed[16];
            int parsed_count = 0;
            bool in_layout = false;
            int line_no = 0;
            while (ok && std::fgets(line, sizeof(line), vectors)) {
                ++line_no;
                char word[64] = {};
                if (std::sscanf(line, "%63s", word) != 1) continue;
                if (std::strcmp(word, "layout") == 0) { parsed_count = 0; in_layout = true; }
                else if (std::strcmp(word, "end") == 0) { in_layout = false; }
                else if (std::strcmp(word, "panel") == 0) {
                    int l, t, r, b; double w, h, top, left;
                    if (std::sscanf(line, "%*s %d %d %d %d %lf %lf %lf %lf", &l, &t, &r, &b, &w, &h, &top, &left) != 8 || parsed_count >= 16) {
                        std::fprintf(stderr, "FAIL: parity panel parse at line %d\n", line_no); ok = false; break;
                    }
                    parsed[parsed_count++] = { { l, t, r, b }, w, h, top, 0, 0, left };
                    sm::prepare(parsed[parsed_count - 1]);
                } else if (std::strcmp(word, "move") == 0) {
                    int src, x, y, reposition, screen, ex, ey;
                    if (!in_layout || std::sscanf(line, "%*s %d %d %d %d %d %d %d", &src, &x, &y, &reposition, &screen, &ex, &ey) != 7) {
                        std::fprintf(stderr, "FAIL: parity move parse at line %d\n", line_no); ok = false; break;
                    }
                    const auto result = sm::move(parsed, parsed_count, src, { x, y });
                    ++parity_moves; ++assertions;
                    if (result.reposition != (reposition != 0) || result.screen != screen || result.point.x != ex || result.point.y != ey) {
                        std::fprintf(stderr, "FAIL: parity line %d: move %d (%d,%d) expected reposition=%d screen=%d (%d,%d) got reposition=%d screen=%d (%d,%d)\n",
                            line_no, src, x, y, reposition, screen, ex, ey,
                            result.reposition ? 1 : 0, result.screen, result.point.x, result.point.y);
                        ok = false; break;
                    }
                }
            }
            std::fclose(vectors);
            ok &= check(parity_moves > 1000, "parity vectors contain the exhaustive sweeps");
            std::printf("Parity moves replayed: %d\n", parity_moves);
        }
    }
    if (!ok) return 1;
    std::printf("PASS: %d native geometry assertions.\n", assertions);
    volatile std::uint64_t checksum = 0;
    const auto start = std::chrono::steady_clock::now();
    constexpr int count = 10000000;
    for (int i = 0; i < count; ++i) {
        const int source = i & 1;
        const sm::Point proposed = source == 0 ? sm::Point{ i & 7, 300 + i % 1600 } : sm::Point{ -1 - (i & 7), i % 1440 };
        const auto result = sm::move(panels, 2, source, proposed);
        // Vary height/direction and consume all result coordinates so the compiler cannot
        // replace the benchmark with repeated addition of a constant seam height.
        checksum = checksum + static_cast<std::uint64_t>(result.point.x + result.point.y + result.screen + (result.reposition ? 1 : 0));
    }
    const auto elapsed = std::chrono::steady_clock::now() - start;
    std::printf("Native geometry seam: %.1f ns/event; checksum %llu. Excludes Win32 input delivery.\n",
        std::chrono::duration<double, std::nano>(elapsed).count() / count, static_cast<unsigned long long>(checksum));
    return 0;
}

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace SeamlessMice
{
    internal static class Checks
    {
        private static int assertions;
        private static void Assert(bool truth, string description)
        { assertions++; if (!truth) throw new Exception(description); }
        private static Layout Example()
        {
            return new Layout(new[] {
                new Panel("laptop", "16-inch 16:10 laptop", new PixelRect(-2560, 300, 0, 1900), 344.6, 215.4, 100),
                new Panel("main", "27-inch 16:9 monitor", new PixelRect(0, 0, 2560, 1440), 597.7, 336.2, 0)
            });
        }
        private static void Benchmark()
        {
            Layout layout = Example(); int checksum = 0;
            for (int i = 0; i < 10000; i++) checksum += layout.Move(0, new PixelPoint(-200, 900)).Screen;
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            int collections = GC.CollectionCount(0);
            Stopwatch watch = Stopwatch.StartNew();
            const int count = 10000000;
            for (int i = 0; i < count; i++) checksum += layout.Move(0, new PixelPoint(-200 + (i & 127), 900)).Screen;
            watch.Stop();
            Console.WriteLine("Geometry interior: {0:N1} ns/event, {1:N0} iterations, Gen0 collections: {2}", watch.Elapsed.TotalMilliseconds * 1000000 / count, count, GC.CollectionCount(0) - collections);
            collections = GC.CollectionCount(0); watch.Restart();
            for (int i = 0; i < count; i++) checksum += layout.Move(0, new PixelPoint(i & 7, 900)).Point.Y;
            watch.Stop();
            Console.WriteLine("Geometry seam: {0:N1} ns/event, {1:N0} iterations, Gen0 collections: {2}", watch.Elapsed.TotalMilliseconds * 1000000 / count, count, GC.CollectionCount(0) - collections);
            Console.WriteLine("Checksum: {0}. Geometry only; excludes Windows hook delivery, SetCursorPos and other OS calls.", checksum);
        }
        private static void DescribeDisplays()
        {
            Native.EnableDpi();
            foreach (Display d in Displays.Enumerate())
                Console.WriteLine("{0}: {1}x{2} at ({3},{4}); {5:0.0} x {6:0.0} mm, {7:0.0} inches; EDID={8}; ID={9}",
                    d.Name, d.Pixels.Width, d.Pixels.Height, d.Pixels.Left, d.Pixels.Top, d.WidthMm, d.HeightMm, d.Diagonal, d.HasPhysicalSize, d.Id);
        }
        private static ulong EngineMessage(IntPtr window, uint command, int parameter)
        {
            UIntPtr result;
            if (Native.SendMessageTimeoutW(window, command, new IntPtr(parameter), IntPtr.Zero, 2, 3000, out result) == IntPtr.Zero)
                throw new Exception("The engine did not respond to a control message.");
            return result.ToUInt64();
        }
        private static void EngineSmoke()
        {
            Native.EnableDpi();
            if (Native.FindWindowW(Native.WindowClass, null) != IntPtr.Zero)
                throw new Exception("Exit the running Seamless Mice instance before the engine smoke check.");
            string bin = AppDomain.CurrentDomain.BaseDirectory;
            string folder = Path.GetFullPath(Path.Combine(bin, "..", "artifacts", "engine-smoke"));
            Directory.CreateDirectory(folder);
            foreach (string file in new[] { "SeamlessMice.exe", "SeamlessMice.Core.dll" })
                File.Copy(Path.Combine(bin, file), Path.Combine(folder, file), true);
            string path = Path.Combine(folder, "seamless-mice.ini");
            var config = new Configuration();
            Display[] displays = Displays.Enumerate();
            Assert(displays.Length >= 1, "Engine smoke needs at least one connected screen.");
            // With a single screen the engine correctly stays in its waiting state
            // (query state 0) instead of installing the hook (state 1); the whole
            // pause/lock/power/corruption lifecycle is still exercised.
            ulong activeState = displays.Length >= 2 ? 1UL : 0UL;
            int observationMs = displays.Length >= 2 ? 15000 : 3000;
            if (activeState == 0UL) Console.WriteLine("Single-display engine smoke: expecting the waiting-for-second-screen state.");
            foreach (Display d in displays)
                config.Screens[d.Id] = new Calibration {
                    // Match Windows pixel geometry during the smoke check, avoiding a change to
                    // the user's physical calibration while testing the real hook lifecycle.
                    WidthMm = d.Pixels.Width * 0.25, HeightMm = d.Pixels.Height * 0.25, TopMm = d.Pixels.Top * 0.25 };
            config.Save(path);
            var start = new ProcessStartInfo(Path.Combine(folder, "SeamlessMice.exe"), "--background") {
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
            using (Process process = Process.Start(start))
            {
                IntPtr window = IntPtr.Zero;
                try
                {
                    Stopwatch startup = Stopwatch.StartNew();
                    while (window == IntPtr.Zero && !process.HasExited && startup.ElapsedMilliseconds < 5000)
                    { Thread.Sleep(25); window = Native.FindWindowW(Native.WindowClass, null); }
                    Assert(window != IntPtr.Zero, "Engine starts and owns its message window.");
                    Assert(EngineMessage(window, Native.WM_APP_QUERY, 0) == 0, "Unconfigured/disabled engine does not correct input.");
                    config.Enabled = true; config.Save(path);
                    EngineMessage(window, Native.WM_APP_RELOAD, 0);
                    Assert(EngineMessage(window, Native.WM_APP_QUERY, 0) == activeState, "Real mouse hook installs successfully (or waiting state with one screen).");
                    EngineMessage(window, Native.WM_APP_PAUSE, 0);
                    Assert(EngineMessage(window, Native.WM_APP_QUERY, 0) == 2, "Pause detaches the hook.");
                    EngineMessage(window, Native.WM_DISPLAYCHANGE, 0); Thread.Sleep(850);
                    Assert(EngineMessage(window, Native.WM_APP_QUERY, 0) == 2, "Manual pause survives display changes.");
                    EngineMessage(window, Native.WM_APP_RESUME, 0);
                    Assert(EngineMessage(window, Native.WM_APP_QUERY, 0) == activeState, "Resume reinstalls the hook (or waiting state with one screen).");
                    EngineMessage(window, Native.WM_WTSSESSION_CHANGE, 7);
                    Assert(EngineMessage(window, Native.WM_APP_QUERY, 0) == 0, "Session lock detaches the hook.");
                    EngineMessage(window, Native.WM_APP_RESUME, 0);
                    Assert(EngineMessage(window, Native.WM_APP_QUERY, 0) == 0, "Manual resume cannot override a locked session.");
                    EngineMessage(window, Native.WM_WTSSESSION_CHANGE, 8); Thread.Sleep(850);
                    Assert(EngineMessage(window, Native.WM_APP_QUERY, 0) == activeState, "Unlock notification restores correction (or waiting state with one screen).");
                    EngineMessage(window, Native.WM_POWERBROADCAST, 4);
                    Assert(EngineMessage(window, Native.WM_APP_QUERY, 0) == 0, "Suspend notification detaches the hook.");
                    EngineMessage(window, Native.WM_POWERBROADCAST, 18); Thread.Sleep(850);
                    Assert(EngineMessage(window, Native.WM_APP_QUERY, 0) == activeState, "Resume notification restores correction (or waiting state with one screen).");
                    EngineMessage(window, Native.WM_APP_PAUSE, 0);
                    EngineMessage(window, Native.WM_WTSSESSION_CHANGE, 7);
                    EngineMessage(window, Native.WM_WTSSESSION_CHANGE, 8); Thread.Sleep(850);
                    Assert(EngineMessage(window, Native.WM_APP_QUERY, 0) == 2, "Manual pause survives lock/unlock notifications.");
                    EngineMessage(window, Native.WM_POWERBROADCAST, 4);
                    EngineMessage(window, Native.WM_POWERBROADCAST, 18); Thread.Sleep(850);
                    Assert(EngineMessage(window, Native.WM_APP_QUERY, 0) == 2, "Manual pause survives suspend/resume notifications.");
                    EngineMessage(window, Native.WM_APP_RESUME, 0);
                    using (Process duplicate = Process.Start(start))
                    { Assert(duplicate.WaitForExit(3000) && duplicate.ExitCode == 0, "Duplicate engine exits without installing a second hook."); }
                    // Observe the running engine without injecting cursor input or trimming memory.
                    Thread.Sleep(1500); process.Refresh();
                    double beforeCpu = process.TotalProcessorTime.TotalMilliseconds;
                    ulong beforeEvents = EngineMessage(window, Native.WM_APP_QUERY, 1);
                    Stopwatch sample = Stopwatch.StartNew(); Thread.Sleep(observationMs); sample.Stop(); process.Refresh();
                    double cpuMs = process.TotalProcessorTime.TotalMilliseconds - beforeCpu;
                    ulong inputCount = EngineMessage(window, Native.WM_APP_QUERY, 1) - beforeEvents;
                    string metrics = String.Format(CultureInfo.InvariantCulture,
                        "Engine observation: {0:F3} CPU ms over {1:F2} s; {2:F5}% of one logical processor; {3:F5}% of total CPU ({4} logical processors).\r\n" +
                        "Working set: {5:F2} MiB; private bytes: {6:F2} MiB; handles: {7}; threads: {8}; WM_MOUSEMOVE callbacks: {9}.\r\n",
                        cpuMs, sample.Elapsed.TotalSeconds, cpuMs / sample.Elapsed.TotalMilliseconds * 100,
                        cpuMs / sample.Elapsed.TotalMilliseconds * 100 / Environment.ProcessorCount, Environment.ProcessorCount,
                        process.WorkingSet64 / 1048576.0, process.PrivateMemorySize64 / 1048576.0, process.HandleCount, process.Threads.Count, inputCount);
                    Console.Write(metrics); File.WriteAllText(Path.Combine(folder, "metrics.txt"), metrics);
                    bool formsLoaded = false;
                    foreach (ProcessModule module in process.Modules)
                        if (module.ModuleName.IndexOf("System.Windows.Forms", StringComparison.OrdinalIgnoreCase) >= 0) formsLoaded = true;
                    Assert(!formsLoaded, "Background engine does not load Windows Forms.");
                    Assert(!process.HasExited && EngineMessage(window, Native.WM_APP_QUERY, 0) == activeState, "Engine stays responsive after observation.");
                    File.WriteAllText(path, "enabled=not-a-boolean"); EngineMessage(window, Native.WM_APP_RELOAD, 0);
                    Assert(EngineMessage(window, Native.WM_APP_QUERY, 0) == 0, "Corrupt settings detach the hook and fail safely.");
                    config.Save(path); EngineMessage(window, Native.WM_APP_RELOAD, 0);
                    Assert(EngineMessage(window, Native.WM_APP_QUERY, 0) == activeState, "Valid calibration repairs the engine.");
                    var missing = new Configuration { Enabled = true }; missing.Save(path);
                    EngineMessage(window, Native.WM_APP_RELOAD, 0);
                    Assert(EngineMessage(window, Native.WM_APP_QUERY, 0) == 0, "Uncalibrated screens keep correction off.");
                    config.Save(path); EngineMessage(window, Native.WM_APP_RELOAD, 0);
                    Assert(EngineMessage(window, Native.WM_APP_QUERY, 0) == activeState, "Calibration restores correction.");
                }
                finally
                {
                    if (window != IntPtr.Zero) Native.PostMessageW(window, Native.WM_APP_EXIT, IntPtr.Zero, IntPtr.Zero);
                    if (!process.WaitForExit(3000)) { process.Kill(); process.WaitForExit(); }
                }
                Assert(process.ExitCode == 0, "Engine exits cleanly and removes its hook.");
            }
        }
        private static int Main(string[] args)
        {
            try
            {
                if (args.Length > 0 && args[0] == "--displays") { DescribeDisplays(); return 0; }
                if (args.Length == 0) Console.WriteLine("Unit and parity checks moved to xUnit: dotnet test tests\\SeamlessMice.Tests\\SeamlessMice.Tests.csproj");
                if (args.Length > 0 && args[0] == "--benchmark") Benchmark();
                if (args.Length > 0 && args[0] == "--engine-smoke") { EngineSmoke(); Console.WriteLine("PASS: {0:N0} assertions including engine lifecycle checks.", assertions); }
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine("FAIL: " + error); return 1; }
        }
    }
}

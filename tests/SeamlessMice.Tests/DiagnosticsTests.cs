using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace SeamlessMice.Tests
{
    public class DiagnosticsTests : IDisposable
    {
        private readonly string folder = Path.Combine(Path.GetTempPath(), "seamless-mice-diag-" + Guid.NewGuid().ToString("N"));
        private readonly string logPath;

        public DiagnosticsTests()
        {
            logPath = Path.Combine(folder, "seamless-mice.log");
            Diagnostics.Configure(logPath);
        }

        public void Dispose()
        {
            GC.SuppressFinalize(this);
            Diagnostics.Configure(null);
            try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        [Fact]
        public void WritesTimestampedInvariantLine()
        {
            Diagnostics.Info("hello diagnostics");
            string[] lines = File.ReadAllLines(logPath);
            Assert.Single(lines);
            Assert.Contains("[INFO] hello diagnostics", lines[0]);
            Assert.Contains("T", lines[0]);
            Assert.Contains("Z [INFO]", lines[0]);
        }

        [Fact]
        public void ErrorIncludesExceptionOnOneLine()
        {
            Diagnostics.Error("apply failed", new InvalidOperationException("boom\nline2"));
            string[] lines = File.ReadAllLines(logPath);
            Assert.Single(lines);
            Assert.Contains("[ERROR] apply failed :: InvalidOperationException: boom line2", lines[0]);
        }

        [Fact]
        public void RotationKeepsPreviousLog()
        {
            Diagnostics.Configure(logPath, 300);
            for (int i = 0; i < 10; i++) Diagnostics.Info("padding-" + i + new string('x', 80));
            Assert.True(File.Exists(logPath + ".old"));
            Assert.True(new FileInfo(logPath).Length <= 512);
        }

        [Fact]
        public void ConcurrentWritesLoseNoLines()
        {
            const int count = 200;
            Parallel.For(0, count, delegate(int i) { Diagnostics.Info("concurrent-" + i); });
            string[] lines = File.ReadAllLines(logPath);
            Assert.Equal(count, lines.Length);
            var seen = new HashSet<string>();
            foreach (string line in lines) Assert.True(seen.Add(line), "Duplicate or torn line: " + line);
        }

        [Fact]
        public void LoggingNeverThrowsForUnwritablePath()
        {
            Directory.CreateDirectory(folder);
            Diagnostics.Configure(folder); // a directory used as the log file path
            Exception error = Record.Exception(delegate { Diagnostics.Info("must not throw"); });
            Assert.Null(error);
        }
    }
}

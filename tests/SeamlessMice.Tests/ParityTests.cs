using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Xunit;

namespace SeamlessMice.Tests
{
    // Golden-vector parity: tests\parity-vectors.txt is generated with
    // tools\GenerateParityVectors.cs (managed Layout.Move) and replayed here in
    // C# and in native\checks.cpp, so any managed/native drift fails both sides.
    public class ParityTests
    {
        private static readonly char[] SpaceSeparator = { ' ' };
        private static string FindVectors()
        {
            string folder = AppDomain.CurrentDomain.BaseDirectory;
            while (!String.IsNullOrEmpty(folder))
            {
                string candidate = Path.Combine(folder, "tests", "parity-vectors.txt");
                if (File.Exists(candidate)) return candidate;
                DirectoryInfo parent = Directory.GetParent(folder);
                folder = parent == null ? null : parent.FullName;
            }
            throw new FileNotFoundException("tests\\parity-vectors.txt was not found above " + AppDomain.CurrentDomain.BaseDirectory);
        }

        private static double Number(string text) { return Double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture); }
        private static int Integer(string text) { return Int32.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture); }

        [Fact]
        public void ManagedGeometryMatchesGoldenVectors()
        {
            string[] lines = File.ReadAllLines(FindVectors());
            var panels = new List<Panel>();
            Layout layout = null;
            string layoutName = null;
            int moves = 0, layouts = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                string[] parts = lines[i].Split(SpaceSeparator, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0 || parts[0].StartsWith("#", StringComparison.Ordinal)) continue;
                if (parts[0] == "layout")
                {
                    panels.Clear();
                    layout = null;
                    layoutName = parts[1];
                    layouts++;
                }
                else if (parts[0] == "panel")
                {
                    panels.Add(new Panel("s" + panels.Count.ToString(CultureInfo.InvariantCulture), "", new PixelRect(Integer(parts[1]), Integer(parts[2]), Integer(parts[3]), Integer(parts[4])),
                        Number(parts[5]), Number(parts[6]), Number(parts[7]), Number(parts[8])));
                }
                else if (parts[0] == "move")
                {
                    if (layout == null) layout = new Layout(panels.ToArray());
                    Transition t = layout.Move(Integer(parts[1]), new PixelPoint(Integer(parts[2]), Integer(parts[3])));
                    string context = $"layout '{layoutName}' line {i + 1}: move {parts[1]} ({parts[2]},{parts[3]})";
                    Assert.True((parts[4] == "1") == t.Reposition, context);
                    Assert.Equal(Integer(parts[5]), t.Screen);
                    Assert.Equal(Integer(parts[6]), t.Point.X);
                    Assert.Equal(Integer(parts[7]), t.Point.Y);
                    moves++;
                }
            }
            Assert.True(layouts >= 3, "Expected at least three parity layouts.");
            Assert.True(moves > 1000, "Parity file looks truncated: only " + moves + " moves.");
        }
    }
}

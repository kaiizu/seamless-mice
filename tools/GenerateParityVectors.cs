using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using SeamlessMice;

internal static class GenerateParityVectors
{
    private static string Num(double value) { return value.ToString("R", CultureInfo.InvariantCulture); }
    private static string Int(int value) { return value.ToString(CultureInfo.InvariantCulture); }

    private static IEnumerable<Layout> Layouts()
    {
        yield return new Layout(new[] {
            new Panel("laptop", "16-inch 16:10 laptop", new PixelRect(-2560, 300, 0, 1900), 344.6, 215.4, 100),
            new Panel("main", "27-inch 16:9 monitor", new PixelRect(0, 0, 2560, 1440), 597.7, 336.2, 0)
        });
        yield return new Layout(new[] {
            new Panel("top", "Top", new PixelRect(0,0,1000,1000), 200, 200, 0, 0),
            new Panel("bottom", "Bottom", new PixelRect(1000,0,2000,1000), 200, 200, 250, 0)
        });
        yield return new Layout(new[] {
            new Panel("first", "First", new PixelRect(0,0,1000,1000), 200, 200, 0, 220),
            new Panel("second", "Second", new PixelRect(1000,0,2000,1000), 200, 200, 0, 0)
        });
        yield return new Layout(new[] {
            new Panel("only", "Only", new PixelRect(0, 0, 2560, 1440), 597.7, 336.2, 0)
        });
    }

    private static readonly string[] Names = { "example", "vertical", "reversed", "single" };
    private static readonly int[] LowOffsets = { -2, -1, 0 };
    private static readonly int[] HighOffsets = { -1, 0, 1 };

    private static void EmitMove(List<string> lines, Layout layout, int source, int x, int y)
    {
        Transition t = layout.Move(source, new PixelPoint(x, y));
        lines.Add("move " + Int(source) + " " + Int(x) + " " + Int(y) + " " + (t.Reposition ? "1" : "0") + " " + Int(t.Screen) + " " + Int(t.Point.X) + " " + Int(t.Point.Y));
    }

    public static int Main(string[] args)
    {
        if (args.Length < 1)
        {
            Console.Error.WriteLine("Usage: SeamlessMice.GenerateParityVectors <output-file>");
            return 2;
        }
        var lines = new List<string>
        {
            "# Seamless Mice managed/native geometry parity vectors. GENERATED FILE: do not edit by hand.",
            "# Regenerate with: tools\\SeamlessMice.GenerateParityVectors.csproj (dotnet run) or bin\\SeamlessMice.GenerateParityVectors.exe tests\\parity-vectors.txt",
            "# Format: panel <left> <top> <right> <bottom> <widthMm> <heightMm> <topMm> <leftMm> (Layout.Panels order)",
            "#         move <source> <x> <y> <reposition:0/1> <screen> <x> <y>"
        };
        int index = 0;
        foreach (Layout layout in Layouts())
        {
            string name = Names[index++];
            lines.Add("layout " + name);
            foreach (Panel p in layout.Panels)
            {
                lines.Add("panel " + Int(p.Pixels.Left) + " " + Int(p.Pixels.Top) + " " + Int(p.Pixels.Right) + " " + Int(p.Pixels.Bottom)
                    + " " + Num(p.WidthMm) + " " + Num(p.HeightMm) + " " + Num(p.TopMm) + " " + Num(p.LeftMm));
            }
            bool exhaustiveVertical = name == "vertical";
            for (int src = 0; src < layout.Panels.Length; src++)
            {
                Panel p = layout.Panels[src];
                int midX = p.Pixels.Left + p.Pixels.Width / 2, midY = p.Pixels.Top + p.Pixels.Height / 2;
                // Exhaustive horizontal seam sweeps (every pixel row, both directions).
                for (int y = p.Pixels.Top - 2; y <= p.Pixels.Bottom + 1; y++)
                {
                    EmitMove(lines, layout, src, p.Pixels.Right, y);
                    EmitMove(lines, layout, src, p.Pixels.Left - 1, y);
                }
                // Vertical seam sweeps: exhaustive for the vertical layout, sampled elsewhere.
                int step = exhaustiveVertical ? 1 : 113;
                for (int x = p.Pixels.Left - 2; x <= p.Pixels.Right + 1; x += step)
                {
                    EmitMove(lines, layout, src, x, p.Pixels.Bottom);
                    EmitMove(lines, layout, src, x, p.Pixels.Top - 1);
                }
                if (!exhaustiveVertical)
                {
                    foreach (int offset in LowOffsets)
                    {
                        EmitMove(lines, layout, src, p.Pixels.Left + offset, p.Pixels.Bottom);
                        EmitMove(lines, layout, src, p.Pixels.Left + offset, p.Pixels.Top - 1);
                    }
                    foreach (int offset in HighOffsets)
                    {
                        EmitMove(lines, layout, src, p.Pixels.Right + offset, p.Pixels.Bottom);
                        EmitMove(lines, layout, src, p.Pixels.Right + offset, p.Pixels.Top - 1);
                    }
                }
                // Sampled interior points.
                for (int x = p.Pixels.Left; x < p.Pixels.Right; x += 211)
                    for (int y = p.Pixels.Top; y < p.Pixels.Bottom; y += 167)
                        EmitMove(lines, layout, src, x, y);
                // Extreme deltas must clamp, never overflow.
                EmitMove(lines, layout, src, Int32.MaxValue, midY);
                EmitMove(lines, layout, src, Int32.MinValue, midY);
                EmitMove(lines, layout, src, midX, Int32.MaxValue);
                EmitMove(lines, layout, src, midX, Int32.MinValue);
                EmitMove(lines, layout, src, p.Pixels.Left - 1, p.Pixels.Top - 2);
                EmitMove(lines, layout, src, p.Pixels.Right, p.Pixels.Bottom + 1);
            }
            lines.Add("end");
        }
        File.WriteAllText(args[0], String.Join("\n", lines) + "\n", new UTF8Encoding(false));
        Console.WriteLine("Wrote " + lines.Count + " lines to " + args[0]);
        return 0;
    }
}

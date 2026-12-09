using System;
using Xunit;

namespace SeamlessMice.Tests
{
    public class GeometryTests
    {
        private static Layout Example()
        {
            return new Layout(new[] {
                new Panel("laptop", "16-inch 16:10 laptop", new PixelRect(-2560, 300, 0, 1900), 344.6, 215.4, 100),
                new Panel("main", "27-inch 16:9 monitor", new PixelRect(0, 0, 2560, 1440), 597.7, 336.2, 0)
            });
        }

        [Fact]
        public void InteriorMovementPassesThrough()
        {
            Transition t = Example().Move(0, new PixelPoint(-100, 500));
            Assert.False(t.Reposition);
            Assert.Equal(0, t.Screen);
        }

        [Fact]
        public void LeftToRightSeamPreservesPhysicalHeight()
        {
            Transition t = Example().Move(0, new PixelPoint(0, 1100));
            Assert.True(t.Reposition);
            Assert.Equal(1, t.Screen);
            Assert.Equal(0, t.Point.X);
            double expectedMm = 100 + 800 * (215.4 / 1600);
            Assert.True(Math.Abs(t.Point.Y * (336.2 / 1440) - expectedMm) < 336.2 / 1440,
                "Physical height, including Windows and physical vertical offsets.");
        }

        [Fact]
        public void RoundTripIsWithinDestinationPixelRounding()
        {
            Layout layout = Example();
            Transition seam = layout.Move(0, new PixelPoint(0, 1100));
            Transition back = layout.Move(1, new PixelPoint(-1, seam.Point.Y));
            Assert.Equal(0, back.Screen);
            Assert.True(Math.Abs(back.Point.Y - 1100) <= 2);
        }

        [Theory]
        [InlineData(10)]
        [InlineData(1439)]
        public void ExposedEdgeBlocksCrossing(int y)
        {
            Transition t = Example().Move(1, new PixelPoint(-1, y));
            Assert.True(t.Reposition);
            Assert.Equal(1, t.Screen);
            Assert.Equal(0, t.Point.X);
        }

        [Fact]
        public void OvershootScalesWithPixelDensity()
        {
            Transition t = Example().Move(0, new PixelPoint(40, 1100));
            Assert.Equal(1, t.Screen);
            Assert.InRange(t.Point.X, 1, 39);
        }

        [Fact]
        public void HugePositiveDeltaClampsInsideDestination()
        {
            Transition t = Example().Move(0, new PixelPoint(Int32.MaxValue, 1100));
            Assert.Equal(1, t.Screen);
            Assert.Equal(2559, t.Point.X);
        }

        [Fact]
        public void HugeNegativeDeltaDoesNotOverflow()
        {
            Transition t = Example().Move(1, new PixelPoint(Int32.MinValue, 800));
            Assert.Equal(0, t.Screen);
            Assert.Equal(-2560, t.Point.X);
        }

        [Fact]
        public void OuterAndUnconnectedEdgesCannotCross()
        {
            Layout layout = Example();
            Assert.Equal(0, layout.Move(0, new PixelPoint(-3000, 1100)).Screen);
            Assert.Equal(1, layout.Move(1, new PixelPoint(3000, 500)).Screen);
            Assert.Equal(0, layout.Move(0, new PixelPoint(-500, -10)).Screen);
        }

        [Fact]
        public void PixelLookupUsesExclusiveEdgesAndDetectsOffscreenPoints()
        {
            Layout layout = Example();
            Assert.Equal(0, layout.Find(new PixelPoint(-1, 500)));
            Assert.Equal(1, layout.Find(new PixelPoint(0, 500)));
            Assert.Equal(-1, layout.Find(new PixelPoint(-2000, 299)));
        }

        [Fact]
        public void UnknownSourcePassesThrough()
        {
            Assert.False(Example().Move(-1, new PixelPoint(100, 100)).Reposition);
        }

        [Fact]
        public void VerticalCrossingsWorkInBothDirections()
        {
            var vertical = new Layout(new[] {
                new Panel("top", "Top", new PixelRect(0,0,1000,1000), 200, 200, 0, 0),
                new Panel("bottom", "Bottom", new PixelRect(1000,0,2000,1000), 200, 200, 250, 0)
            });
            int topIndex = vertical.Panels[0].Id == "top" ? 0 : 1, bottomIndex = 1 - topIndex;
            Transition down = vertical.Move(topIndex, new PixelPoint(500, 1000));
            Assert.Equal(bottomIndex, down.Screen);
            Assert.Equal(1500, down.Point.X);
            Assert.Equal(0, down.Point.Y);
            Transition up = vertical.Move(bottomIndex, new PixelPoint(1500, -1));
            Assert.Equal(topIndex, up.Screen);
            Assert.Equal(500, up.Point.X);
            Assert.Equal(999, up.Point.Y);
        }

        [Fact]
        public void RoutingFollowsPhysicalPositionAfterHorizontalDrag()
        {
            var reversed = new Layout(new[] {
                new Panel("first", "First", new PixelRect(0,0,1000,1000), 200, 200, 0, 220),
                new Panel("second", "Second", new PixelRect(1000,0,2000,1000), 200, 200, 0, 0)
            });
            Assert.Equal(1, reversed.Move(0, new PixelPoint(-1, 500)).Screen);
        }

        [Fact]
        public void OverlappingPhysicalPanelsCannotBeApplied()
        {
            Assert.Throws<ArgumentException>(delegate {
                new Layout(new[] { new Panel("a","",new PixelRect(0,0,1000,1000),200,200,0,0), new Panel("b","",new PixelRect(1000,0,2000,1000),200,200,50,50) });
            });
        }

        [Fact]
        public void SingleMonitorLayoutCannotCross()
        {
            Layout layout = Example();
            var one = new Layout(new[] { layout.Panels[1] });
            Assert.Equal(0, one.Move(0, new PixelPoint(-1, 100)).Screen);
        }

        [Fact]
        public void PanelRejectsNaNSize() =>
            Assert.Throws<ArgumentException>(delegate { new Panel("", "", new PixelRect(0, 0, 100, 100), Double.NaN, 100, 0); });

        [Fact]
        public void PanelRejectsInfiniteOffset() =>
            Assert.Throws<ArgumentException>(delegate { new Panel("", "", new PixelRect(0, 0, 100, 100), 100, 100, Double.PositiveInfinity); });

        [Fact]
        public void EmptyLayoutIsRejected() =>
            Assert.Throws<ArgumentException>(delegate { new Layout(Array.Empty<Panel>()); });

        [Fact]
        public void DuplicatePanelsAreRejected()
        {
            Layout layout = Example();
            Assert.Throws<ArgumentException>(delegate { new Layout(new[] { layout.Panels[1], layout.Panels[1] }); });
        }

        [Theory]
        [InlineData(16, 2560, 1600)]
        [InlineData(24, 1920, 1080)]
        [InlineData(27, 3840, 2160)]
        public void DiagonalConversion(double inches, int pixelWidth, int pixelHeight)
        {
            var pixels = new PixelRect(0, 0, pixelWidth, pixelHeight);
            double width = Panel.WidthFromDiagonal(inches, pixels);
            double height = Panel.HeightFromDiagonal(inches, pixels);
            Assert.True(Math.Abs(Math.Sqrt(width * width + height * height) - inches * 25.4) < 0.000001);
        }

        // Sweep every vertical pixel on both screens; verify containment and physical correspondence.
        [Fact]
        public void EverySeamPixelLandsInsideARealScreenAtThePhysicalHeight()
        {
            Layout layout = Example();
            for (int src = 0; src < 2; src++)
            {
                Panel from = layout.Panels[src], to = layout.Panels[1 - src];
                for (int y = from.Pixels.Top; y < from.Pixels.Bottom; y++)
                {
                    double mm = from.TopMm + (y - from.Pixels.Top) * from.MmPerPixelY;
                    Transition t = layout.Move(src, new PixelPoint(src == 0 ? from.Pixels.Right : from.Pixels.Left - 1, y));
                    Assert.True(layout.Panels[t.Screen].Pixels.Contains(t.Point), $"Correction lands inside a real screen (src={src}, y={y}).");
                    if (mm >= to.TopMm && mm < to.TopMm + to.HeightMm)
                    {
                        Assert.Equal(1 - src, t.Screen);
                        double actual = to.TopMm + (t.Point.Y - to.Pixels.Top) * to.MmPerPixelY;
                        Assert.True(Math.Abs(actual - mm) < to.MmPerPixelY + 0.000001, $"Height error bounded by one target pixel (src={src}, y={y}).");
                    }
                    else
                    {
                        Assert.Equal(src, t.Screen);
                    }
                }
            }
        }
    }
}

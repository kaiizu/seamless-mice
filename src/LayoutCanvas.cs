using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace SeamlessMice
{
    internal sealed partial class LayoutCanvas : Control
    {
        internal Display[] Displays;
        internal Configuration Config;
        internal int Selected;
        internal event Action<int> SelectionChanged;
        internal event Action LayoutChanged;
        private RectangleF[] hitboxes = Array.Empty<RectangleF>();
        // dragEmitted: LayoutChanged already fired during the current drag, so a mouse
        // move that leaves the layout unchanged need not fire it (or repaint) again.
        private bool dragging, dragEmitted, fit = true;
        private int hovered = -1;
        private Point dragOrigin;
        private double originalLeft, originalTop, scale = 1, offsetX, offsetY;

        // Snap guides: thin dashed horizontal lines on the dragged screen's top,
        // centre or bottom while it lines up with another screen's edge/centre.
        // Kept in millimetres (no display indices) and drawn only while dragging.
        private struct Guide { public bool On; public double Y, MinX, MaxX; }
        private const int GuideTop = 0, GuideCenter = 1, GuideBottom = 2, GuideCount = 3;
        // Positions are rounded to 0.1 mm after snapping, so an aligned edge is within 0.05 mm.
        private const double GuideEpsilonMm = 0.051;
        private readonly Guide[] guides = new Guide[GuideCount], nextGuides = new Guide[GuideCount];

        private Font indexFont, nameFont, sizeFont, emptyFont;
        private readonly SolidBrush gridBrush = new SolidBrush(Theme.CanvasGrid);
        private readonly SolidBrush selectedFill = new SolidBrush(Theme.AccentSoft);
        private readonly SolidBrush plainFill = new SolidBrush(Theme.PanelFill);
        private readonly SolidBrush badgeBrush = new SolidBrush(Theme.Badge);
        private readonly SolidBrush inkBrush = new SolidBrush(Theme.Ink);
        private readonly SolidBrush mutedBrush = new SolidBrush(Theme.Muted);
        private readonly SolidBrush accentBrush = new SolidBrush(Theme.Accent);
        private readonly SolidBrush whiteBrush = new SolidBrush(Color.White);
        private readonly SolidBrush shadowBrush = new SolidBrush(Color.FromArgb(28, Theme.Ink));
        private Pen selectedPen, hoverPen, edgePen, framePen, focusPen, guidePen;
        private readonly StringFormat centered = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };

        internal LayoutCanvas()
        {
            DoubleBuffered = true;
            TabStop = true;
            BackColor = Theme.Surface;
            AccessibleName = "Physical display layout. Drag a screen or use arrow keys.";
            SetStyle(ControlStyles.Selectable, true);
            SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
            RefreshScaleFonts();
        }

        // Recreates fonts/pens at the current Theme scale; the settings form calls
        // this when the window moves to a monitor with a different DPI.
        internal void RefreshScaleFonts()
        {
            Font oldIndex = indexFont, oldName = nameFont, oldSize = sizeFont, oldEmpty = emptyFont;
            Pen oldSelected = selectedPen, oldHover = hoverPen, oldEdge = edgePen, oldFrame = framePen;
            Pen oldFocus = focusPen, oldGuide = guidePen;
            indexFont = Theme.CreateSemibold(12f);
            nameFont = Theme.CreateSemibold(11f);
            sizeFont = Theme.CreateFont(9f);
            emptyFont = Theme.CreateFont(10.5f);
            selectedPen = new Pen(Theme.Accent, Theme.Scaled(2f));
            hoverPen = new Pen(Theme.BorderStrong, Theme.Scaled(1.5f));
            edgePen = new Pen(Theme.PanelEdge, Theme.Scaled(1f));
            framePen = new Pen(Theme.Border, Theme.Scaled(1f));
            focusPen = new Pen(Theme.Accent, Theme.Scaled(1.4f));
            guidePen = CreateGuidePen();
            if (oldIndex != null) oldIndex.Dispose();
            if (oldName != null) oldName.Dispose();
            if (oldSize != null) oldSize.Dispose();
            if (oldEmpty != null) oldEmpty.Dispose();
            if (oldSelected != null) oldSelected.Dispose();
            if (oldHover != null) oldHover.Dispose();
            if (oldEdge != null) oldEdge.Dispose();
            if (oldFrame != null) oldFrame.Dispose();
            if (oldFocus != null) oldFocus.Dispose();
            if (oldGuide != null) oldGuide.Dispose();
            Invalidate();
        }

        // Whole device pixels keep the line crisp (1 px at 100-175%, 2 px at 200%...);
        // the dash lengths follow the exact scale (the pattern is in pen widths).
        private static Pen CreateGuidePen()
        {
            float width = Math.Max(1f, (float)Math.Floor(Theme.Scale));
            float unit = Math.Max(0.01f, Theme.Scale) / width;
            return new Pen(Theme.Accent, width) { DashPattern = new[] { 4f * unit, 3f * unit } };
        }

        internal void Fit() { fit = true; Invalidate(); }

        internal void ApplyPalette()
        {
            BackColor = Theme.Surface;
            gridBrush.Color = Theme.CanvasGrid;
            selectedFill.Color = Theme.AccentSoft;
            plainFill.Color = Theme.PanelFill;
            badgeBrush.Color = Theme.Badge;
            inkBrush.Color = Theme.Ink;
            mutedBrush.Color = Theme.Muted;
            accentBrush.Color = Theme.Accent;
            selectedPen.Color = Theme.Accent;
            hoverPen.Color = Theme.BorderStrong;
            edgePen.Color = Theme.PanelEdge;
            framePen.Color = Theme.Border;
            focusPen.Color = Theme.Accent;
            guidePen.Color = Theme.Accent;
            shadowBrush.Color = Color.FromArgb(28, Theme.Ink);
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Fit();
        }

        protected override bool IsInputKey(Keys key)
        {
            Keys code = key & Keys.KeyCode;
            return code == Keys.Left || code == Keys.Right || code == Keys.Up || code == Keys.Down || base.IsInputKey(key);
        }

        internal void Nudge(int x, int y, bool fast)
        {
            if (Config == null || Displays == null || Selected < 0 || Selected >= Displays.Length) return;
            Calibration c = Config.Screens[Displays[Selected].Id];
            double step = fast ? 10 : 1;
            c.LeftMm = Math.Max(-10000, Math.Min(10000, c.LeftMm + x * step));
            c.TopMm = Math.Max(-10000, Math.Min(10000, c.TopMm + y * step));
            ClearGuides();
            Changed();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape && dragging)
            {
                Calibration c = Config.Screens[Displays[Selected].Id];
                c.LeftMm = originalLeft;
                c.TopMm = originalTop;
                dragging = false;
                ClearGuides();
                Capture = false;
                Cursor = Cursors.Default;
                Changed();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Menu && dragging)
            {
                // Alt turns snapping off for the next move; hide the guides at once.
                // The position itself only changes on the next mouse move, as before.
                UpdateGuides(false);
            }
            else if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right || e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
            {
                Nudge(e.KeyCode == Keys.Left ? -1 : e.KeyCode == Keys.Right ? 1 : 0,
                    e.KeyCode == Keys.Up ? -1 : e.KeyCode == Keys.Down ? 1 : 0, e.Shift);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            // Alt released mid-drag: show the alignments the current position already has.
            if (e.KeyCode == Keys.Menu && dragging) UpdateGuides(true);
        }

        private int HitTest(Point point)
        {
            for (int i = hitboxes.Length - 1; i >= 0; i--) if (hitboxes[i].Contains(point)) return i;
            return -1;
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            int hit = HitTest(e.Location);
            if (hit < 0) return;
            Selected = hit;
            if (SelectionChanged != null) SelectionChanged(hit);
            Calibration c = Config.Screens[Displays[hit].Id];
            originalLeft = c.LeftMm;
            originalTop = c.TopMm;
            dragOrigin = e.Location;
            ClearGuides();
            dragging = true;
            dragEmitted = false;
            hovered = hit;
            Capture = true;
            Cursor = Cursors.SizeAll;
            Invalidate();
        }

        internal void DragTo(double desiredLeft, double desiredTop, bool snap)
        {
            if (Config == null || Displays == null || Selected < 0 || Selected >= Displays.Length) return;
            Calibration c = Config.Screens[Displays[Selected].Id];
            double x = desiredLeft, y = desiredTop;
            double tolerance = 7 / Math.Max(0.01, scale), bestX = tolerance, bestY = tolerance;
            if (snap)
                for (int i = 0; i < Displays.Length; i++)
                {
                    if (i == Selected) continue;
                    Calibration q = Config.Screens[Displays[i].Id];
                    // Same candidates in the same order as before (the first of equally
                    // close candidates wins), without two array allocations per screen per move.
                    SnapCandidate(q.LeftMm, desiredLeft, ref bestX, ref x);
                    SnapCandidate(q.LeftMm + q.WidthMm, desiredLeft, ref bestX, ref x);
                    SnapCandidate(q.LeftMm - c.WidthMm, desiredLeft, ref bestX, ref x);
                    SnapCandidate(q.LeftMm + q.WidthMm - c.WidthMm, desiredLeft, ref bestX, ref x);
                    SnapCandidate(q.LeftMm + (q.WidthMm - c.WidthMm) / 2, desiredLeft, ref bestX, ref x);
                    SnapCandidate(q.TopMm, desiredTop, ref bestY, ref y);
                    SnapCandidate(q.TopMm + q.HeightMm, desiredTop, ref bestY, ref y);
                    SnapCandidate(q.TopMm - c.HeightMm, desiredTop, ref bestY, ref y);
                    SnapCandidate(q.TopMm + q.HeightMm - c.HeightMm, desiredTop, ref bestY, ref y);
                    SnapCandidate(q.TopMm + (q.HeightMm - c.HeightMm) / 2, desiredTop, ref bestY, ref y);
                }
            double left = Math.Round(Math.Max(-10000, Math.Min(10000, x)), 1);
            double top = Math.Round(Math.Max(-10000, Math.Min(10000, y)), 1);
            bool moved = left != c.LeftMm || top != c.TopMm;
            c.LeftMm = left;
            c.TopMm = top;
            UpdateGuides(snap);
            // Within one drag, a move that leaves the layout as already reported repeats
            // nothing: LayoutChanged would reload identical values and repaint the whole
            // canvas. Guide changes repaint themselves in UpdateGuides.
            if (moved || !dragging || !dragEmitted)
            {
                dragEmitted = dragging;
                Changed();
            }
        }

        private static void SnapCandidate(double candidate, double desired, ref double best, ref double value)
        {
            double distance = Math.Abs(candidate - desired);
            if (distance < best) { best = distance; value = candidate; }
        }

        // Recomputes which of the selected screen's top / centre / bottom lines up with
        // another screen (the same relations DragTo snaps to) and repaints only the
        // guide strips that changed. snap == false (Alt held) shows no guides.
        private bool UpdateGuides(bool snap)
        {
            for (int k = 0; k < GuideCount; k++) nextGuides[k] = default(Guide);
            if (snap && Config != null && Displays != null && Selected >= 0 && Selected < Displays.Length)
            {
                Calibration c = Config.Screens[Displays[Selected].Id];
                double top = c.TopMm, bottom = c.TopMm + c.HeightMm, center = c.TopMm + c.HeightMm / 2;
                double left = c.LeftMm, right = c.LeftMm + c.WidthMm;
                for (int i = 0; i < Displays.Length; i++)
                {
                    if (i == Selected) continue;
                    Calibration q = Config.Screens[Displays[i].Id];
                    double qTop = q.TopMm, qBottom = q.TopMm + q.HeightMm, qCenter = q.TopMm + q.HeightMm / 2;
                    double minX = Math.Min(left, q.LeftMm), maxX = Math.Max(right, q.LeftMm + q.WidthMm);
                    if (Aligned(top, qTop) || Aligned(top, qBottom)) MarkGuide(GuideTop, top, minX, maxX);
                    if (Aligned(center, qCenter)) MarkGuide(GuideCenter, center, minX, maxX);
                    if (Aligned(bottom, qTop) || Aligned(bottom, qBottom)) MarkGuide(GuideBottom, bottom, minX, maxX);
                }
            }
            bool changed = false;
            for (int k = 0; k < GuideCount; k++)
            {
                Guide now = guides[k], next = nextGuides[k];
                if (now.On == next.On && (!now.On || (now.Y == next.Y && now.MinX == next.MinX && now.MaxX == next.MaxX))) continue;
                if (now.On) InvalidateGuide(k);
                guides[k] = next;
                if (next.On) InvalidateGuide(k);
                changed = true;
            }
            return changed;
        }

        private static bool Aligned(double a, double b) { return Math.Abs(a - b) <= GuideEpsilonMm; }

        private void MarkGuide(int k, double y, double minX, double maxX)
        {
            if (!nextGuides[k].On)
            {
                nextGuides[k] = new Guide { On = true, Y = y, MinX = minX, MaxX = maxX };
                return;
            }
            nextGuides[k].MinX = Math.Min(nextGuides[k].MinX, minX);
            nextGuides[k].MaxX = Math.Max(nextGuides[k].MaxX, maxX);
        }

        private void ClearGuides()
        {
            for (int k = 0; k < GuideCount; k++)
                if (guides[k].On)
                {
                    InvalidateGuide(k);
                    guides[k].On = false;
                }
        }

        // Device-pixel geometry of guide k; the line runs a little past the aligned screens.
        private void GuideLine(int k, out float x1, out float x2, out float y)
        {
            float overhang = Theme.Scaled(14f);
            x1 = (float)(offsetX + guides[k].MinX * scale) - overhang;
            x2 = (float)(offsetX + guides[k].MaxX * scale) + overhang;
            y = (float)Math.Round(offsetY + guides[k].Y * scale);
        }

        private void InvalidateGuide(int k)
        {
            if (!IsHandleCreated) return;
            float x1, x2, y;
            GuideLine(k, out x1, out x2, out y);
            int pad = (int)Math.Ceiling(guidePen.Width) + 2;
            Invalidate(Rectangle.FromLTRB((int)Math.Floor(x1) - pad, (int)y - pad, (int)Math.Ceiling(x2) + pad, (int)y + pad));
        }

        private void DrawGuides(Graphics g)
        {
            SmoothingMode previous = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            for (int k = 0; k < GuideCount; k++)
            {
                if (!guides[k].On) continue;
                float x1, x2, y;
                GuideLine(k, out x1, out x2, out y);
                g.DrawLine(guidePen, x1, y, x2, y);
            }
            g.SmoothingMode = previous;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging)
            {
                DragTo(originalLeft + (e.X - dragOrigin.X) / scale, originalTop + (e.Y - dragOrigin.Y) / scale, (ModifierKeys & Keys.Alt) == 0);
                return;
            }
            int hit = HitTest(e.Location);
            if (hit == hovered) return;
            hovered = hit;
            Cursor = hit >= 0 ? Cursors.SizeAll : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (dragging || hovered < 0) return;
            hovered = -1;
            Cursor = Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;
            dragging = false;
            ClearGuides();
            Capture = false;
            hovered = HitTest(e.Location);
            Cursor = hovered >= 0 ? Cursors.SizeAll : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && dragging)
            {
                dragging = false;
                ClearGuides();
                hovered = -1;
                Cursor = Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        private void Changed()
        {
            if (LayoutChanged != null) LayoutChanged();
            if (fit || Selected < 0 || Selected >= hitboxes.Length) { Invalidate(); return; }
            RectangleF previous = hitboxes[Selected];
            RectangleF current = PanelBounds(Config.Screens[Displays[Selected].Id]);
            float padding = Theme.Scaled(7f);
            Invalidate(Rectangle.Ceiling(RectangleF.Inflate(RectangleF.Union(previous, current), padding, padding)));
        }

        private RectangleF PanelBounds(Calibration c)
        {
            return new RectangleF((float)(offsetX + c.LeftMm * scale), (float)(offsetY + c.TopMm * scale),
                (float)(c.WidthMm * scale), (float)(c.HeightMm * scale));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // Only grid dots that can touch the invalidated area are drawn; the rest
            // would be clipped anyway (same lattice as drawing them all).
            Rectangle clip = e.ClipRectangle;
            int gridStep = Math.Max(1, Theme.Scaled(28)), gridStart = Theme.Scaled(24);
            float dot = Theme.Scaled(1.5f);
            int dotReach = (int)Math.Ceiling(dot) + 1;
            int gridX0 = FirstGridLine(gridStart, gridStep, clip.Left - dotReach), gridY0 = FirstGridLine(gridStart, gridStep, clip.Top - dotReach);
            int gridX1 = Math.Min(Width, clip.Right + 1), gridY1 = Math.Min(Height, clip.Bottom + 1);
            for (int y = gridY0; y < gridY1; y += gridStep)
                for (int x = gridX0; x < gridX1; x += gridStep)
                    g.FillRectangle(gridBrush, x, y, dot, dot);
            g.DrawRectangle(framePen, 0, 0, Width - 1, Height - 1);
            if (Displays == null || Displays.Length == 0 || Config == null)
            {
                g.DrawString("No screens detected", emptyFont, mutedBrush, ClientRectangle, centered);
                return;
            }
            if (fit && !dragging)
            {
                double minX = Double.MaxValue, minY = Double.MaxValue, maxX = Double.MinValue, maxY = Double.MinValue;
                foreach (Display d in Displays)
                {
                    Calibration c = Config.Screens[d.Id];
                    minX = Math.Min(minX, c.LeftMm);
                    minY = Math.Min(minY, c.TopMm);
                    maxX = Math.Max(maxX, c.LeftMm + c.WidthMm);
                    maxY = Math.Max(maxY, c.TopMm + c.HeightMm);
                }
                scale = Math.Max(0.01, Math.Min((Width - Theme.Scaled(64)) / Math.Max(1, maxX - minX), (Height - Theme.Scaled(40)) / Math.Max(1, maxY - minY)));
                offsetX = (Width - (maxX - minX) * scale) / 2 - minX * scale;
                offsetY = (Height - (maxY - minY) * scale) / 2 - minY * scale;
                fit = false;
            }
            if (hitboxes.Length != Displays.Length) hitboxes = new RectangleF[Displays.Length];
            float panelRadius = Theme.Scaled(12f), shadowOffset = Theme.Scaled(3f), panelReach = shadowOffset + selectedPen.Width + 2;
            for (int i = 0; i < Displays.Length; i++)
            {
                Calibration c = Config.Screens[Displays[i].Id];
                RectangleF rect = PanelBounds(c);
                hitboxes[i] = rect;
                // Hitboxes stay complete; panels (shadow, border, labels) outside the
                // invalidated area are skipped because nothing of them would show.
                if (!clip.IntersectsWith(Rectangle.Ceiling(RectangleF.Inflate(rect, panelReach, panelReach)))) continue;
                bool isSelected = i == Selected;
                using (var shadowPath = Theme.RoundRect(new RectangleF(rect.X, rect.Y + shadowOffset, rect.Width, rect.Height), panelRadius))
                    g.FillPath(shadowBrush, shadowPath);
                using (var path = Theme.RoundRect(rect, panelRadius))
                {
                    g.FillPath(isSelected ? selectedFill : plainFill, path);
                    Pen border = isSelected ? selectedPen : i == hovered ? hoverPen : edgePen;
                    g.DrawPath(border, path);
                }
                if (rect.Width > Theme.Scaled(100) && rect.Height > Theme.Scaled(90))
                {
                    var badge = new RectangleF(rect.X + Theme.Scaled(8), rect.Y + Theme.Scaled(7), Theme.Scaled(26), Theme.Scaled(26));
                    g.FillEllipse(isSelected ? accentBrush : badgeBrush, badge);
                    g.DrawString((i + 1).ToString(CultureInfo.InvariantCulture), indexFont, isSelected ? whiteBrush : inkBrush, badge, centered);
                    g.DrawString(Displays[i].Name, nameFont, inkBrush, new RectangleF(rect.X + Theme.Scaled(8), rect.Y + rect.Height / 2 - Theme.Scaled(12), rect.Width - Theme.Scaled(16), Theme.Scaled(24)), centered);
                    string size = (Math.Sqrt(c.WidthMm * c.WidthMm + c.HeightMm * c.HeightMm) / 25.4).ToString("0.#", CultureInfo.CurrentCulture) + " in";
                    g.DrawString(size, sizeFont, mutedBrush, new RectangleF(rect.X + Theme.Scaled(10), rect.Y + rect.Height - Theme.Scaled(29), rect.Width - Theme.Scaled(20), Theme.Scaled(22)), centered);
                }
                else if (rect.Width > Theme.Scaled(28) && rect.Height > Theme.Scaled(28))
                {
                    g.DrawString((i + 1).ToString(CultureInfo.InvariantCulture), indexFont, inkBrush, new RectangleF(rect.X, rect.Y, rect.Width, rect.Height), centered);
                }
            }
            if (dragging) DrawGuides(g);
            if (Focused)
            {
                float inset = Theme.Scaled(4.5f);
                g.DrawRectangle(focusPen, inset, inset, Width - inset * 2, Height - inset * 2);
            }
        }

        // First grid coordinate (start + n * step, n >= 0) that is >= min.
        private static int FirstGridLine(int start, int step, int min)
        {
            return min <= start ? start : start + (min - start + step - 1) / step * step;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                indexFont.Dispose();
                nameFont.Dispose();
                sizeFont.Dispose();
                emptyFont.Dispose();
                gridBrush.Dispose();
                selectedFill.Dispose();
                plainFill.Dispose();
                badgeBrush.Dispose();
                inkBrush.Dispose();
                mutedBrush.Dispose();
                accentBrush.Dispose();
                whiteBrush.Dispose();
                selectedPen.Dispose();
                hoverPen.Dispose();
                edgePen.Dispose();
                framePen.Dispose();
                focusPen.Dispose();
                guidePen.Dispose();
                shadowBrush.Dispose();
                centered.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}

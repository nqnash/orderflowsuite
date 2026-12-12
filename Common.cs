using System;
using System.ComponentModel.DataAnnotations;
using System.Drawing;
using OFT.Rendering.Context;
using OFT.Rendering.Control;

namespace OrderFlowSuite
{
    /// <summary>Key that must be held for mouse dragging to move a panel.</summary>
    public enum DragKey
    {
        [Display(Name = "Option / Alt")] Alt,
        [Display(Name = "Control")] Control,
        [Display(Name = "Shift")] Shift,
        [Display(Name = "None (always draggable)")] None,
        [Display(Name = "Disabled (never draggable)")] Disabled
    }

    internal static class DragKeys
    {
        public static bool IsHeld(DragKey key, RenderControlMouseEventArgs e)
        {
            switch (key)
            {
                case DragKey.None: return true;
                case DragKey.Alt: return e.Alt;
                case DragKey.Control: return e.Control;
                case DragKey.Shift: return e.Shift;
                default: return false;
            }
        }
    }

    /// <summary>
    /// Lets a right-anchored panel be dragged left/right with the mouse.
    /// Double-click the panel to snap it back to the configured offset.
    /// Both only work while the configured drag key is held.
    /// </summary>
    internal sealed class PanelDrag
    {
        public int ExtraOffset;            // pixels added by dragging
        private bool _dragging;
        private int _startX, _startOffset;
        private Rectangle _bounds;
        private DateTime _lastClick = DateTime.MinValue;

        public bool IsDragging => _dragging;

        public void SetBounds(Rectangle r) => _bounds = r;

        private bool Hit(int x, int y)
        {
            var r = _bounds;
            return r.Width > 0 && x >= r.Left - 4 && x <= r.Right + 4 && y >= r.Top - 4 && y <= r.Bottom + 4;
        }

        public bool MouseDown(RenderControlMouseEventArgs e) => MouseDown(e, DragKey.None);

        public bool MouseDown(RenderControlMouseEventArgs e, DragKey key)
        {
            if (e.Button != RenderControlMouseButtons.Left || !DragKeys.IsHeld(key, e) || !Hit(e.X, e.Y)) return false;

            var now = DateTime.Now;
            if ((now - _lastClick).TotalMilliseconds < 400)
            {
                ExtraOffset = 0;
                _lastClick = DateTime.MinValue;
                return true;
            }
            _lastClick = now;
            _dragging = true;
            _startX = e.X;
            _startOffset = ExtraOffset;
            return true;
        }

        public bool MouseMove(RenderControlMouseEventArgs e)
        {
            if (!_dragging) return false;
            ExtraOffset = _startOffset - (e.X - _startX);
            return true;
        }

        public bool MouseUp()
        {
            if (!_dragging) return false;
            _dragging = false;
            return true;
        }
    }

    internal static class Gfx
    {
        public static Color Fade(Color c, double factor)
        {
            factor = Math.Max(0, Math.Min(1, factor));
            return Color.FromArgb((int)(c.A * factor), c.R, c.G, c.B);
        }

        public static Point[] Triangle(int cx, int cy, int size, bool pointUp)
        {
            int h = size / 2;
            return pointUp
                ? new[] { new Point(cx, cy - h), new Point(cx - h, cy + h), new Point(cx + h, cy + h) }
                : new[] { new Point(cx, cy + h), new Point(cx - h, cy - h), new Point(cx + h, cy - h) };
        }

        public static Point[] Diamond(int cx, int cy, int size)
        {
            int h = size / 2;
            return new[] { new Point(cx, cy - h), new Point(cx + h, cy), new Point(cx, cy + h), new Point(cx - h, cy) };
        }
    }
}

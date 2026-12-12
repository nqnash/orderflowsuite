using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Drawing;
using ATAS.Indicators;
using OFT.Rendering.Context;
using OFT.Rendering.Control;
using OFT.Rendering.Tools;
using OFT.Attributes;

namespace OrderFlowSuite
{
    [DisplayName("NQN - Tape Bubbles")]
    [Description("Live time & sales drawn as bubbles at their price: size = trade size, color = hit the ask (buy) or the bid (sell). " +
                 "Bubbles fade out over the delay you set. Hold the drag key (default Option) and drag the column to move it; double-click with it held to reset.")]
    [System.ComponentModel.Category("NQN Order Flow")]
    public class TapeBubbles : Indicator
    {
        private class Print
        {
            public DateTime Time;
            public decimal Price;
            public decimal Volume;
            public bool IsBuy;
        }

        // ── DISPLAY ──────────────────────────────────────────────────────────
        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Fade-out delay (seconds)", GroupName = "Display", Order = 10)]
        [Range(0.2, 120)]
        public double FadeSeconds { get; set; } = 4;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Drift left as bubbles age", GroupName = "Display", Order = 20)]
        public bool DriftWithAge { get; set; } = true;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Merge prints at same price & side (ms, 0 = off)", GroupName = "Display", Order = 30)]
        [Range(0, 5000)]
        public int MergeWindowMs { get; set; } = 250;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Show size on large bubbles", GroupName = "Display", Order = 40)]
        public bool ShowSize { get; set; } = true;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Only show size at or above (contracts)", GroupName = "Display", Order = 45)]
        [Range(0, 100000)]
        public int SizeLabelMin { get; set; } = 20;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Show column background", GroupName = "Display", Order = 50)]
        public bool ShowBackground { get; set; } = false;

        // ── SIZE ─────────────────────────────────────────────────────────────
        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Minimum trade size", GroupName = "Size", Order = 10)]
        [Range(0, 100000)]
        public int MinSize { get; set; } = 3;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Size at which bubble is full size", GroupName = "Size", Order = 20)]
        [Range(1, 100000)]
        public int FullSize { get; set; } = 100;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Min bubble diameter (px)", GroupName = "Size", Order = 30)]
        [Range(2, 60)]
        public int MinDiameter { get; set; } = 5;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Max bubble diameter (px)", GroupName = "Size", Order = 40)]
        [Range(6, 200)]
        public int MaxDiameter { get; set; } = 40;

        // ── COLORS ───────────────────────────────────────────────────────────
        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Buy (hit the ask)", GroupName = "Colors", Order = 10)]
        public Color BuyColor { get; set; } = Color.FromArgb(200, 40, 110, 235);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Sell (hit the bid)", GroupName = "Colors", Order = 20)]
        public Color SellColor { get; set; } = Color.FromArgb(200, 220, 50, 50);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Outline", GroupName = "Colors", Order = 30)]
        public Color OutlineColor { get; set; } = Color.FromArgb(160, 255, 255, 255);

        // ── POSITION ─────────────────────────────────────────────────────────
        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Offset from right edge (px)", GroupName = "Position", Order = 10)]
        [Range(0, 2000)]
        public int RightOffset { get; set; } = 260;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Column width (px)", GroupName = "Position", Order = 20)]
        [Range(20, 1000)]
        public int ColumnWidth { get; set; } = 120;

        // Hold this key to drag the column (double-click with it held to reset).
        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Drag key (hold to move)", GroupName = "Position", Order = 30)]
        public DragKey DragKey { get; set; } = DragKey.Alt;

        // ── STATE ────────────────────────────────────────────────────────────
        private readonly object _sync = new object();
        private readonly List<Print> _prints = new List<Print>();
        private readonly PanelDrag _drag = new PanelDrag();
        private readonly Action _timer;
        private DateTime _lastRedraw = DateTime.MinValue;

        public TapeBubbles() : base(true)
        {
            DenyToChangePanel = true;
            EnableCustomDrawing = true;
            DrawAbovePrice = true;
            SubscribeToDrawingEvents(DrawingLayouts.Final);
            DataSeries[0].IsHidden = true;
            _timer = OnTimer;
        }

        private const string IndicatorName = "NQN - Tape Bubbles";

        protected override void OnInitialize()
        {
            Name = IndicatorName; // charts saved under the old "OFS · Tape Bubbles" name keep it otherwise
            SubscribeToTimer(TimeSpan.FromMilliseconds(100), _timer);
        }
        protected override void OnDispose() => UnsubscribeFromTimer(TimeSpan.FromMilliseconds(100), _timer);

        protected override void OnCalculate(int bar, decimal value) { if (bar == 0 && Name != IndicatorName) Name = IndicatorName; }

        protected override void OnNewTrade(MarketDataArg trade)
        {
            if (trade.Volume < MinSize || trade.Direction == TradeDirection.Between) return;
            var isBuy = trade.Direction == TradeDirection.Buy;
            var now = DateTime.UtcNow;

            lock (_sync)
            {
                if (MergeWindowMs > 0)
                {
                    for (int i = _prints.Count - 1; i >= 0; i--)
                    {
                        var p = _prints[i];
                        if ((now - p.Time).TotalMilliseconds > MergeWindowMs) break;
                        if (p.Price == trade.Price && p.IsBuy == isBuy)
                        {
                            p.Volume += trade.Volume;
                            p.Time = now;
                            _prints.RemoveAt(i);
                            _prints.Add(p); // keep newest last so it draws on top
                            goto added;
                        }
                    }
                }
                _prints.Add(new Print { Time = now, Price = trade.Price, Volume = trade.Volume, IsBuy = isBuy });
                added:;
            }

            if ((DateTime.UtcNow - _lastRedraw).TotalMilliseconds > 50)
            {
                _lastRedraw = DateTime.UtcNow;
                RedrawChart();
            }
        }

        private void OnTimer()
        {
            bool any;
            lock (_sync)
            {
                var cutoff = DateTime.UtcNow.AddSeconds(-FadeSeconds);
                _prints.RemoveAll(p => p.Time < cutoff);
                any = _prints.Count > 0;
            }
            if (any) RedrawChart();
        }

        public override bool ProcessMouseDown(RenderControlMouseEventArgs e)
        {
            if (_drag.MouseDown(e, DragKey)) { RedrawChart(); return true; }
            return base.ProcessMouseDown(e);
        }

        public override bool ProcessMouseMove(RenderControlMouseEventArgs e)
        {
            if (_drag.MouseMove(e)) { RedrawChart(); return true; }
            return base.ProcessMouseMove(e);
        }

        public override bool ProcessMouseUp(RenderControlMouseEventArgs e)
        {
            if (_drag.MouseUp()) return true;
            return base.ProcessMouseUp(e);
        }

        protected override void OnRender(RenderContext context, DrawingLayouts layout)
        {
            var pcc = ChartInfo?.PriceChartContainer;
            if (pcc == null) return;

            var clip = context.ClipBounds;
            var right = clip.Right - RightOffset - _drag.ExtraOffset;
            var left = right - ColumnWidth;

            if (ShowBackground)
                context.FillRectangle(Color.FromArgb(14, 128, 128, 128), new Rectangle(left, clip.Top, ColumnWidth, clip.Height));
            _drag.SetBounds(new Rectangle(left, clip.Top, ColumnWidth, clip.Height));

            Print[] prints;
            lock (_sync) prints = _prints.ToArray();
            if (prints.Length == 0) return;

            var now = DateTime.UtcNow;
            var font = new RenderFont("Arial", 7);

            foreach (var p in prints)
            {
                var age = (now - p.Time).TotalSeconds;
                var life = 1 - age / FadeSeconds;
                if (life <= 0) continue;

                var t = Math.Min(1.0, Math.Sqrt((double)p.Volume / Math.Max(1, FullSize)));
                var d = (int)(MinDiameter + t * (MaxDiameter - MinDiameter));

                var x = DriftWithAge
                    ? right - d / 2 - (int)((1 - life) * (ColumnWidth - d))
                    : right - ColumnWidth / 2;
                var y = pcc.GetYByPrice(p.Price, false);
                if (y < clip.Top - d || y > clip.Bottom + d) continue;

                var rect = new Rectangle(x - d / 2, y - d / 2, d, d);
                context.FillEllipse(Gfx.Fade(p.IsBuy ? BuyColor : SellColor, life), rect);
                if (p.Volume >= FullSize) context.DrawEllipse(new RenderPen(Gfx.Fade(OutlineColor, life), 1.5f), rect);

                if (ShowSize && p.Volume >= SizeLabelMin)
                {
                    var s = p.Volume.ToString("0");
                    var sz = context.MeasureString(s, font);
                    context.DrawString(s, font, Gfx.Fade(Color.White, life), x - sz.Width / 2, y - sz.Height / 2);
                }
            }
        }
    }
}

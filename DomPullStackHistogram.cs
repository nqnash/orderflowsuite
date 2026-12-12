using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Drawing;
using System.Linq;
using ATAS.Indicators;
using OFT.Rendering.Context;
using OFT.Rendering.Control;
using OFT.Rendering.Tools;
using OFT.Attributes;

namespace OrderFlowSuite
{
    public enum PullStackMode { Mirrored, Segmented, Net }

    [DisplayName("NQN - DOM Pull/Stack Histogram")]
    [Description("Live order-book pulling and stacking accumulated per price, drawn as a histogram on the right. " +
                 "Hold the drag key (default Option) and drag the panel to move it; double-click it with the key held to reset position.")]
    public class DomPullStackHistogram : Indicator
    {
        private class Level { public decimal Stacked, Pulled; }

        // ── DISPLAY ──────────────────────────────────────────────────────────
        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Display mode", GroupName = "Display", Order = 10)]
        public PullStackMode Mode { get; set; } = PullStackMode.Mirrored;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Show numbers", GroupName = "Display", Order = 20)]
        public bool ShowNumbers { get; set; } = true;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Number font size", GroupName = "Display", Order = 30)]
        [Range(6, 16)]
        public int FontSize { get; set; } = 8;

        // ── COLORS ───────────────────────────────────────────────────────────
        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Stacked above price (asks)", GroupName = "Colors", Order = 10)]
        public Color AskStackColor { get; set; } = Color.FromArgb(200, 220, 50, 50);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Stacked below price (bids)", GroupName = "Colors", Order = 20)]
        public Color BidStackColor { get; set; } = Color.FromArgb(200, 40, 110, 235);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Pulled", GroupName = "Colors", Order = 30)]
        public Color PullColor { get; set; } = Color.FromArgb(180, 140, 140, 140);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Numbers", GroupName = "Colors", Order = 40)]
        public Color TextColor { get; set; } = Color.FromArgb(230, 255, 255, 255);

        // ── POSITION ─────────────────────────────────────────────────────────
        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Offset from right edge (px)", GroupName = "Position", Order = 10)]
        [Range(0, 2000)]
        public int RightOffset { get; set; } = 60;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Width (px)", GroupName = "Position", Order = 20)]
        [Range(40, 1000)]
        public int PanelWidth { get; set; } = 180;

        // Hold this key to drag the histogram (double-click with it held to reset).
        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Drag key (hold to move)", GroupName = "Position", Order = 30)]
        public DragKey DragKey { get; set; } = DragKey.Alt;

        // ── FILTER / GROUPING ────────────────────────────────────────────────
        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Minimum size per change (contracts)", GroupName = "Filter & grouping", Order = 10)]
        [Range(0, 100000)]
        public int MinSize { get; set; } = 0;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Auto-group levels by zoom", GroupName = "Filter & grouping", Order = 20)]
        public bool AutoBucket { get; set; } = true;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Ticks per bar (when auto is off)", GroupName = "Filter & grouping", Order = 30)]
        [Range(1, 400)]
        public int ManualBucketTicks { get; set; } = 1;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Min bar height in auto mode (px)", GroupName = "Filter & grouping", Order = 40)]
        [Range(2, 40)]
        public int MinBarPixels { get; set; } = 7;

        // ── RESET (both active; whichever fires first clears) ────────────────
        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Reset every N seconds (0 = off)", GroupName = "Reset", Order = 10)]
        [Range(0, 86400)]
        public int ResetSeconds { get; set; } = 60;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Reset when price moves N points from start (0 = off)", GroupName = "Reset", Order = 20)]
        [Range(0, 10000)]
        public decimal ResetDistance { get; set; } = 20;

        // ── STATE ────────────────────────────────────────────────────────────
        private readonly object _sync = new object();
        private readonly Dictionary<decimal, decimal> _ask = new Dictionary<decimal, decimal>();
        private readonly Dictionary<decimal, decimal> _bid = new Dictionary<decimal, decimal>();
        private readonly Dictionary<decimal, decimal> _traded = new Dictionary<decimal, decimal>();
        private readonly Dictionary<decimal, Level> _levels = new Dictionary<decimal, Level>();
        private DateTime _lastReset = DateTime.UtcNow;
        private DateTime _lastRedraw = DateTime.MinValue;
        private decimal _anchorPrice, _lastPrice;
        private bool _seeded;
        private readonly PanelDrag _drag = new PanelDrag();
        private readonly Action _timerCallback;

        public DomPullStackHistogram() : base(true)
        {
            DenyToChangePanel = true;
            EnableCustomDrawing = true;
            DrawAbovePrice = true;
            SubscribeToDrawingEvents(DrawingLayouts.Final);
            DataSeries[0].IsHidden = true;
            _timerCallback = OnTimer;
        }

        protected override void OnInitialize()
        {
            SubscribeToTimer(TimeSpan.FromSeconds(1), _timerCallback);
        }

        protected override void OnDispose()
        {
            UnsubscribeFromTimer(TimeSpan.FromSeconds(1), _timerCallback);
        }

        protected override void OnRecalculate()
        {
            lock (_sync)
            {
                _levels.Clear();
                _traded.Clear();
                _ask.Clear();
                _bid.Clear();
                _seeded = false;
                _anchorPrice = 0;
                _lastReset = DateTime.UtcNow;
            }
        }

        protected override void OnCalculate(int bar, decimal value)
        {
            if (bar != CurrentBar - 1) return;
            lock (_sync)
            {
                _lastPrice = GetCandle(bar).Close;
                if (_anchorPrice == 0) _anchorPrice = _lastPrice;
            }
        }

        private void SeedBook()
        {
            // Existing resting orders are the starting point — they don't count as "stacked".
            try
            {
                foreach (var d in MarketDepthInfo.GetMarketDepthSnapshot())
                {
                    if (d.Volume <= 0) continue;
                    if (d.DataType == MarketDataType.Ask) _ask[d.Price] = d.Volume;
                    else if (d.DataType == MarketDataType.Bid) _bid[d.Price] = d.Volume;
                }
            }
            catch { /* some feeds have no snapshot; the first updates seed instead */ }
            _seeded = true;
        }

        protected override void OnNewTrade(MarketDataArg trade)
        {
            lock (_sync)
            {
                _traded.TryGetValue(trade.Price, out var t);
                _traded[trade.Price] = t + trade.Volume;
                _lastPrice = trade.Price;
                if (_anchorPrice == 0) _anchorPrice = _lastPrice;
                CheckResets();
            }
        }

        protected override void MarketDepthChanged(MarketDataArg depth)
        {
            if (depth.DataType != MarketDataType.Ask && depth.DataType != MarketDataType.Bid) return;

            lock (_sync)
            {
                if (!_seeded) SeedBook();

                var book = depth.DataType == MarketDataType.Ask ? _ask : _bid;
                book.TryGetValue(depth.Price, out var prev);

                if (depth.Volume <= 0) book.Remove(depth.Price);
                else book[depth.Price] = depth.Volume;


                var diff = depth.Volume - prev;
                if (diff > 0)
                {
                    if (diff >= MinSize) GetLevel(depth.Price).Stacked += diff;
                }
                else if (diff < 0)
                {
                    // Size that left the book because it TRADED is a fill, not a pull.
                    var removed = -diff;
                    _traded.TryGetValue(depth.Price, out var traded);
                    var filled = Math.Min(traded, removed);
                    if (filled > 0) _traded[depth.Price] = traded - filled;

                    var pulled = removed - filled;
                    if (pulled > 0 && pulled >= MinSize) GetLevel(depth.Price).Pulled += pulled;
                }

                CheckResets();
            }

            if ((DateTime.UtcNow - _lastRedraw).TotalMilliseconds > 60)
            {
                _lastRedraw = DateTime.UtcNow;
                RedrawChart();
            }
        }

        private void OnTimer()
        {
            bool cleared;
            lock (_sync) cleared = CheckResets();
            if (cleared) RedrawChart();
        }

        private Level GetLevel(decimal price)
        {
            if (!_levels.TryGetValue(price, out var lvl)) _levels[price] = lvl = new Level();
            return lvl;
        }

        // Must be called inside the lock. Returns true if it cleared.
        private bool CheckResets()
        {
            var timeUp = ResetSeconds > 0 && (DateTime.UtcNow - _lastReset).TotalSeconds >= ResetSeconds;
            var movedAway = ResetDistance > 0 && _anchorPrice != 0 && Math.Abs(_lastPrice - _anchorPrice) >= ResetDistance;
            if (!timeUp && !movedAway) return false;

            _levels.Clear();
            _traded.Clear();
            _lastReset = DateTime.UtcNow;
            _anchorPrice = _lastPrice;
            return true;
        }

        // ── MOUSE (drag to reposition) ───────────────────────────────────────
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

        // ── RENDER ───────────────────────────────────────────────────────────
        protected override void OnRender(RenderContext context, DrawingLayouts layout)
        {
            var pcc = ChartInfo?.PriceChartContainer;
            if (pcc == null || InstrumentInfo == null) return;

            List<KeyValuePair<decimal, Level>> levels;
            decimal lastPrice;
            lock (_sync)
            {
                levels = _levels.Select(kv => new KeyValuePair<decimal, Level>(kv.Key,
                    new Level { Stacked = kv.Value.Stacked, Pulled = kv.Value.Pulled })).ToList();
                lastPrice = _lastPrice;
            }

            var clip = context.ClipBounds;
            var right = clip.Right - RightOffset - _drag.ExtraOffset;
            var left = right - PanelWidth;
            var center = left + PanelWidth / 2;

            // Faint backdrop so the panel can be grabbed even when empty
            context.FillRectangle(Color.FromArgb(18, 128, 128, 128), new Rectangle(left, clip.Top, PanelWidth, clip.Height));
            _drag.SetBounds(new Rectangle(left, clip.Top, PanelWidth, clip.Height));

            if (Mode == PullStackMode.Mirrored)
                context.DrawLine(new RenderPen(Color.FromArgb(90, 160, 160, 160), 1f), center, clip.Top, center, clip.Bottom);

            if (levels.Count == 0 || lastPrice == 0) return;

            var tick = InstrumentInfo.TickSize;
            var bucketTicks = Math.Max(1, ManualBucketTicks);
            if (AutoBucket)
            {
                var pxPerTick = Math.Abs(pcc.GetYByPrice(lastPrice, false) - pcc.GetYByPrice(lastPrice + tick, false));
                bucketTicks = pxPerTick > 0 ? Math.Max(1, (int)Math.Ceiling(MinBarPixels / (double)pxPerTick)) : 1;
            }
            var bucket = tick * bucketTicks;

            var rows = levels
                .GroupBy(kv => Math.Floor(kv.Key / bucket) * bucket)
                .Select(g => new { Price = g.Key, Stacked = g.Sum(x => x.Value.Stacked), Pulled = g.Sum(x => x.Value.Pulled) })
                .ToList();

            decimal max = Mode switch
            {
                PullStackMode.Net => rows.Max(r => Math.Abs(r.Stacked - r.Pulled)),
                PullStackMode.Segmented => rows.Max(r => r.Stacked + r.Pulled),
                _ => rows.Max(r => Math.Max(r.Stacked, r.Pulled))
            };
            if (max <= 0) return;

            var font = new RenderFont("Arial", FontSize);

            foreach (var r in rows)
            {
                var yA = pcc.GetYByPrice(r.Price + bucket, false);
                var yB = pcc.GetYByPrice(r.Price, false);
                var top = Math.Min(yA, yB);
                var h = Math.Max(1, Math.Abs(yB - yA) - 1);
                if (top + h < clip.Top || top > clip.Bottom) continue;

                var above = r.Price + bucket / 2 > lastPrice;
                var stackCol = above ? AskStackColor : BidStackColor;

                switch (Mode)
                {
                    case PullStackMode.Net:
                    {
                        var net = r.Stacked - r.Pulled;
                        var len = Scale(Math.Abs(net), max, PanelWidth);
                        context.FillRectangle(net >= 0 ? stackCol : PullColor, new Rectangle(right - len, top, len, h));
                        Label(context, font, (net >= 0 ? "+" : "") + net.ToString("0"), right - len, top, h, true);
                        break;
                    }
                    case PullStackMode.Segmented:
                    {
                        var s = Scale(r.Stacked, max, PanelWidth);
                        var p = Scale(r.Pulled, max, PanelWidth);
                        context.FillRectangle(stackCol, new Rectangle(right - s, top, s, h));
                        context.FillRectangle(PullColor, new Rectangle(right - s - p, top, p, h));
                        Label(context, font, $"{r.Stacked:0}/{r.Pulled:0}", right - s - p, top, h, true);
                        break;
                    }
                    default:
                    {
                        var half = PanelWidth / 2;
                        var s = Scale(r.Stacked, max, half);
                        var p = Scale(r.Pulled, max, half);
                        context.FillRectangle(stackCol, new Rectangle(center - s, top, s, h));
                        context.FillRectangle(PullColor, new Rectangle(center + 1, top, p, h));
                        if (r.Stacked > 0) Label(context, font, r.Stacked.ToString("0"), center - s, top, h, true);
                        if (r.Pulled > 0) Label(context, font, r.Pulled.ToString("0"), center + 1 + p, top, h, false);
                        break;
                    }
                }
            }

            // Reset countdown in the corner of the panel
            int secsLeft;
            lock (_sync) secsLeft = ResetSeconds > 0 ? Math.Max(0, ResetSeconds - (int)(DateTime.UtcNow - _lastReset).TotalSeconds) : -1;
            var info = Mode + (secsLeft >= 0 ? $"  ⟳{secsLeft}s" : "");
            context.DrawString(info, font, Color.FromArgb(150, 180, 180, 180), left + 3, clip.Top + 3);
        }

        private static int Scale(decimal v, decimal max, int width) => max <= 0 ? 0 : (int)Math.Round(v / max * width);

        private void Label(RenderContext ctx, RenderFont font, string text, int x, int top, int h, bool leftOfX)
        {
            if (!ShowNumbers) return;
            var sz = ctx.MeasureString(text, font);
            if (h < sz.Height - 3) return;
            var tx = leftOfX ? x - sz.Width - 2 : x + 2;
            ctx.DrawString(text, font, TextColor, tx, top + (h - sz.Height) / 2);
        }
    }
}

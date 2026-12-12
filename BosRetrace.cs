using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Drawing;
using System.Drawing.Drawing2D;
using ATAS.Indicators;
using OFT.Rendering.Context;
using OFT.Rendering.Tools;
using OFT.Attributes;

namespace OrderFlowSuite
{
    public enum RetraceLevel { SwingCandleLow, SwingCandleBody }
    public enum BreakConfirm { Close, Wick }

    [DisplayName("NQN - BOS Retrace (Continuation Line)")]
    [Description("Downtrend → the swing high that created the lowest low → price trades back above that high (BOS) → " +
                 "continuation line at the base of that swing-high candle → marks the retrace into it. Mirrored for shorts.")]
    public class BosRetrace : Indicator
    {
        private enum State { WaitingBreak, Broken, Retested, Failed }

        private class Setup
        {
            public bool Bull;
            public int SwingBar;        // the high (bull) / low (bear) that caused the extreme
            public decimal SwingPrice;  // its high (bull) / low (bear) — the BOS level
            public decimal Line;        // continuation line
            public int ExtremeBar;
            public decimal ExtremePrice;
            public int BreakBar = -1, EndBar = -1;
            public State State = State.WaitingBreak;
        }

        private struct Pivot { public int Bar; public decimal Price; }

        // ── SETTINGS ─────────────────────────────────────────────────────────
        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Swing strength (bars each side)", GroupName = "Structure", Order = 1)]
        [Range(1, 20)]
        public int SwingStrength { get; set; } = 2;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Require lower high before the low (trend)", GroupName = "Structure", Order = 2)]
        public bool RequireTrend { get; set; } = true;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Break confirmed on", GroupName = "Structure", Order = 3)]
        public BreakConfirm BreakOn { get; set; } = BreakConfirm.Close;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Continuation line at", GroupName = "Structure", Order = 4)]
        public RetraceLevel LineAt { get; set; } = RetraceLevel.SwingCandleLow;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Max bars to wait for retrace (0 = no limit)", GroupName = "Structure", Order = 5)]
        [Range(0, 2000)]
        public int MaxWaitBars { get; set; } = 100;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Show longs", GroupName = "Display", Order = 10)]
        public bool ShowLongs { get; set; } = true;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Show shorts", GroupName = "Display", Order = 11)]
        public bool ShowShorts { get; set; } = true;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Show failed / expired setups", GroupName = "Display", Order = 12)]
        public bool ShowFailed { get; set; } = false;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Bullish color", GroupName = "Display", Order = 13)]
        public Color BullColor { get; set; } = Color.FromArgb(230, 40, 140, 255);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Bearish color", GroupName = "Display", Order = 14)]
        public Color BearColor { get; set; } = Color.FromArgb(230, 255, 70, 70);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Marker size (px)", GroupName = "Display", Order = 15)]
        [Range(4, 30)]
        public int MarkerSize { get; set; } = 12;

        [Tab(TabName = "Alerts", TabOrder = 2)]
        [Display(Name = "Alert on retrace", GroupName = "Display", Order = 16)]
        public bool UseAlerts { get; set; } = false;

        [Tab(TabName = "Alerts", TabOrder = 2)]
        [Display(Name = "Alert sound file", GroupName = "Display", Order = 17)]
        public string AlertFile { get; set; } = "alert1";

        // ── STATE ────────────────────────────────────────────────────────────
        private readonly List<Pivot> _highs = new List<Pivot>();
        private readonly List<Pivot> _lows = new List<Pivot>();
        private readonly List<Setup> _setups = new List<Setup>();
        private Setup _pendingBull, _pendingBear;
        private int _lastClosed = -1;

        public BosRetrace() : base(true)
        {
            DenyToChangePanel = true;
            EnableCustomDrawing = true;
            SubscribeToDrawingEvents(DrawingLayouts.Final);
            DataSeries[0].IsHidden = true;
        }

        protected override void OnRecalculate()
        {
            _highs.Clear(); _lows.Clear(); _setups.Clear();
            _pendingBull = _pendingBear = null;
            _lastClosed = -1;
        }

        protected override void OnCalculate(int bar, decimal value)
        {
            while (_lastClosed < bar - 1)
            {
                _lastClosed++;
                Process(_lastClosed, live: bar == CurrentBar - 1);
            }
        }

        private void Process(int i, bool live)
        {
            // 1) Advance existing setups with this bar
            Advance(_pendingBull, i, live);
            Advance(_pendingBear, i, live);
            foreach (var s in _setups) if (s.State == State.Broken && s != _pendingBull && s != _pendingBear) Advance(s, i, live);

            // 2) Confirm a pivot at p = i - strength
            int p = i - SwingStrength;
            if (p - SwingStrength < 0) return;
            var pc = GetCandle(p);
            bool isHigh = true, isLow = true;
            for (int k = p - SwingStrength; k <= i; k++)
            {
                if (k == p) continue;
                var b = GetCandle(k);
                if (b.High >= pc.High) isHigh = false;
                if (b.Low <= pc.Low) isLow = false;
            }

            if (isLow)
            {
                // New low: is it a lower low, created by a (lower) swing high?
                if (ShowLongs && _lows.Count > 0 && _highs.Count > 0 && pc.Low < _lows[_lows.Count - 1].Price)
                {
                    var h = LastBefore(_highs, p);
                    bool trendOk = !RequireTrend || IsLowerHigh(h);
                    if (h.Bar >= 0 && trendOk) _pendingBull = NewSetup(true, h, p, pc.Low);
                }
                _lows.Add(new Pivot { Bar = p, Price = pc.Low });
            }

            if (isHigh)
            {
                if (ShowShorts && _highs.Count > 0 && _lows.Count > 0 && pc.High > _highs[_highs.Count - 1].Price)
                {
                    var l = LastBefore(_lows, p);
                    bool trendOk = !RequireTrend || IsHigherLow(l);
                    if (l.Bar >= 0 && trendOk) _pendingBear = NewSetup(false, l, p, pc.High);
                }
                _highs.Add(new Pivot { Bar = p, Price = pc.High });
            }

            // The new setup may already have broken on bars since the pivot — catch up.
            for (int k = p + 1; k <= i; k++)
            {
                if (_pendingBull != null && _pendingBull.ExtremeBar == p) Advance(_pendingBull, k, false);
                if (_pendingBear != null && _pendingBear.ExtremeBar == p) Advance(_pendingBear, k, false);
            }
        }

        private static Pivot LastBefore(List<Pivot> list, int bar)
        {
            for (int k = list.Count - 1; k >= 0; k--) if (list[k].Bar < bar) return list[k];
            return new Pivot { Bar = -1 };
        }

        private bool IsLowerHigh(Pivot h)
        {
            int idx = _highs.FindIndex(x => x.Bar == h.Bar);
            return idx > 0 && h.Price < _highs[idx - 1].Price;
        }

        private bool IsHigherLow(Pivot l)
        {
            int idx = _lows.FindIndex(x => x.Bar == l.Bar);
            return idx > 0 && l.Price > _lows[idx - 1].Price;
        }

        private Setup NewSetup(bool bull, Pivot swing, int extremeBar, decimal extremePrice)
        {
            var c = GetCandle(swing.Bar);
            decimal line = bull
                ? (LineAt == RetraceLevel.SwingCandleLow ? c.Low : Math.Min(c.Open, c.Close))
                : (LineAt == RetraceLevel.SwingCandleLow ? c.High : Math.Max(c.Open, c.Close));

            // replace an un-broken pending setup of the same side
            var old = bull ? _pendingBull : _pendingBear;
            if (old != null && old.State == State.WaitingBreak) _setups.Remove(old);

            var s = new Setup
            {
                Bull = bull, SwingBar = swing.Bar, SwingPrice = swing.Price, Line = line,
                ExtremeBar = extremeBar, ExtremePrice = extremePrice
            };
            _setups.Add(s);
            return s;
        }

        private void Advance(Setup s, int i, bool live)
        {
            if (s == null || i <= s.ExtremeBar) return;
            var c = GetCandle(i);

            if (s.State == State.WaitingBreak)
            {
                bool invalid = s.Bull ? c.Low < s.ExtremePrice : c.High > s.ExtremePrice;
                if (invalid) { s.State = State.Failed; s.EndBar = i; return; }

                decimal test = BreakOn == BreakConfirm.Close ? c.Close : (s.Bull ? c.High : c.Low);
                if (s.Bull ? test > s.SwingPrice : test < s.SwingPrice)
                {
                    s.State = State.Broken;
                    s.BreakBar = i;
                }
                return;
            }

            if (s.State == State.Broken && i > s.BreakBar)
            {
                bool failed = s.Bull ? c.Close < s.ExtremePrice : c.Close > s.ExtremePrice;
                bool expired = MaxWaitBars > 0 && i - s.BreakBar > MaxWaitBars;
                bool touched = s.Bull ? c.Low <= s.Line : c.High >= s.Line;

                if (touched)
                {
                    s.State = State.Retested;
                    s.EndBar = i;
                    if (live && UseAlerts)
                        try { AddAlert(AlertFile, $"BOS retrace {(s.Bull ? "LONG" : "SHORT")} @ {s.Line}"); } catch { }
                }
                else if (failed || expired) { s.State = State.Failed; s.EndBar = i; }
            }
        }

        // ── RENDER ───────────────────────────────────────────────────────────
        protected override void OnRender(RenderContext context, DrawingLayouts layout)
        {
            var pcc = ChartInfo?.PriceChartContainer;
            if (pcc == null) return;
            var clip = context.ClipBounds;
            int first = pcc.FirstVisibleBarNumber, last = pcc.LastVisibleBarNumber;
            var font = new RenderFont("Arial", 8);
            int bw = (int)(float)pcc.BarsWidth;

            foreach (var s in _setups)
            {
                if (s.State == State.WaitingBreak) continue;
                if (s.State == State.Failed && (!ShowFailed || s.BreakBar < 0)) continue;
                if ((s.Bull && !ShowLongs) || (!s.Bull && !ShowShorts)) continue;

                int end = s.EndBar >= 0 ? s.EndBar : CurrentBar - 1;
                if (end < first || s.SwingBar > last) continue;

                var col = s.State == State.Failed ? Gfx.Fade(s.Bull ? BullColor : BearColor, 0.35) : (s.Bull ? BullColor : BearColor);
                int xs = pcc.GetXByBar(s.SwingBar, false) + bw / 2;
                int xe = s.State == State.Broken ? clip.Right : pcc.GetXByBar(end, false) + bw / 2;
                int yLine = pcc.GetYByPrice(s.Line, false);

                // Continuation line
                context.DrawLine(new RenderPen(col, 2f), xs, yLine, xe, yLine);

                // BOS level: from the swing to the break bar
                if (s.BreakBar >= 0)
                {
                    int xb = pcc.GetXByBar(s.BreakBar, false) + bw / 2;
                    int yB = pcc.GetYByPrice(s.SwingPrice, false);
                    context.DrawLine(new RenderPen(Gfx.Fade(col, 0.7), 1f, DashStyle.Dash), xs, yB, xb, yB);
                    context.DrawString("BOS", font, col, xb + 3, yB - (s.Bull ? 14 : -2));
                }

                // Retrace marker
                if (s.State == State.Retested)
                {
                    var c = GetCandle(s.EndBar);
                    int cx = pcc.GetXByBar(s.EndBar, false) + bw / 2;
                    int cy = s.Bull ? pcc.GetYByPrice(c.Low, false) + MarkerSize : pcc.GetYByPrice(c.High, false) - MarkerSize;
                    context.FillPolygon(col, Gfx.Triangle(cx, cy, MarkerSize, pointUp: s.Bull));
                }

                context.DrawString(s.Bull ? "cont ↑" : "cont ↓", font, col, xs + 3, yLine + (s.Bull ? 2 : -14));
            }
        }
    }
}

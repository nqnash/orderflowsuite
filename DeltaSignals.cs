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
    [DisplayName("NQN - Delta Signals (Absorption / Exhaustion / Divergence)")]
    [Description("Marks absorption, exhaustion and cumulative-delta divergences on top of your delta-coloured candles. " +
                 "Diamond = absorption, ring = exhaustion, triangle + line = divergence. Bullish below the bar, bearish above.")]
    [System.ComponentModel.Category("NQN Order Flow")]
    public class DeltaSignals : Indicator
    {
        private enum Kind { Absorption, Exhaustion, Divergence }

        private struct Signal
        {
            public int Bar;
            public Kind Kind;
            public bool Bullish;
            public int FromBar;   // divergences: the earlier swing
        }

        // ── GENERAL ──────────────────────────────────────────────────────────
        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Average lookback (bars)", GroupName = "General", Order = 1)]
        [Range(5, 500)]
        public int Lookback { get; set; } = 20;

        // ── ABSORPTION ───────────────────────────────────────────────────────
        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Show absorption", GroupName = "Absorption", Order = 10)]
        public bool ShowAbsorption { get; set; } = true;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Delta ≥ average |delta| ×", GroupName = "Absorption", Order = 11)]
        [Range(0.5, 20)]
        public decimal AbsDeltaMult { get; set; } = 2.0m;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Minimum |delta| (contracts)", GroupName = "Absorption", Order = 12)]
        [Range(0, 100000)]
        public int AbsMinDelta { get; set; } = 150;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Range ≤ average range ×", GroupName = "Absorption", Order = 13)]
        [Range(0.1, 5)]
        public decimal AbsMaxRangeMult { get; set; } = 0.9m;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Close must fail to progress (0.5 = mid bar)", GroupName = "Absorption", Order = 14)]
        [Range(0.1, 0.9)]
        public decimal AbsClosePos { get; set; } = 0.6m;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Bullish absorption color", GroupName = "Absorption", Order = 15)]
        public Color AbsBullColor { get; set; } = Color.FromArgb(240, 0, 220, 255);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Bearish absorption color", GroupName = "Absorption", Order = 16)]
        public Color AbsBearColor { get; set; } = Color.FromArgb(240, 255, 0, 200);

        // ── EXHAUSTION ───────────────────────────────────────────────────────
        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Show exhaustion", GroupName = "Exhaustion", Order = 20)]
        public bool ShowExhaustion { get; set; } = true;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Prior move length (bars)", GroupName = "Exhaustion", Order = 21)]
        [Range(2, 200)]
        public int ExhTrendBars { get; set; } = 6;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Prior move size (points)", GroupName = "Exhaustion", Order = 22)]
        [Range(0, 10000)]
        public decimal ExhTrendPoints { get; set; } = 15m;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Volume ≥ average ×", GroupName = "Exhaustion", Order = 23)]
        [Range(0.5, 20)]
        public decimal ExhVolMult { get; set; } = 1.8m;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Delta (with trend) ≥ average |delta| ×", GroupName = "Exhaustion", Order = 24)]
        [Range(0, 20)]
        public decimal ExhDeltaMult { get; set; } = 1.5m;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Confirmation bars (no new extreme)", GroupName = "Exhaustion", Order = 25)]
        [Range(1, 10)]
        public int ExhConfirmBars { get; set; } = 1;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Bullish exhaustion color", GroupName = "Exhaustion", Order = 26)]
        public Color ExhBullColor { get; set; } = Color.FromArgb(240, 120, 255, 120);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Bearish exhaustion color", GroupName = "Exhaustion", Order = 27)]
        public Color ExhBearColor { get; set; } = Color.FromArgb(240, 255, 170, 0);

        // ── DIVERGENCE ───────────────────────────────────────────────────────
        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Show divergences", GroupName = "Divergence", Order = 30)]
        public bool ShowDivergence { get; set; } = true;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Swing strength (bars each side)", GroupName = "Divergence", Order = 31)]
        [Range(1, 20)]
        public int DivSwingStrength { get; set; } = 3;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Max bars between swings", GroupName = "Divergence", Order = 32)]
        [Range(5, 1000)]
        public int DivMaxBars { get; set; } = 60;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Reset cumulative delta each session", GroupName = "Divergence", Order = 33)]
        public bool DivSessionReset { get; set; } = true;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Draw divergence line", GroupName = "Divergence", Order = 34)]
        public bool DivDrawLine { get; set; } = true;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Bullish divergence color", GroupName = "Divergence", Order = 35)]
        public Color DivBullColor { get; set; } = Color.FromArgb(240, 60, 140, 255);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Bearish divergence color", GroupName = "Divergence", Order = 36)]
        public Color DivBearColor { get; set; } = Color.FromArgb(240, 255, 70, 70);

        // ── MARKERS / ALERTS ─────────────────────────────────────────────────
        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Marker size (px)", GroupName = "Markers", Order = 40)]
        [Range(4, 30)]
        public int MarkerSize { get; set; } = 10;

        [Tab(TabName = "Alerts", TabOrder = 2)]
        [Display(Name = "Alert on new signals", GroupName = "Markers", Order = 41)]
        public bool UseAlerts { get; set; } = false;

        [Tab(TabName = "Alerts", TabOrder = 2)]
        [Display(Name = "Alert sound file", GroupName = "Markers", Order = 42)]
        public string AlertFile { get; set; } = "alert1";

        // ── STATE ────────────────────────────────────────────────────────────
        private readonly List<Signal> _signals = new List<Signal>();
        private readonly List<decimal> _cumDelta = new List<decimal>();
        private int _lastClosed = -1;
        private int _lastPivotHigh = -1, _lastPivotLow = -1;

        public DeltaSignals() : base(true)
        {
            DenyToChangePanel = true;
            EnableCustomDrawing = true;
            DrawAbovePrice = true;
            SubscribeToDrawingEvents(DrawingLayouts.Final);
            DataSeries[0].IsHidden = true;
        }

        protected override void OnRecalculate()
        {
            _signals.Clear();
            _cumDelta.Clear();
            _lastClosed = -1;
            _lastPivotHigh = _lastPivotLow = -1;
        }

        protected override void OnCalculate(int bar, decimal value)
        {
            // Only work with closed bars: everything up to bar-1.
            while (_lastClosed < bar - 1)
            {
                _lastClosed++;
                ProcessClosedBar(_lastClosed, live: bar == CurrentBar - 1);
            }
        }

        private void ProcessClosedBar(int i, bool live)
        {
            var c = GetCandle(i);
            decimal prevCd = i > 0 && _cumDelta.Count > 0 ? _cumDelta[_cumDelta.Count - 1] : 0m;
            if (DivSessionReset && i > 0 && IsNewSession(i)) prevCd = 0m;
            _cumDelta.Add(prevCd + c.Delta);

            if (ShowAbsorption) CheckAbsorption(i, live);
            if (ShowExhaustion) CheckExhaustion(i - ExhConfirmBars, i, live);
            if (ShowDivergence) CheckDivergence(i - DivSwingStrength, live);
        }

        private bool Averages(int i, out decimal avgVol, out decimal avgAbsDelta, out decimal avgRange)
        {
            avgVol = avgAbsDelta = avgRange = 0m;
            int from = Math.Max(0, i - Lookback);
            int n = i - from;
            if (n < Math.Min(5, Lookback)) return false;
            for (int k = from; k < i; k++)
            {
                var b = GetCandle(k);
                avgVol += b.Volume;
                avgAbsDelta += Math.Abs(b.Delta);
                avgRange += b.High - b.Low;
            }
            avgVol /= n; avgAbsDelta /= n; avgRange /= n;
            return true;
        }

        private void CheckAbsorption(int i, bool live)
        {
            if (!Averages(i, out _, out var avgAbsDelta, out var avgRange)) return;
            var c = GetCandle(i);
            var absDelta = Math.Abs(c.Delta);
            if (absDelta < AbsMinDelta || absDelta < AbsDeltaMult * avgAbsDelta) return;

            var range = c.High - c.Low;
            if (avgRange > 0 && range > AbsMaxRangeMult * avgRange) return;

            decimal closePos = range > 0 ? (c.Close - c.Low) / range : 0.5m;

            // Heavy buying that couldn't close high → sellers absorbing (bearish), and vice versa.
            if (c.Delta > 0 && closePos <= AbsClosePos) Add(i, Kind.Absorption, false, -1, live);
            else if (c.Delta < 0 && closePos >= 1 - AbsClosePos) Add(i, Kind.Absorption, true, -1, live);
        }

        private void CheckExhaustion(int i, int lastClosed, bool live)
        {
            if (i < ExhTrendBars || !Averages(i, out var avgVol, out var avgAbsDelta, out _)) return;
            var c = GetCandle(i);
            if (c.Volume < ExhVolMult * avgVol) return;

            var start = GetCandle(i - ExhTrendBars);

            // Up-move into a buying climax that fails to extend → bearish exhaustion
            if (c.High - start.Low >= ExhTrendPoints && c.Delta > 0 && c.Delta >= ExhDeltaMult * avgAbsDelta && IsExtreme(i, true))
            {
                bool held = true;
                for (int k = i + 1; k <= lastClosed; k++) if (GetCandle(k).High > c.High) { held = false; break; }
                if (held) Add(i, Kind.Exhaustion, false, -1, live);
            }
            // Down-move into a selling climax that fails to extend → bullish exhaustion
            else if (start.High - c.Low >= ExhTrendPoints && c.Delta < 0 && -c.Delta >= ExhDeltaMult * avgAbsDelta && IsExtreme(i, false))
            {
                bool held = true;
                for (int k = i + 1; k <= lastClosed; k++) if (GetCandle(k).Low < c.Low) { held = false; break; }
                if (held) Add(i, Kind.Exhaustion, true, -1, live);
            }
        }

        private bool IsExtreme(int i, bool high)
        {
            var c = GetCandle(i);
            for (int k = i - ExhTrendBars; k < i; k++)
            {
                var b = GetCandle(k);
                if (high ? b.High > c.High : b.Low < c.Low) return false;
            }
            return true;
        }

        private void CheckDivergence(int p, bool live)
        {
            if (p - DivSwingStrength < 0) return;
            int n = DivSwingStrength;
            var pc = GetCandle(p);

            bool isHigh = true, isLow = true;
            for (int k = p - n; k <= p + n; k++)
            {
                if (k == p) continue;
                var b = GetCandle(k);
                if (b.High >= pc.High) isHigh = false;
                if (b.Low <= pc.Low) isLow = false;
            }

            if (isHigh)
            {
                if (_lastPivotHigh >= 0 && p - _lastPivotHigh <= DivMaxBars)
                {
                    var prev = GetCandle(_lastPivotHigh);
                    if (pc.High > prev.High && _cumDelta[p] < _cumDelta[_lastPivotHigh])
                        Add(p, Kind.Divergence, false, _lastPivotHigh, live);
                }
                _lastPivotHigh = p;
            }
            if (isLow)
            {
                if (_lastPivotLow >= 0 && p - _lastPivotLow <= DivMaxBars)
                {
                    var prev = GetCandle(_lastPivotLow);
                    if (pc.Low < prev.Low && _cumDelta[p] > _cumDelta[_lastPivotLow])
                        Add(p, Kind.Divergence, true, _lastPivotLow, live);
                }
                _lastPivotLow = p;
            }
        }

        private void Add(int bar, Kind kind, bool bullish, int fromBar, bool live)
        {
            _signals.Add(new Signal { Bar = bar, Kind = kind, Bullish = bullish, FromBar = fromBar });
            if (live && UseAlerts)
            {
                try { AddAlert(AlertFile, $"{(bullish ? "Bullish" : "Bearish")} {kind} @ {GetCandle(bar).Close}"); }
                catch { }
            }
        }

        // ── RENDER ───────────────────────────────────────────────────────────
        protected override void OnRender(RenderContext context, DrawingLayouts layout)
        {
            var pcc = ChartInfo?.PriceChartContainer;
            if (pcc == null || _signals.Count == 0) return;

            int first = pcc.FirstVisibleBarNumber, last = pcc.LastVisibleBarNumber;
            var stackAbove = new Dictionary<int, int>();
            var stackBelow = new Dictionary<int, int>();
            var font = new RenderFont("Arial", 7);

            foreach (var s in _signals)
            {
                if (s.Bar < first - DivMaxBars || s.Bar > last) continue;
                var c = GetCandle(s.Bar);
                int cx = pcc.GetXByBar(s.Bar, false) + (int)((float)pcc.BarsWidth / 2f);

                var stack = s.Bullish ? stackBelow : stackAbove;
                stack.TryGetValue(s.Bar, out int slot);
                stack[s.Bar] = slot + 1;

                int gap = 6 + MarkerSize / 2 + slot * (MarkerSize + 3);
                int cy = s.Bullish ? pcc.GetYByPrice(c.Low, false) + gap : pcc.GetYByPrice(c.High, false) - gap;
                int h = MarkerSize / 2;

                switch (s.Kind)
                {
                    case Kind.Absorption:
                        context.FillPolygon(s.Bullish ? AbsBullColor : AbsBearColor, Gfx.Diamond(cx, cy, MarkerSize));
                        break;

                    case Kind.Exhaustion:
                        context.DrawEllipse(new RenderPen(s.Bullish ? ExhBullColor : ExhBearColor, 2.5f),
                            new Rectangle(cx - h, cy - h, MarkerSize, MarkerSize));
                        break;

                    case Kind.Divergence:
                    {
                        var col = s.Bullish ? DivBullColor : DivBearColor;
                        context.FillPolygon(col, Gfx.Triangle(cx, cy, MarkerSize, pointUp: s.Bullish));
                        if (DivDrawLine && s.FromBar >= 0)
                        {
                            var fc = GetCandle(s.FromBar);
                            int fx = pcc.GetXByBar(s.FromBar, false) + (int)((float)pcc.BarsWidth / 2f);
                            int fy = pcc.GetYByPrice(s.Bullish ? fc.Low : fc.High, false);
                            int ty = pcc.GetYByPrice(s.Bullish ? c.Low : c.High, false);
                            context.DrawLine(new RenderPen(col, 1.5f, DashStyle.Dash), fx, fy, cx, ty);
                        }
                        var sz = context.MeasureString("D", font);
                        context.DrawString("D", font, col, cx - sz.Width / 2, s.Bullish ? cy + h + 1 : cy - h - sz.Height - 1);
                        break;
                    }
                }
            }
        }
    }
}

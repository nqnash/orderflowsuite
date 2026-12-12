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
    public enum CompositeCompare { AgainstComposite, AgainstPreviousDay }

    [DisplayName("NQN - Composite Value Finder")]
    [Description("Finds runs of consecutive sessions whose value areas overlap (≥ X% of the NEW day's value area inside the " +
                 "established value) and draws each run as a composite: box, composite VAH/VAL and POC.")]
    [System.ComponentModel.Category("NQN Profile & Levels")]
    public class CompositeValueFinder : Indicator
    {
        private class Day
        {
            public int FirstBar, LastBar;
            public readonly Dictionary<decimal, decimal> Vol = new Dictionary<decimal, decimal>();
            public decimal Vah, Val, Poc;
        }

        private class Composite
        {
            public int FirstDay, LastDay;
            public decimal Vah, Val, Poc;
        }

        // ── SETTINGS ─────────────────────────────────────────────────────────
        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Overlap required (% of new day's VA)", GroupName = "Grouping", Order = 1)]
        [Range(1, 100)]
        public int OverlapPercent { get; set; } = 50;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Compare new day against", GroupName = "Grouping", Order = 2)]
        public CompositeCompare CompareMode { get; set; } = CompositeCompare.AgainstComposite;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Minimum days in a composite", GroupName = "Grouping", Order = 3)]
        [Range(2, 50)]
        public int MinDays { get; set; } = 2;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Value area %", GroupName = "Grouping", Order = 4)]
        [Range(10, 100)]
        public int VaPercent { get; set; } = 70;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Include the developing (current) day", GroupName = "Grouping", Order = 5)]
        public bool IncludeCurrentDay { get; set; } = true;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Show daily value areas", GroupName = "Display", Order = 10)]
        public bool ShowDailyVa { get; set; } = false;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Extend latest composite to the right", GroupName = "Display", Order = 11)]
        public bool ExtendLatest { get; set; } = true;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Show labels", GroupName = "Display", Order = 12)]
        public bool ShowLabels { get; set; } = true;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Composite box", GroupName = "Colors", Order = 20)]
        public Color BoxColor { get; set; } = Color.FromArgb(40, 120, 160, 255);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Composite VAH / VAL", GroupName = "Colors", Order = 21)]
        public Color VaLineColor { get; set; } = Color.FromArgb(220, 120, 170, 255);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Composite POC", GroupName = "Colors", Order = 22)]
        public Color PocColor { get; set; } = Color.FromArgb(230, 255, 210, 0);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Daily value area", GroupName = "Colors", Order = 23)]
        public Color DailyVaColor { get; set; } = Color.FromArgb(120, 180, 180, 180);

        // ── STATE ────────────────────────────────────────────────────────────
        private readonly List<Day> _days = new List<Day>();
        private readonly List<Composite> _composites = new List<Composite>();
        private int _lastClosed = -1;

        public CompositeValueFinder() : base(true)
        {
            DenyToChangePanel = true;
            EnableCustomDrawing = true;
            SubscribeToDrawingEvents(DrawingLayouts.Final);
            DataSeries[0].IsHidden = true;
        }

        protected override void OnRecalculate()
        {
            _days.Clear();
            _composites.Clear();
            _lastClosed = -1;
        }

        protected override void OnCalculate(int bar, decimal value)
        {
            bool changed = false;
            while (_lastClosed < bar - 1)
            {
                _lastClosed++;
                AddBar(_lastClosed);
                changed = true;
            }
            if (changed && bar >= CurrentBar - 1) Rebuild();
        }

        private void AddBar(int i)
        {
            if (_days.Count == 0 || IsNewSession(i))
                _days.Add(new Day { FirstBar = i, LastBar = i });

            var d = _days[_days.Count - 1];
            d.LastBar = i;
            foreach (var pvi in GetCandle(i).GetAllPriceLevels())
            {
                if (pvi == null) continue;
                d.Vol.TryGetValue(pvi.Price, out var v);
                d.Vol[pvi.Price] = v + pvi.Volume;
            }
        }

        private void Rebuild()
        {
            foreach (var d in _days) ComputeVa(d.Vol, out d.Val, out d.Vah, out d.Poc);

            _composites.Clear();
            int lastDay = _days.Count - 1;
            if (!IncludeCurrentDay) lastDay--;
            if (lastDay < 0) return;

            int start = 0;
            var merged = new Dictionary<decimal, decimal>(_days[0].Vol);
            decimal refVal = _days[0].Val, refVah = _days[0].Vah;

            for (int k = 1; k <= lastDay + 1; k++)
            {
                bool joins = false;
                if (k <= lastDay)
                {
                    var d = _days[k];
                    decimal height = d.Vah - d.Val;
                    decimal overlap = Math.Min(d.Vah, refVah) - Math.Max(d.Val, refVal);
                    joins = height > 0 ? overlap / height * 100m >= OverlapPercent : (d.Vah <= refVah && d.Val >= refVal);
                }

                if (joins)
                {
                    foreach (var kv in _days[k].Vol)
                    {
                        merged.TryGetValue(kv.Key, out var v);
                        merged[kv.Key] = v + kv.Value;
                    }
                    if (CompareMode == CompositeCompare.AgainstComposite)
                        ComputeVa(merged, out refVal, out refVah, out _);
                    else { refVal = _days[k].Val; refVah = _days[k].Vah; }
                    continue;
                }

                // Close the run [start, k-1]
                if (k - start >= MinDays)
                {
                    ComputeVa(merged, out var cVal, out var cVah, out var cPoc);
                    _composites.Add(new Composite { FirstDay = start, LastDay = k - 1, Val = cVal, Vah = cVah, Poc = cPoc });
                }

                if (k <= lastDay)
                {
                    start = k;
                    merged = new Dictionary<decimal, decimal>(_days[k].Vol);
                    refVal = _days[k].Val;
                    refVah = _days[k].Vah;
                }
            }
        }

        private void ComputeVa(Dictionary<decimal, decimal> vol, out decimal val, out decimal vah, out decimal poc)
        {
            val = vah = poc = 0m;
            if (vol.Count == 0) return;

            var prices = new List<decimal>(vol.Keys);
            prices.Sort();
            decimal total = 0, best = -1;
            int pocIdx = 0;
            for (int i = 0; i < prices.Count; i++)
            {
                var v = vol[prices[i]];
                total += v;
                if (v > best) { best = v; pocIdx = i; }
            }

            decimal target = total * VaPercent / 100m, covered = best;
            int lo = pocIdx, hi = pocIdx;
            while (covered < target && (lo > 0 || hi < prices.Count - 1))
            {
                decimal up = hi < prices.Count - 1 ? vol[prices[hi + 1]] : -1;
                decimal dn = lo > 0 ? vol[prices[lo - 1]] : -1;
                if (up >= dn) { hi++; covered += up; }
                else { lo--; covered += dn; }
            }
            val = prices[lo];
            vah = prices[hi];
            poc = prices[pocIdx];
        }

        // ── RENDER ───────────────────────────────────────────────────────────
        protected override void OnRender(RenderContext context, DrawingLayouts layout)
        {
            var pcc = ChartInfo?.PriceChartContainer;
            if (pcc == null || _days.Count == 0) return;
            var clip = context.ClipBounds;
            var font = new RenderFont("Arial", 8);
            decimal tick = InstrumentInfo.TickSize;

            if (ShowDailyVa)
            {
                var pen = new RenderPen(DailyVaColor, 1f, DashStyle.Dot);
                foreach (var d in _days)
                {
                    int x1 = pcc.GetXByBar(d.FirstBar, true), x2 = pcc.GetXByBar(d.LastBar, false) + (int)(float)pcc.BarsWidth;
                    if (x2 < clip.Left || x1 > clip.Right) continue;
                    int yH = pcc.GetYByPrice(d.Vah + tick, false), yL = pcc.GetYByPrice(d.Val, false);
                    context.DrawRectangle(pen, new Rectangle(x1, yH, Math.Max(1, x2 - x1), Math.Max(1, yL - yH)));
                }
            }

            for (int ci = 0; ci < _composites.Count; ci++)
            {
                var c = _composites[ci];
                var fd = _days[c.FirstDay];
                var ld = _days[c.LastDay];
                bool isLatest = ci == _composites.Count - 1 && c.LastDay >= _days.Count - 2;

                int x1 = pcc.GetXByBar(fd.FirstBar, true);
                int x2 = pcc.GetXByBar(ld.LastBar, false) + (int)(float)pcc.BarsWidth;
                if (isLatest && ExtendLatest) x2 = clip.Right;
                if (x2 < clip.Left || x1 > clip.Right) continue;

                int yH = pcc.GetYByPrice(c.Vah + tick, false);
                int yL = pcc.GetYByPrice(c.Val, false);
                int yP = pcc.GetYByPrice(c.Poc, false);

                context.FillRectangle(BoxColor, new Rectangle(x1, yH, Math.Max(1, x2 - x1), Math.Max(1, yL - yH)));
                var vaPen = new RenderPen(VaLineColor, 1.5f);
                context.DrawLine(vaPen, x1, yH, x2, yH);
                context.DrawLine(vaPen, x1, yL, x2, yL);
                context.DrawLine(new RenderPen(PocColor, 2f), x1, yP, x2, yP);

                if (ShowLabels)
                {
                    int days = c.LastDay - c.FirstDay + 1;
                    context.DrawString($"Composite {days}d  VAH {c.Vah}", font, VaLineColor, x1 + 3, yH - 13);
                    context.DrawString($"VAL {c.Val}", font, VaLineColor, x1 + 3, yL + 2);
                    context.DrawString($"cPOC {c.Poc}", font, PocColor, x1 + 3, yP - 13);
                }
            }
        }
    }
}

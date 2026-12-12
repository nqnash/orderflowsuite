using System;
using System.Collections.Generic;
using System.Linq;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Drawing;
using System.Drawing.Drawing2D;
using ATAS.Indicators;
using OFT.Rendering.Context;
using OFT.Rendering.Control;
using OFT.Rendering.Tools;
using OFT.Attributes;

namespace OrderFlowSuite
{
    public enum ProfileMode { Volume, Delta, BidAsk }
    public enum BidAskLayout { Stacked, Mirrored }
    public enum AnchorMarkerStyle { Triangle, Circle, Diamond }
    public enum AnchorMethod { [Display(Name = "Swing Bars")] SwingBars, [Display(Name = "Rotation (points)")] RotationTicks,
        [Display(Name = "Set time (NY)")] SetTime, [Display(Name = "Rolling time window")] RollingTime, [Display(Name = "Rolling days")] RollingDays }
    public enum WidthScaleMode { [Display(Name = "Average of last 3 swings (locked per leg)")] SwingAverage, [Display(Name = "Fixed contracts")] Fixed, [Display(Name = "Own biggest row (auto)")] Auto }
    public enum SecondProfileMode { None, Volume, Delta, [Display(Name = "Bid x Ask")] BidAsk }
    public enum ProfileBarStyle { Filled, Outline }

    [DisplayName("NQN Auto Profile")]
    [Description("Volume / Delta / Bid x Ask profile auto-anchored to the latest swing (leg to leg). " +
                 "To move the anchor: hold the drag key (default Option) and drag the marker, or Shift+click anywhere — a guide line follows the mouse " +
                 "and snaps to swings; release to drop it. Purple = auto, orange = manual. " +
                 "Shift+click moves every NQN Auto Profile on the chart together; Shift+double-click returns them all to auto. Double-click a marker to return just that one to auto. " +
                 "Hold the drag key and drag the histogram to move it.")]
    [System.ComponentModel.Category("NQN Profile & Levels")]
    public class SwingDeltaProfilePro : Indicator
    {
        // ── COMMON ────────────────────────────────────────────────────────────
        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Calculation Mode", GroupName = "Common", Order = 1)]
        public ProfileMode Mode { get; set; } = ProfileMode.Delta;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Bucket size (ticks per row)", GroupName = "Common", Order = 2)]
        [Range(1, 1000)]
        public int TicksPerRow { get; set; } = 1;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Auto-group rows by zoom", GroupName = "Common", Order = 4,
            Description = "Merge more price levels into each row as you zoom out, so rows never get thinner than the min height below.")]
        public bool AutoGroup { get; set; } = false;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Min row height in auto mode (px)", GroupName = "Common", Order = 5)]
        [Range(1, 100)]
        public int MinRowPixels { get; set; } = 7;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Bid x Ask layout", GroupName = "Common", Order = 6,
            Description = "Bid x Ask mode only. Stacked: one bar per row, bid part then ask part. Mirrored: bids grow left of a centre line, asks grow right.")]
        public BidAskLayout BidAskStyle { get; set; } = BidAskLayout.Stacked;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Value Area %", GroupName = "Common", Order = 3)]
        [Range(1, 100)]
        public int VaPercent { get; set; } = 70;

        // ── VISUALIZATION ─────────────────────────────────────────────────────
        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Profile Width (px)", GroupName = "Visualization", Order = 10)]
        [Range(20, 600)]
        public int ProfileWidthPx { get; set; } = 120;

        // Off = the biggest row always fills the width (old behaviour). On = width is a fixed contracts scale.
        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Fixed width scale", GroupName = "Visualization", Order = 10,
            Description = "On: a row with 'Contracts at full width' contracts is always exactly Profile Width px wide, so every profile uses the same scale. Bigger rows stop at the panel edge with a marker. Each instance has its own value (set volume higher than delta). Off = auto-fit each leg to its own biggest row.")]
        [Browsable(false)]   // replaced by "Width scale" (2026-12-12); kept so templates load
        public bool FixedScale { get; set; } = false;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Width scale", GroupName = "Visualization", Order = 10,
            Description = "Average of last 3 swings: full width = the average biggest row of the three swing legs before the current one, worked out once when a leg starts and locked until the next swing, so bars never rescale while you watch. Fixed = 'Contracts at full width'. Auto = each profile fits its own biggest row. Bigger rows stop at the edge with a marker.")]
        public WidthScaleMode WidthScale { get; set; } = WidthScaleMode.SwingAverage;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Contracts at full width (Fixed)", GroupName = "Visualization", Order = 10)]
        [Range(1, 1000000)]
        public int FixedScaleContracts { get; set; } = 100;

        // Dragging the histogram writes here, so the position is saved with the chart/template.
        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Offset From Right Edge (px)", GroupName = "Visualization", Order = 9)]
        [Range(0, 3000)]
        public int OffsetPx { get; set; } = 0;

        // Hold this key to drag the histogram or its anchor marker (double-click with it held to reset).
        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Drag Key (hold to move)", GroupName = "Visualization", Order = 9)]
        public DragKey DragKey { get; set; } = DragKey.Alt;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Flip Histogram", GroupName = "Visualization", Order = 11)]
        public bool FlipHistogram { get; set; } = false;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Show Labels", GroupName = "Visualization", Order = 12)]
        public bool ShowLabels { get; set; } = true;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Label Size", GroupName = "Visualization", Order = 13)]
        [Range(6f, 16f)]
        public float LabelSize { get; set; } = 8f;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Show Value Labels", GroupName = "Visualization", Order = 14)]
        public bool ShowPriceLabels { get; set; } = true;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Value Label Size", GroupName = "Visualization", Order = 16)]
        [Range(6f, 20f)]
        public float PriceLabelSize { get; set; } = 8f;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Value Label Color", GroupName = "Visualization", Order = 17)]
        public Color PriceLabelColor { get; set; } = Color.FromArgb(220, 255, 255, 255);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Bar Style", GroupName = "Visualization", Order = 18)]
        public ProfileBarStyle BarStyle { get; set; } = ProfileBarStyle.Filled;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Outline Width (px)", GroupName = "Visualization", Order = 19)]
        [Range(1, 5)]
        public int OutlineWidth { get; set; } = 1;

        // Bars are always drawn; only the number is hidden on rows smaller than this % of the largest row.
        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Hide Value Labels Below % Of Max (0 = off)", GroupName = "Visualization", Order = 20)]
        [Range(0, 100)]
        public int HideLabelsBelowPct { get; set; } = 0;

        // Works alongside the % filter: a label shows only if it passes every active filter.
        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Hide Value Labels Below (abs value, 0 = off)", GroupName = "Visualization", Order = 21,
            Description = "Hide the number on rows whose |value| is below this. Stops small, similar values at the start of a leg from all being labelled.")]
        [Range(0, 1000000)]
        public int LabelMinValue { get; set; } = 0;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Label Only N Biggest Rows (0 = all)", GroupName = "Visualization", Order = 22,
            Description = "Only the N rows with the largest |value| get a number. Applied together with the % and minimum filters.")]
        [Range(0, 500)]
        public int LabelMaxCount { get; set; } = 0;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Overflow Marker Color", GroupName = "Visualization", Order = 10,
            Description = "Fixed width scale only: rows bigger than 'Contracts at full width' stop at the panel edge and get this marker.")]
        public Color OverflowMarkerColor { get; set; } = Color.FromArgb(230, 255, 215, 0);

        // ── COLORS ────────────────────────────────────────────────────────────
        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Volume / Positive Delta Color", GroupName = "Colors", Order = 20)]
        public Color PosColor { get; set; } = Color.FromArgb(140, 0, 200, 90);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Negative Delta Color", GroupName = "Colors", Order = 21)]
        public Color NegColor { get; set; } = Color.FromArgb(140, 210, 50, 0);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Bid Color (Bid x Ask mode)", GroupName = "Colors", Order = 21)]
        public Color BidColor { get; set; } = Color.FromArgb(160, 220, 50, 50);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Ask Color (Bid x Ask mode)", GroupName = "Colors", Order = 21)]
        public Color AskColor { get; set; } = Color.FromArgb(160, 0, 170, 90);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Show POC", GroupName = "Colors", Order = 22)]
        public bool ShowPoc { get; set; } = true;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "POC Color", GroupName = "Colors", Order = 23)]
        public Color PocColor { get; set; } = Color.FromArgb(220, 255, 210, 0);

        // ── LEVELS ────────────────────────────────────────────────────────────
        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Show Value Area", GroupName = "Levels", Order = 30)]
        public bool ShowValueArea { get; set; } = true;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "VAH Color", GroupName = "Levels", Order = 31)]
        public Color VahColor { get; set; } = Color.FromArgb(220, 0, 180, 255);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "VAL Color", GroupName = "Levels", Order = 32)]
        public Color ValColor { get; set; } = Color.FromArgb(220, 255, 100, 0);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Value Area Bar Color", GroupName = "Levels", Order = 33)]
        public Color VaBarColor { get; set; } = Color.FromArgb(140, 80, 160, 255);

        // ── IMBALANCES ────────────────────────────────────────────────────────
        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Show Imbalances", GroupName = "Imbalances", Order = 35)]
        public bool ShowImbalances { get; set; } = true;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Imbalance Ratio (x)", GroupName = "Imbalances", Order = 36)]
        [Range(1.1, 20)]
        public decimal ImbalanceRatio { get; set; } = 3m;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Min Volume For Imbalance", GroupName = "Imbalances", Order = 37)]
        [Range(0, 100000)]
        public int ImbalanceMinVolume { get; set; } = 10;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Stacked Imbalance Count", GroupName = "Imbalances", Order = 38)]
        [Range(2, 20)]
        public int StackedCount { get; set; } = 3;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Extend Stacked Zones Across Leg", GroupName = "Imbalances", Order = 39)]
        public bool ExtendStackedZones { get; set; } = true;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Buy Imbalance Color", GroupName = "Imbalances", Order = 40)]
        public Color BuyImbColor { get; set; } = Color.FromArgb(230, 40, 140, 255);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Sell Imbalance Color", GroupName = "Imbalances", Order = 41)]
        public Color SellImbColor { get; set; } = Color.FromArgb(230, 255, 60, 60);

        // ── ANCHOR ────────────────────────────────────────────────────────────
        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Anchor Method", GroupName = "Anchor", Order = 48)]
        public AnchorMethod AnchorBy { get; set; } = AnchorMethod.SwingBars;

        // Rotation: a leg only ends once price reverses this many points off its extreme (zigzag), so highs and lows alternate.
        // Old tick-based setting kept hidden so saved templates/workspaces still load; it seeds the points value until one is set.
        [Browsable(false)]
        public int RotationTicks { get; set; } = 20;

        private decimal _rotationPoints = -1m;   // -1 = never set, fall back to RotationTicks converted to points

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Rotation Size (points)", GroupName = "Anchor", Order = 49)]
        [Range(0.01, 100000)]
        public decimal RotationPoints
        {
            get => _rotationPoints > 0 ? _rotationPoints : RotationTicks * (InstrumentInfo?.TickSize > 0 ? InstrumentInfo.TickSize : 0.25m);
            set => _rotationPoints = value > 0 ? value : -1m;
        }

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Swing Strength", GroupName = "Anchor", Order = 50)]
        [Range(1, 50)]
        public int SwingStrength { get; set; } = 3;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Set time (NY, HH:mm)", GroupName = "Anchor", Order = 53, Description = "Anchor method 'Set time': the profile starts at the latest bar at or after this New York time.")]
        public string AnchorTime { get; set; } = "09:30";

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Rolling window (minutes)", GroupName = "Anchor", Order = 54, Description = "Anchor method 'Rolling time window': the profile covers the last N minutes.")]
        [Range(1, 100000)]
        public int RollingMinutes { get; set; } = 60;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Rolling days", GroupName = "Anchor", Order = 55, Description = "Anchor method 'Rolling days': the profile covers the last N sessions (18:00 NY roll), today included.")]
        [Range(1, 400)]
        public int RollingDaysCount { get; set; } = 5;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Second profile", GroupName = "Common", Order = 2, Description = "Draws a second profile off the same anchor in its own lane, left of the main one (e.g. Delta main + Volume second). Saves an indicator slot.")]
        public SecondProfileMode SecondProfile { get; set; } = SecondProfileMode.None;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Second profile width (px)", GroupName = "Visualization", Order = 11)]
        [Range(20, 600)]
        public int SecondWidthPx { get; set; } = 120;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Gap between lanes (px)", GroupName = "Visualization", Order = 12)]
        [Range(0, 200)]
        public int LaneGapPx { get; set; } = 14;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Lookback (bars, 0 = all)", GroupName = "Anchor", Order = 51)]
        [Range(0, 5000)]
        public int LookbackBars { get; set; } = 200;

        [Tab(TabName = "Data", TabOrder = 0)]
        [Display(Name = "Snap Guide Line To Swings Within (bars)", GroupName = "Anchor", Order = 52)]
        [Range(0, 20)]
        public int SnapBars { get; set; } = 2;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Show Anchor Line", GroupName = "Anchor", Order = 54)]
        public bool ShowAnchorLine { get; set; } = false;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Anchor Line Color", GroupName = "Anchor", Order = 55)]
        public Color AnchorLineColor { get; set; } = Color.FromArgb(140, 180, 180, 180);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Guide Line Color", GroupName = "Anchor", Order = 56)]
        public Color GuideLineColor { get; set; } = Color.FromArgb(200, 255, 255, 120);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Marker Style", GroupName = "Anchor", Order = 57)]
        public AnchorMarkerStyle MarkerShape { get; set; } = AnchorMarkerStyle.Triangle;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Marker Size (px)", GroupName = "Anchor", Order = 58)]
        [Range(4, 24)]
        public int MarkerSize { get; set; } = 11;

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Auto Marker Color", GroupName = "Anchor", Order = 59)]
        public Color AutoMarkerColor { get; set; } = Color.FromArgb(230, 170, 70, 255);

        [Tab(TabName = "Visualization", TabOrder = 1)]
        [Display(Name = "Manual Marker Color", GroupName = "Anchor", Order = 60)]
        public Color ManualMarkerColor { get; set; } = Color.FromArgb(230, 255, 140, 0);

        // ── PRIVATE STATE ─────────────────────────────────────────────────────
        private class Row { public decimal Ask, Bid; }

        private int _anchorBar = -1;
        private int _manualAnchor = -1;
        private bool _anchorIsHigh;         // set by rotation mode, which knows which side it anchored to

        private readonly Dictionary<decimal, Row> _rows = new Dictionary<decimal, Row>();
        private readonly HashSet<decimal> _buyImb = new HashSet<decimal>();
        private readonly HashSet<decimal> _sellImb = new HashSet<decimal>();
        private readonly List<(decimal lo, decimal hi, bool buy)> _stackedZones = new List<(decimal, decimal, bool)>();
        private decimal _profileHigh, _profileLow, _maxValue, _pocPrice, _vahPrice, _valPrice;
        private decimal _maxSide;           // largest single bid or ask in a row (Bid x Ask mirrored scaling)
        private int _zoomFactor = 1;        // auto-group multiplier on TicksPerRow, set from the render pass
        private readonly object _sync = new object();

        private decimal RowSize => InstrumentInfo.TickSize * Math.Max(1, TicksPerRow) * Math.Max(1, AutoGroup ? _zoomFactor : 1);

        private bool _isDraggingProfile;
        private int _dragStartX, _dragStartOffsetPx;

        private bool _placing;              // guide-line placement mode
        private int _placeBar = -1;
        private bool _placeAtHigh = true;

        private int _hitXLeft, _hitXRight, _hitYTop, _hitYBottom;
        private int _markerCX = int.MinValue, _markerCY = int.MinValue;

        private DateTime _lastClickTime = DateTime.MinValue;
        private int _lastClickX, _lastClickY;

        // Every live instance, so several profiles on one chart can share Shift+click
        // placement and keep their markers from sitting on top of each other.
        private static readonly List<WeakReference<SwingDeltaProfilePro>> Instances = new List<WeakReference<SwingDeltaProfilePro>>();
        private bool _markerAtHigh;
        private bool _groupLeader;          // this instance is driving a Shift+click placement for its peers
        private bool _groupFollower;        // a peer is driving this instance's placement — ignore our own mouse moves
        private List<SwingDeltaProfilePro> _activeGroup;   // every member (leader included) of the running Shift+click placement
        private readonly List<SwingDeltaProfilePro> _group = new List<SwingDeltaProfilePro>();

        public SwingDeltaProfilePro() : base(true)
        {
            DenyToChangePanel = true;
            EnableCustomDrawing = true;
            SubscribeToDrawingEvents(DrawingLayouts.Final);
            DataSeries[0].IsHidden = true;
            lock (Instances) Instances.Add(new WeakReference<SwingDeltaProfilePro>(this));
        }

        protected override void OnDispose()
        {
            lock (Instances) Instances.RemoveAll(w => !w.TryGetTarget(out var t) || t == this);
            base.OnDispose();
        }

        private bool SameChart(SwingDeltaProfilePro o)
        {
            if (o == this || o.ChartInfo == null || ChartInfo == null) return false;
            if (ReferenceEquals(o.ChartInfo, ChartInfo)) return true;
            if (o.ChartInfo.PriceChartContainer != null && ReferenceEquals(o.ChartInfo.PriceChartContainer, ChartInfo.PriceChartContainer)) return true;
            if (o.ChartInfo.ChartContainer != null && ReferenceEquals(o.ChartInfo.ChartContainer, ChartInfo.ChartContainer)) return true;

            // ATAS can hand each indicator its own chart wrapper, so fall back to comparing the bars:
            // same instrument, same bar count, same first/last bar times = same chart (a 4-tick and an
            // 8-tick Renko on the same instrument never line up on all three).
            try
            {
                int n = CurrentBar;
                if (n <= 0 || o.CurrentBar != n) return false;
                if (InstrumentInfo?.Instrument != o.InstrumentInfo?.Instrument) return false;
                return GetCandle(0).Time == o.GetCandle(0).Time && GetCandle(n - 1).Time == o.GetCandle(n - 1).Time;
            }
            catch { return false; }
        }

        /// <summary>Other Swing Delta Profiles on this chart, in the order they were added.</summary>
        private List<SwingDeltaProfilePro> Peers(bool includeSelf = false)
        {
            var list = new List<SwingDeltaProfilePro>();
            lock (Instances)
            {
                Instances.RemoveAll(w => !w.TryGetTarget(out _));
                foreach (var w in Instances)
                    if (w.TryGetTarget(out var t) && (t == this ? includeSelf : SameChart(t)))
                        list.Add(t);
            }
            return list;
        }

        /// <summary>How many earlier profiles on this chart have their marker on the same bar and side.</summary>
        private int MarkerStackIndex()
        {
            int idx = 0;
            foreach (var p in Peers(includeSelf: true))
            {
                if (p == this) break;
                if (p._anchorBar == _anchorBar && p._markerAtHigh == _markerAtHigh) idx++;
            }
            return idx;
        }

        private int MarkerStep => MarkerSize + 12;

        private bool HasOverlappingPeer()
        {
            foreach (var p in Peers())
                if (p._anchorBar == _anchorBar && p._markerAtHigh == _markerAtHigh) return true;
            return false;
        }

        private void ResetToAuto()
        {
            _placing = false;
            _manualAnchor = -1;
            FindAnchor(); BuildProfile(); RedrawChart();
        }

        private void FinishPlacement()
        {
            _placing = false;
            _groupFollower = false;
            // Always pin it, even when the guide sits on the bar the auto anchor already uses —
            // otherwise the click "does nothing" and the marker stays purple.
            if (_placeBar >= 0) _manualAnchor = _placeBar;
            FindAnchor(); BuildProfile();
        }

        /// <summary>Pins the anchor at the current guide position without ending the placement drag.</summary>
        private void ApplyPlacementNow()
        {
            if (_placeBar < 0) return;
            _manualAnchor = _placeBar;
            FindAnchor(); BuildProfile();
        }

        /// <summary>Ends a Shift+click group placement on every member, whoever receives the mouse-up.</summary>
        private void FinishGroup()
        {
            var group = _activeGroup;
            if (group == null) { if (_placing) FinishPlacement(); return; }
            foreach (var p in group)
            {
                if (p._placing) p.FinishPlacement();
                p._activeGroup = null;
                p._groupLeader = false;
                p._groupFollower = false;
            }
            _group.Clear();
        }

        protected override void OnRecalculate()
        {
            _anchorBar = -1;
            _manualAnchor = -1;
            ClearProfile();
            _isDraggingProfile = false;
            _placing = false;
            _groupLeader = _groupFollower = false;
            _activeGroup = null;
            _group.Clear();
        }

        private void ClearProfile()
        {
            _rows.Clear();
            _buyImb.Clear();
            _sellImb.Clear();
            _stackedZones.Clear();
            _maxValue = _maxSide = _pocPrice = _vahPrice = _valPrice = 0m;
        }

        // ── CALCULATION ───────────────────────────────────────────────────────
        protected override void OnCalculate(int bar, decimal value)
        {
            if (bar != CurrentBar - 1) return;
            FindAnchor();
            BuildProfile();
        }

        private bool IsSwingHigh(int i)
        {
            if (i - SwingStrength < 0 || i + SwingStrength > CurrentBar - 1) return false;
            var h = GetCandle(i).High;
            for (int j = i - SwingStrength; j <= i + SwingStrength; j++)
                if (j != i && GetCandle(j).High > h) return false;
            return true;
        }

        private bool IsSwingLow(int i)
        {
            if (i - SwingStrength < 0 || i + SwingStrength > CurrentBar - 1) return false;
            var l = GetCandle(i).Low;
            for (int j = i - SwingStrength; j <= i + SwingStrength; j++)
                if (j != i && GetCandle(j).Low < l) return false;
            return true;
        }

        private void FindAnchor()
        {
            if (_manualAnchor >= 0) { _anchorBar = Math.Min(_manualAnchor, CurrentBar - 1); return; }

            int last = CurrentBar - 1;
            if (AnchorBy == AnchorMethod.RotationTicks) { FindRotationAnchor(last); return; }
            if (AnchorBy == AnchorMethod.SetTime || AnchorBy == AnchorMethod.RollingTime || AnchorBy == AnchorMethod.RollingDays) { FindTimeAnchor(last); return; }

            int limit = LookbackBars > 0 ? Math.Max(SwingStrength, last - LookbackBars) : SwingStrength;

            _anchorBar = -1;
            for (int i = last - SwingStrength; i >= limit; i--)
                if (IsSwingHigh(i) || IsSwingLow(i)) { _anchorBar = i; break; }
        }

        private static readonly TimeZoneInfo NyTz = FindNy();
        private static TimeZoneInfo FindNy() { try { return TimeZoneInfo.FindSystemTimeZoneById("America/New_York"); } catch { return TimeZoneInfo.Utc; } }
        private DateTime BarNy(int i) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(GetCandle(i).Time, DateTimeKind.Utc), NyTz);

        /// <summary>Set time / rolling window / rolling days: the first bar at or after the start time.</summary>
        private void FindTimeAnchor(int last)
        {
            _anchorBar = -1;
            if (last < 0) return;
            var tLast = BarNy(last);
            DateTime start;
            if (AnchorBy == AnchorMethod.RollingTime) start = tLast.AddMinutes(-Math.Max(1, RollingMinutes));
            else if (AnchorBy == AnchorMethod.SetTime)
            {
                if (!TimeSpan.TryParse(AnchorTime ?? "", System.Globalization.CultureInfo.InvariantCulture, out var tod) || tod < TimeSpan.Zero || tod >= TimeSpan.FromDays(1)) tod = new TimeSpan(9, 30, 0);
                start = tLast.Date + tod;
                if (start > tLast) start = start.AddDays(-1);
            }
            else
            {
                // Trading day = NY date of (time + 6 h), so it rolls at 18:00.
                var days = 0; var cur = DateTime.MinValue; int first = last;
                for (int i = last; i >= 0; i--)
                {
                    var d = BarNy(i).AddHours(6).Date;
                    if (d != cur) { cur = d; days++; if (days > Math.Max(1, RollingDaysCount)) break; }
                    first = i;
                }
                _anchorBar = first;
                return;
            }
            int a = last;
            for (int i = last; i >= 0; i--) { if (BarNy(i) < start) break; a = i; }
            _anchorBar = a;
        }

        /// <summary>Zigzag: anchors to the last confirmed high/low, i.e. the last extreme price reversed RotationPoints from.</summary>
        private void FindRotationAnchor(int last)
        {
            _anchorBar = -1;
            int start = LookbackBars > 0 ? Math.Max(0, last - LookbackBars) : 0;
            if (start > last) return;

            decimal r = Math.Max(InstrumentInfo.TickSize, RotationPoints);
            var c0 = GetCandle(start);
            decimal hi = c0.High, lo = c0.Low, ext = 0m;
            int hiBar = start, loBar = start, extBar = start, dir = 0;

            for (int i = start + 1; i <= last; i++)
            {
                var c = GetCandle(i);
                if (dir == 0)
                {
                    if (c.High > hi) { hi = c.High; hiBar = i; }
                    if (c.Low < lo) { lo = c.Low; loBar = i; }
                    if (hi - lo < r) continue;
                    // First leg: whichever extreme came first is the confirmed pivot.
                    if (loBar <= hiBar) { _anchorBar = loBar; _anchorIsHigh = false; dir = 1; ext = hi; extBar = hiBar; }
                    else { _anchorBar = hiBar; _anchorIsHigh = true; dir = -1; ext = lo; extBar = loBar; }
                }
                else if (dir > 0)
                {
                    if (c.High > ext) { ext = c.High; extBar = i; }
                    else if (ext - c.Low >= r) { _anchorBar = extBar; _anchorIsHigh = true; dir = -1; ext = c.Low; extBar = i; }
                }
                else
                {
                    if (c.Low < ext) { ext = c.Low; extBar = i; }
                    else if (c.High - ext >= r) { _anchorBar = extBar; _anchorIsHigh = false; dir = 1; ext = c.High; extBar = i; }
                }
            }
        }

        private void BuildProfile()
        {
            lock (_sync) BuildProfileCore();
        }

        private void BuildProfileCore()
        {
            ClearProfile();
            _profileHigh = decimal.MinValue;
            _profileLow = decimal.MaxValue;
            if (_anchorBar < 0) return;

            bool isDelta = Mode == ProfileMode.Delta;
            decimal rowSize = RowSize;

            for (int bar = _anchorBar; bar <= CurrentBar - 1; bar++)
            {
                var candle = GetCandle(bar);
                if (candle.High > _profileHigh) _profileHigh = candle.High;
                if (candle.Low < _profileLow) _profileLow = candle.Low;

                foreach (var pvi in candle.GetAllPriceLevels())
                {
                    if (pvi == null) continue;
                    decimal key = Math.Floor(pvi.Price / rowSize) * rowSize;
                    if (!_rows.TryGetValue(key, out var r)) _rows[key] = r = new Row();
                    r.Ask += pvi.Ask;
                    r.Bid += pvi.Bid;
                }
            }

            foreach (var kv in _rows)
            {
                decimal mag = RowMag(kv.Value, isDelta);
                if (mag > _maxValue) { _maxValue = mag; _pocPrice = kv.Key; }
                decimal side = Math.Max(kv.Value.Ask, kv.Value.Bid);
                if (side > _maxSide) _maxSide = side;
            }

            CalculateValueArea(isDelta, rowSize);
            if (ShowImbalances) CalculateImbalances(rowSize);
            UpdateLegScale(rowSize);
        }

        // ── LEG SCALE (average of the last 3 swings, locked per leg) ─────────
        private int _legKeyBar = -2; private decimal _legKeyRow;
        private decimal _legVol, _legDelta, _legSide;

        private void UpdateLegScale(decimal rowSize)
        {
            if (WidthScale != WidthScaleMode.SwingAverage) return;
            int last = CurrentBar - 1;
            // Alternating swing pivots back from the current bar: [0] = start of the current leg.
            var piv = new List<int>();
            int lastType = 0, floor = Math.Max(SwingStrength, last - 3000);
            for (int i = last - SwingStrength; i >= floor && piv.Count < 4; i--)
            {
                bool hi = IsSwingHigh(i), lo = IsSwingLow(i);
                if (!hi && !lo) continue;
                int type = hi && lo ? 0 : hi ? 1 : -1;
                if (type != 0 && type == lastType) continue;   // same side twice: keep the later one
                piv.Add(i); lastType = type;
            }
            int legStart = piv.Count > 0 ? piv[0] : -1;
            if (legStart == _legKeyBar && rowSize == _legKeyRow) return;   // same leg: keep the locked scale
            _legKeyBar = legStart; _legKeyRow = rowSize;
            var v = new List<decimal>(); var d = new List<decimal>(); var sd = new List<decimal>();
            for (int k = 0; k + 1 < piv.Count; k++)
            {
                var rows = new Dictionary<decimal, Row>();
                for (int b = piv[k + 1]; b < piv[k]; b++)
                    foreach (var pvi in GetCandle(b).GetAllPriceLevels())
                    {
                        if (pvi == null) continue;
                        decimal key = Math.Floor(pvi.Price / rowSize) * rowSize;
                        if (!rows.TryGetValue(key, out var r)) rows[key] = r = new Row();
                        r.Ask += pvi.Ask; r.Bid += pvi.Bid;
                    }
                if (rows.Count == 0) continue;
                v.Add(rows.Values.Max(r => r.Ask + r.Bid));
                d.Add(rows.Values.Max(r => Math.Abs(r.Ask - r.Bid)));
                sd.Add(rows.Values.Max(r => Math.Max(r.Ask, r.Bid)));
            }
            _legVol = v.Count > 0 ? v.Average() : 0m;
            _legDelta = d.Count > 0 ? d.Average() : 0m;
            _legSide = sd.Count > 0 ? sd.Average() : 0m;
        }

        private static decimal RowValue(Row r, bool isDelta) => isDelta ? r.Ask - r.Bid : r.Ask + r.Bid;
        private static decimal RowMag(Row r, bool isDelta) => Math.Abs(RowValue(r, isDelta));

        private void CalculateValueArea(bool isDelta, decimal rowSize)
        {
            if (_rows.Count == 0) return;

            decimal total = 0m;
            foreach (var kv in _rows) total += RowMag(kv.Value, isDelta);

            decimal target = total * VaPercent / 100m;
            decimal covered = RowMag(_rows[_pocPrice], isDelta);
            decimal vah = _pocPrice, val = _pocPrice;

            while (covered < target)
            {
                decimal up = vah + rowSize, down = val - rowSize;
                decimal upV = _rows.TryGetValue(up, out var u) ? RowMag(u, isDelta) : 0m;
                decimal dnV = _rows.TryGetValue(down, out var d) ? RowMag(d, isDelta) : 0m;
                bool canUp = up <= _profileHigh, canDown = down >= _profileLow;
                if (!canUp && !canDown) break;
                if (canUp && (!canDown || upV >= dnV)) { vah = up; covered += upV; }
                else { val = down; covered += dnV; }
            }
            _vahPrice = vah;
            _valPrice = val;
        }

        private void CalculateImbalances(decimal rowSize)
        {
            // Diagonal comparison: buyers at P vs sellers one row below; sellers at P vs buyers one row above.
            foreach (var kv in _rows)
            {
                var p = kv.Key;
                var r = kv.Value;
                decimal bidBelow = _rows.TryGetValue(p - rowSize, out var below) ? below.Bid : 0m;
                decimal askAbove = _rows.TryGetValue(p + rowSize, out var above) ? above.Ask : 0m;

                if (r.Ask >= ImbalanceMinVolume && r.Ask >= ImbalanceRatio * Math.Max(bidBelow, 1m)) _buyImb.Add(p);
                if (r.Bid >= ImbalanceMinVolume && r.Bid >= ImbalanceRatio * Math.Max(askAbove, 1m)) _sellImb.Add(p);
            }

            FindStacks(_buyImb, rowSize, true);
            FindStacks(_sellImb, rowSize, false);
        }

        private void FindStacks(HashSet<decimal> set, decimal rowSize, bool buy)
        {
            var sorted = new List<decimal>(set);
            sorted.Sort();
            if (sorted.Count == 0) return;
            int s = 0;
            for (int i = 1; i <= sorted.Count; i++)
            {
                if (i < sorted.Count && sorted[i] - sorted[i - 1] == rowSize) continue;
                if (i - s >= StackedCount) _stackedZones.Add((sorted[s], sorted[i - 1] + rowSize, buy));
                s = i;
            }
        }

        // ── HELPERS ───────────────────────────────────────────────────────────
        private int XToBar(int x, IChartContainer pcc)
        {
            int first = pcc.FirstVisibleBarNumber, last = pcc.LastVisibleBarNumber;
            int x0 = pcc.GetXByBar(first, false), x1 = pcc.GetXByBar(last, false);
            if (x1 == x0) return first;
            float ratio = (float)(x - x0) / (x1 - x0);
            int bar = first + (int)Math.Round(ratio * (last - first));
            return Math.Max(0, Math.Min(CurrentBar - 1, bar));
        }

        /// <summary>Moves the guide line to the nearest swing high/low within SnapBars, and picks high vs low by mouse Y.</summary>
        private void UpdatePlacement(int x, int y, IChartContainer pcc)
        {
            int bar = XToBar(x, pcc);
            decimal mousePrice = pcc.GetPriceByY(y);

            if (SnapBars > 0)
            {
                int best = -1, bestDist = int.MaxValue;
                for (int i = Math.Max(0, bar - SnapBars); i <= Math.Min(CurrentBar - 1, bar + SnapBars); i++)
                {
                    if (!IsSwingHigh(i) && !IsSwingLow(i)) continue;
                    int dist = Math.Abs(i - bar);
                    if (dist < bestDist) { best = i; bestDist = dist; }
                }
                if (best >= 0) bar = best;
            }

            var c = GetCandle(bar);
            bool hi = IsSwingHigh(bar), lo = IsSwingLow(bar);
            _placeAtHigh = hi && !lo ? true
                         : lo && !hi ? false
                         : Math.Abs(mousePrice - c.High) <= Math.Abs(mousePrice - c.Low);
            _placeBar = bar;
        }

        private bool NearMarker(int mx, int my) =>
            _markerCX != int.MinValue &&
            Math.Abs(mx - _markerCX) <= MarkerSize + 8 &&
            Math.Abs(my - _markerCY) <= MarkerSize / 2 + 5;   // tighter than MarkerStep / 2 so stacked markers don't steal each other's clicks

        private bool InProfileBounds(int mx, int my) =>
            mx >= _hitXLeft - 6 && mx <= _hitXRight + 6 && my >= _hitYTop - 6 && my <= _hitYBottom + 6;

        // ── MOUSE ─────────────────────────────────────────────────────────────
        public override bool ProcessMouseDown(RenderControlMouseEventArgs e)
        {
            if (e.Button != RenderControlMouseButtons.Left) return base.ProcessMouseDown(e);
            var pcc = ChartInfo?.PriceChartContainer;
            if (pcc == null) return base.ProcessMouseDown(e);

            bool isDouble = (DateTime.Now - _lastClickTime).TotalMilliseconds < 400
                            && Math.Abs(e.X - _lastClickX) < 8 && Math.Abs(e.Y - _lastClickY) < 8;
            _lastClickTime = DateTime.Now;
            _lastClickX = e.X;
            _lastClickY = e.Y;

            // A placement whose mouse-up never reached us (ATAS sent it elsewhere) — drop it where it is.
            if (_placing) FinishGroup();

            bool nearMarker = NearMarker(e.X, e.Y);

            // Shift+double-click anywhere → every NQN Auto Profile on this chart back to auto (removes the manual anchor).
            if (e.Shift && isDouble) { ResetGroupToAuto(); return true; }

            // Double-click the marker → back to auto. No key needed: a double-click is deliberate.
            if (nearMarker && isDouble) { ResetToAuto(); return true; }

            bool dragKeyHeld = DragKeys.IsHeld(DragKey, e);

            // With Shift as the drag key, Shift+click on the profile drags it instead of placing an anchor.
            if (dragKeyHeld && InProfileBounds(e.X, e.Y) && !nearMarker)
            {
                if (isDouble) { OffsetPx = 0; RedrawChart(); return true; }
                _isDraggingProfile = true;
                _dragStartX = e.X;
                _dragStartOffsetPx = OffsetPx;
                return true;
            }

            // Drag key + drag a marker → moves just that profile.
            if (dragKeyHeld && nearMarker)
            {
                _groupLeader = false;
                _placing = true;
                UpdatePlacement(e.X, e.Y, pcc);
                RedrawChart();
                return true;
            }

            // Shift+click anywhere → moves every Swing Delta Profile on this chart together.
            // The anchor is pinned right away (so a plain click works even if the mouse-up is lost);
            // keep holding to drag the guide, release to drop it.
            if (e.Shift)
            {
                UpdatePlacement(e.X, e.Y, pcc);
                _placing = true;
                _groupLeader = true;
                _groupFollower = false;
                _group.Clear();
                var all = new List<SwingDeltaProfilePro> { this };
                foreach (var p in Peers())
                {
                    if (p._placing) p.FinishGroup();
                    p._placing = true;
                    p._groupLeader = false;
                    p._groupFollower = true;
                    p._placeBar = _placeBar;
                    p._placeAtHigh = _placeAtHigh;
                    _group.Add(p);
                    all.Add(p);
                }
                foreach (var p in all)
                {
                    p._activeGroup = all;
                    p.ApplyPlacementNow();
                }
                RedrawChart();
                return true;
            }

            return base.ProcessMouseDown(e);
        }

        /// <summary>Returns this profile and every peer on the chart to their automatic anchor.</summary>
        private void ResetGroupToAuto()
        {
            if (_placing) FinishGroup();
            foreach (var p in Peers(includeSelf: true))
            {
                p._placing = false;
                p._groupLeader = p._groupFollower = false;
                p._activeGroup = null;
                p._manualAnchor = -1;
                p.FindAnchor(); p.BuildProfile();
            }
            _group.Clear();
            RedrawChart();
        }

        public override bool ProcessMouseDoubleClick(RenderControlMouseEventArgs e)
        {
            if (e.Button == RenderControlMouseButtons.Left || e.ChangedButton == RenderControlMouseButtons.Left)
            {
                if (e.Shift) { ResetGroupToAuto(); return true; }
                if (NearMarker(e.X, e.Y)) { ResetToAuto(); return true; }
                if (DragKeys.IsHeld(DragKey, e) && InProfileBounds(e.X, e.Y)) { OffsetPx = 0; RedrawChart(); return true; }
            }
            return base.ProcessMouseDoubleClick(e);
        }

        public override bool ProcessMouseMove(RenderControlMouseEventArgs e)
        {
            var pcc = ChartInfo?.PriceChartContainer;
            if (pcc == null) return base.ProcessMouseMove(e);

            // A peer is steering this one; let the leader's moves set the guide so they never disagree.
            if (_placing && _groupFollower) return base.ProcessMouseMove(e);

            if (_placing)
            {
                UpdatePlacement(e.X, e.Y, pcc);
                if (_groupLeader)
                    foreach (var p in _group)
                    {
                        p._placeBar = _placeBar;
                        p._placeAtHigh = _placeAtHigh;
                    }
                RedrawChart();
                return true;
            }
            if (_isDraggingProfile)
            {
                OffsetPx = Math.Max(0, Math.Min(3000, _dragStartOffsetPx - (e.X - _dragStartX)));
                RedrawChart();
                return true;
            }
            return base.ProcessMouseMove(e);
        }

        public override bool ProcessMouseUp(RenderControlMouseEventArgs e)
        {
            if (_placing)
            {
                FinishGroup();
                _groupLeader = false;
                RedrawChart();
                return true;
            }
            if (_isDraggingProfile) { _isDraggingProfile = false; return true; }
            return base.ProcessMouseUp(e);
        }

        // ── RENDER ────────────────────────────────────────────────────────────
        protected override void OnRender(RenderContext context, DrawingLayouts layout)
        {
            if (layout != DrawingLayouts.Final) return;
            var pcc = ChartInfo?.PriceChartContainer;
            if (pcc == null || _anchorBar < 0) return;

            // Zoomed out: merge rows so each is at least MinRowPixels tall. Rebuild only when the factor changes.
            int factor = 1;
            if (AutoGroup)
            {
                decimal baseRow = InstrumentInfo.TickSize * Math.Max(1, TicksPerRow);
                decimal refPrice = _profileHigh > decimal.MinValue ? _profileHigh : 0m;
                int px = Math.Abs(pcc.GetYByPrice(refPrice, false) - pcc.GetYByPrice(refPrice + baseRow, false));
                factor = px > 0 ? Math.Max(1, (int)Math.Ceiling(MinRowPixels / (double)px)) : 1;
            }
            if (factor != _zoomFactor) { _zoomFactor = factor; BuildProfile(); }

            lock (_sync) RenderCore(context, pcc);
        }

        private void RenderCore(RenderContext context, IChartContainer pcc)
        {
            if (_anchorBar < 0) return;
            decimal rowSize = RowSize;
            bool isDelta = Mode == ProfileMode.Delta;
            bool isBidAsk = Mode == ProfileMode.BidAsk;
            var clip = context.ClipBounds;

            int xRight = clip.Right - 4 - OffsetPx;
            int xLeft = xRight - ProfileWidthPx;
            bool two = SecondProfile != SecondProfileMode.None;
            int xRight2 = xLeft - LaneGapPx - (ShowImbalances ? 12 : 0);
            int xLeft2 = xRight2 - SecondWidthPx;
            int xOuter = two ? xLeft2 : xLeft;   // left edge of everything (labels and leg zones stop here)
            int yTop = _profileHigh > decimal.MinValue ? pcc.GetYByPrice(_profileHigh, false) : clip.Top;
            int yBottom = _profileLow < decimal.MaxValue ? pcc.GetYByPrice(_profileLow, false) : clip.Bottom;
            _hitXLeft = xOuter; _hitXRight = xRight; _hitYTop = yTop; _hitYBottom = yBottom;

            int xAnch = pcc.GetXByBar(_anchorBar, false);

            if (yBottom > yTop)
                context.FillRectangle(Color.FromArgb(30, 30, 30, 30), new Rectangle(xOuter - 2, yTop, xRight - xOuter + 6, yBottom - yTop));

            if (ShowAnchorLine)
                context.DrawLine(new RenderPen(AnchorLineColor, 1f, DashStyle.Dash), xAnch, clip.Top, xAnch, clip.Bottom);

            int rowPx = Math.Max(1, Math.Abs(pcc.GetYByPrice(0m, false) - pcc.GetYByPrice(rowSize, false)));

            // Stacked imbalance zones across the leg
            if (ShowImbalances && ExtendStackedZones)
            {
                foreach (var z in _stackedZones)
                {
                    int zt = pcc.GetYByPrice(z.hi, false), zb = pcc.GetYByPrice(z.lo, false);
                    var col = Gfx.Fade(z.buy ? BuyImbColor : SellImbColor, 0.18);
                    context.FillRectangle(col, new Rectangle(xAnch, Math.Min(zt, zb), Math.Max(1, xOuter - xAnch), Math.Abs(zb - zt)));
                }
            }

            RenderFont valueFont = ShowPriceLabels ? new RenderFont("Consolas", PriceLabelSize) : null;

            RenderLane(context, pcc, Mode, xLeft, xRight, ProfileWidthPx, true, rowPx, valueFont);
            if (SecondProfile != SecondProfileMode.None)
            {
                var m2 = SecondProfile == SecondProfileMode.Volume ? ProfileMode.Volume : SecondProfile == SecondProfileMode.Delta ? ProfileMode.Delta : ProfileMode.BidAsk;
                RenderLane(context, pcc, m2, xLeft2, xRight2, SecondWidthPx, false, rowPx, valueFont);
            }
            _laneMode = Mode;

            // Stacked imbalance brackets beside the histogram
            if (ShowImbalances)
            {
                foreach (var z in _stackedZones)
                {
                    int zt = pcc.GetYByPrice(z.hi, false), zb = pcc.GetYByPrice(z.lo, false);
                    int ex = FlipHistogram ? xRight + 7 : xLeft - 11;
                    context.FillRectangle(z.buy ? BuyImbColor : SellImbColor, new Rectangle(ex, Math.Min(zt, zb), 4, Math.Abs(zb - zt)));
                }
            }

            if (ShowValueArea && _vahPrice > 0m && _valPrice > 0m)
            {
                int yVah = pcc.GetYByPrice(_vahPrice + rowSize, false);
                int yVal = pcc.GetYByPrice(_valPrice, false);
                // Each line only spans its own row's bar, so it ends at the histogram's edge, not the full profile width.
                var (h0, h1) = RowSpan(_vahPrice, isDelta, isBidAsk, xLeft, xRight);
                var (l0, l1) = RowSpan(_valPrice, isDelta, isBidAsk, xLeft, xRight);
                context.DrawLine(new RenderPen(VahColor, 1.5f), h0, yVah, h1, yVah);
                context.DrawLine(new RenderPen(ValColor, 1.5f), l0, yVal, l1, yVal);
                if (ShowLabels)
                {
                    var vf = new RenderFont("Consolas", LabelSize);
                    var szH = context.MeasureString("VAH", vf);
                    context.DrawString("VAH", vf, VahColor, xOuter - szH.Width - 14, yVah - szH.Height - 1);
                    context.DrawString("VAL", vf, ValColor, xOuter - szH.Width - 14, yVal + 2);
                }
            }

            if (yBottom > yTop)
            {
                var bp = new RenderPen(Color.FromArgb(80, 200, 200, 200), 1f);
                context.DrawLine(bp, xOuter - 2, yTop, xRight, yTop);
                context.DrawLine(bp, xOuter - 2, yBottom, xRight, yBottom);
            }

            if (ShowLabels)
            {
                var font = new RenderFont("Consolas", LabelSize);
                int bars = CurrentBar - 1 - _anchorBar;
                string info = $"{(isDelta ? "Δ" : isBidAsk ? "BxA" : "Vol")}{(two ? " + " + (SecondProfile == SecondProfileMode.Delta ? "Δ" : SecondProfile == SecondProfileMode.BidAsk ? "BxA" : "Vol") : "")}  {bars}b" + (rowSize != InstrumentInfo.TickSize ? $"  {rowSize / InstrumentInfo.TickSize:0}t" : "") + (_manualAnchor >= 0 ? "  [manual]" : "  [auto]");
                var szInfo = context.MeasureString(info, font);
                context.DrawString(info, font, Color.FromArgb(160, 160, 160, 160), xOuter, yTop - szInfo.Height - 3);

                if (ShowPoc && _rows.Count > 0)
                {
                    int yP = pcc.GetYByPrice(_pocPrice, false);
                    string lbl = $"POC {_pocPrice}";
                    var sz = context.MeasureString(lbl, font);
                    context.DrawString(lbl, font, PocColor, xOuter - sz.Width - 14, yP - sz.Height);
                }
            }

            // Anchor marker (purple = auto, orange = manual)
            bool atHigh = _manualAnchor < 0 && AnchorBy == AnchorMethod.RotationTicks ? _anchorIsHigh : MarkerAtHigh(_anchorBar);
            var ac = GetCandle(_anchorBar);
            bool manual = _manualAnchor >= 0;
            _markerAtHigh = atHigh;
            // Another profile anchored to the same swing: step this marker further out so both can be grabbed.
            int stack = MarkerStackIndex();
            DrawMarker(context, pcc, _anchorBar, atHigh ? ac.High : ac.Low, atHigh,
                manual ? ManualMarkerColor : AutoMarkerColor, record: true, ghost: _placing,
                extraGap: stack * MarkerStep);
            if (_markerCX != int.MinValue && (stack > 0 || HasOverlappingPeer()))
            {
                var tf = new RenderFont("Consolas", Math.Max(6f, LabelSize - 1));
                context.DrawString(isDelta ? "Δ" : isBidAsk ? "BA" : "V", tf, manual ? ManualMarkerColor : AutoMarkerColor,
                    _markerCX + MarkerSize / 2 + 3, _markerCY - (int)(tf.Size / 1.2f));
            }

            // Guide line while placing — disappears once dropped
            if (_placing && _placeBar >= 0)
            {
                var gc = GetCandle(_placeBar);
                int gx = pcc.GetXByBar(_placeBar, false) + (int)((float)pcc.BarsWidth / 2f);
                context.DrawLine(new RenderPen(GuideLineColor, 1.5f), gx, clip.Top, gx, clip.Bottom);
                DrawMarker(context, pcc, _placeBar, _placeAtHigh ? gc.High : gc.Low, _placeAtHigh,
                    ManualMarkerColor, record: false, ghost: false);

                var f = new RenderFont("Consolas", LabelSize);
                string tip = $"anchor → {gc.Time:HH:mm:ss}  {(_placeAtHigh ? gc.High : gc.Low)}";
                context.DrawString(tip, f, GuideLineColor, gx + 6, clip.Top + 4);
            }
        }

        // Contracts that equal the full profile width: the fixed setting, or this profile's own max.
        /// <summary>One profile lane: bars, POC, labels. The main lane also gets value-area colours and imbalance ticks.</summary>
        private void RenderLane(RenderContext context, IChartContainer pcc, ProfileMode m, int xLeft, int xRight, int width, bool primary, int rowPx, RenderFont valueFont)
        {
            bool isDelta = m == ProfileMode.Delta, isBidAsk = m == ProfileMode.BidAsk;
            decimal laneMax = 0m, lanePoc = 0m;
            foreach (var kv in _rows) { var mg = RowMag(kv.Value, isDelta); if (mg > laneMax) { laneMax = mg; lanePoc = kv.Key; } }
            if (_rows.Count == 0 || laneMax <= 0m) return;
            _laneMode = m;

            // Label cap: only the N rows with the biggest |value| may carry a number (ties broken by order, never more than N).
            HashSet<decimal> labelled = null;
            if (LabelMaxCount > 0 && _rows.Count > LabelMaxCount)
                labelled = new HashSet<decimal>(_rows
                    .OrderByDescending(r => Math.Abs(RowValue(r.Value, isDelta)))
                    .Take(LabelMaxCount).Select(r => r.Key));

            foreach (var kv in _rows)
            {
                decimal price = kv.Key;
                decimal val = RowValue(kv.Value, isDelta);
                decimal mag = Math.Abs(val);
                bool hideLabel = (HideLabelsBelowPct > 0 && mag < laneMax * HideLabelsBelowPct / 100m)
                    || (LabelMinValue > 0 && mag < LabelMinValue)
                    || (labelled != null && !labelled.Contains(price));
                int w = BarWidth(mag, ScaleDen(laneMax), width, out bool over);
                int y = pcc.GetYByPrice(price, false);
                bool poc = ShowPoc && price == lanePoc;

                Color c;
                if (poc) c = PocColor;
                else if (primary && ShowValueArea && price >= _valPrice && price <= _vahPrice && !isDelta) c = VaBarColor;
                else c = isDelta ? (val >= 0m ? PosColor : NegColor) : PosColor;

                int rTop = y - rowPx + 1, rH = Math.Max(1, rowPx - 1);
                if (isBidAsk) DrawBidAskRow(context, kv.Value, xLeft, xRight, rTop, rH, poc, laneMax);
                else
                {
                    int barX = FlipHistogram ? xRight - w : xLeft;
                    DrawBar(context, c, new Rectangle(barX, rTop, w, rH));
                    if (over) DrawOverflowMark(context, FlipHistogram ? xLeft : xRight, rTop, rH, FlipHistogram);
                }

                // Imbalance ticks on the outer edge of the main histogram
                if (primary && ShowImbalances)
                {
                    int ex = FlipHistogram ? xRight + 2 : xLeft - 5;
                    if (_buyImb.Contains(price))
                        context.FillRectangle(BuyImbColor, new Rectangle(ex, y - rowPx + 1, 3, Math.Max(1, rowPx - 1)));
                    if (_sellImb.Contains(price))
                        context.FillRectangle(SellImbColor, new Rectangle(ex, y - rowPx + 1, 3, Math.Max(1, rowPx - 1)));
                }

                if (!hideLabel && valueFont != null && rowPx >= (int)PriceLabelSize)
                {
                    string lbl = isBidAsk ? $"{(long)kv.Value.Bid} x {(long)kv.Value.Ask}" : ((long)val).ToString();
                    var sz = context.MeasureString(lbl, valueFont);
                    int ly = y - rowPx + (rowPx - sz.Height) / 2;
                    int lx = FlipHistogram ? xRight - sz.Width - 3 : xLeft + 3;
                    context.DrawString(lbl, valueFont, PriceLabelColor, lx, ly);
                }
            }
        }

        private ProfileMode _laneMode;   // mode of the lane being drawn (main or second)
        private decimal ScaleDen(decimal autoMax, bool side = false)
        {
            if (WidthScale == WidthScaleMode.Fixed) return Math.Max(1, FixedScaleContracts);
            if (WidthScale == WidthScaleMode.SwingAverage)
            {
                var v = side ? _legSide : _laneMode == ProfileMode.Delta ? _legDelta : _legVol;
                if (v > 0m) return v;
            }
            return autoMax;
        }

        /// <summary>Bar length in px, never longer than the panel. over = the value exceeded the scale and was clamped.</summary>
        private static int BarWidth(decimal mag, decimal den, int full, out bool over)
        {
            double raw = den > 0m ? (double)(mag / den) * full : 0;
            over = raw > full + 0.5;
            return Math.Max(1, (int)Math.Min(raw, full));
        }

        /// <summary>Small marker inside the panel edge: a 2px bar plus a notch pointing outward.</summary>
        private void DrawOverflowMark(RenderContext context, int edgeX, int top, int h, bool leftEdge)
        {
            int x = leftEdge ? edgeX : edgeX - 2;
            context.FillRectangle(OverflowMarkerColor, new Rectangle(x, top, 2, Math.Max(1, h)));
            if (h >= 4)
            {
                int nx = leftEdge ? edgeX + 2 : edgeX - 5;
                context.FillRectangle(OverflowMarkerColor, new Rectangle(nx, top + h / 2 - 1, 3, 2));
            }
        }

        /// <summary>Left/right x of the bar drawn for the row at this price (matches the row drawing code).</summary>
        private (int x0, int x1) RowSpan(decimal price, bool isDelta, bool isBidAsk, int xLeft, int xRight)
        {
            if (!_rows.TryGetValue(price, out var row)) return (xLeft, xRight);
            int width = xRight - xLeft;
            if (isBidAsk && BidAskStyle == BidAskLayout.Mirrored)
            {
                if (_maxSide <= 0m) return (xLeft, xRight);
                int mid = xLeft + width / 2, half = width / 2;
                decimal sd = ScaleDen(_maxSide, true);
                return (mid - BarWidth(row.Bid, sd, half, out _), mid + BarWidth(row.Ask, sd, half, out _));
            }
            if (_maxValue <= 0m) return (xLeft, xRight);
            decimal mag = isBidAsk ? row.Bid + row.Ask : Math.Abs(RowValue(row, isDelta));
            int w = BarWidth(mag, ScaleDen(_maxValue), isBidAsk ? width : ProfileWidthPx, out _);
            int x0 = FlipHistogram ? xRight - w : xLeft;
            return (x0, x0 + w);
        }

        private void DrawBar(RenderContext context, Color c, Rectangle r)
        {
            if (r.Width <= 0) return;
            // Hollow only when the row is tall/wide enough to show an inside; otherwise a fill is the outline.
            if (BarStyle == ProfileBarStyle.Outline && r.Height > OutlineWidth * 2 && r.Width > OutlineWidth * 2)
                context.DrawRectangle(new RenderPen(c, OutlineWidth), r);
            else
                context.FillRectangle(c, r);
        }

        private void DrawBidAskRow(RenderContext context, Row row, int xLeft, int xRight, int top, int h, bool isPoc, decimal laneMax)
        {
            int width = xRight - xLeft;
            if (BidAskStyle == BidAskLayout.Mirrored)
            {
                if (_maxSide <= 0m) return;
                int mid = xLeft + width / 2, half = width / 2;
                decimal sd = ScaleDen(_maxSide, true);
                int wb = BarWidth(row.Bid, sd, half, out bool ob), wa = BarWidth(row.Ask, sd, half, out bool oa);
                if (row.Bid <= 0m) wb = 0;
                if (row.Ask <= 0m) wa = 0;
                DrawBar(context, BidColor, new Rectangle(mid - wb, top, wb, h));
                DrawBar(context, AskColor, new Rectangle(mid, top, wa, h));
                if (ob) DrawOverflowMark(context, mid - half, top, h, true);
                if (oa) DrawOverflowMark(context, mid + half, top, h, false);
                if (isPoc) context.DrawRectangle(new RenderPen(PocColor, 1f), new Rectangle(mid - wb, top, Math.Max(1, wb + wa), h));
                return;
            }

            if (laneMax <= 0m) return;
            int total = BarWidth(row.Bid + row.Ask, ScaleDen(laneMax), width, out bool over);
            decimal vol = row.Bid + row.Ask;
            int bidW = vol > 0m ? (int)Math.Round(total * (double)(row.Bid / vol)) : 0;
            int askW = total - bidW;
            // Bid part sits on the edge the histogram grows from.
            int start = FlipHistogram ? xRight - total : xLeft;
            DrawBar(context, BidColor, new Rectangle(start, top, bidW, h));
            DrawBar(context, AskColor, new Rectangle(start + bidW, top, askW, h));
            if (isPoc) context.DrawRectangle(new RenderPen(PocColor, 1f), new Rectangle(start, top, total, h));
            if (over) DrawOverflowMark(context, FlipHistogram ? xLeft : xRight, top, h, FlipHistogram);
        }

        private bool MarkerAtHigh(int bar)
        {
            bool hi = IsSwingHigh(bar), lo = IsSwingLow(bar);
            if (hi != lo) return hi;
            // Neither/both: compare with previous bar like the original
            return bar > 0 && GetCandle(bar).High >= GetCandle(bar - 1).High;
        }

        private void DrawMarker(RenderContext context, IChartContainer pcc, int bar, decimal price, bool atHigh,
            Color color, bool record, bool ghost, int extraGap = 0)
        {
            if (bar < 0) return;
            int xb = pcc.GetXByBar(bar, false);
            int yp = pcc.GetYByPrice(price, false);
            int cx = xb + (int)((float)pcc.BarsWidth / 2f);
            int gap = MarkerSize + 4 + extraGap;
            int cy = atHigh ? yp - gap : yp + gap;
            if (record) { _markerCX = cx; _markerCY = cy; }

            var col = ghost ? Gfx.Fade(color, 0.35) : color;
            int half = MarkerSize / 2;
            switch (MarkerShape)
            {
                case AnchorMarkerStyle.Triangle:
                    context.FillPolygon(col, Gfx.Triangle(cx, cy, MarkerSize, pointUp: atHigh));
                    break;
                case AnchorMarkerStyle.Circle:
                    context.FillEllipse(col, new Rectangle(cx - half, cy - half, MarkerSize, MarkerSize));
                    break;
                case AnchorMarkerStyle.Diamond:
                    context.FillPolygon(col, Gfx.Diamond(cx, cy, MarkerSize));
                    break;
            }
        }
    }
}

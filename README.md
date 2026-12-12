# OrderFlowSuite — ATAS X indicators

One DLL (`OrderFlowSuite.dll`) containing six indicators. In ATAS they're listed with the **NQN -** prefix:

| Indicator | What it does |
|---|---|
| NQN - DOM Pull/Stack Histogram | Live pulling/stacking per price on the right. Red = stacked asks above price, blue = stacked bids below, grey = pulled (fills aren't counted as pulls). Modes: Mirrored / Segmented / Net. Resets on a seconds timer AND when price moves N points (first one wins; 0 = off). Min size filter, auto/manual tick grouping, hold Option (configurable "Drag key") and drag to move. |
| NQN - Tape Bubbles | Live time & sales as bubbles at their price. Size = trade size, blue = hit the ask, red = hit the bid. Fade-out delay setting, drift-left-with-age, merges rapid prints. Hold Option (configurable "Drag key") and drag to move. |
| NQN Auto Profile | (was "OFS · Swing Delta Profile" / "NQN - Auto Anchored Profile") Modes: Volume / Delta / Bid x Ask (Stacked or Mirrored layout). Bucket size (ticks per row) + optional auto-group by zoom (min row height px). Purple marker = auto anchor, orange = manual. Hold Option (configurable "Drag Key") and drag the marker or histogram, OR Shift+click anywhere: a guide line follows the mouse and snaps to swings; release to drop it (line disappears). Double-click orange marker → back to auto. Adds diagonal imbalances + stacked-imbalance zones. |
| NQN - Delta Signals | Markers over candles: diamond = absorption, ring = exhaustion, triangle + dashed line = cumulative-delta divergence. Bullish below the bar, bearish above. All thresholds adjustable; optional alerts. |
| NQN - Composite Value Finder | Groups consecutive sessions when ≥ X% (default 50) of the new day's value area sits inside the established value; draws composite box, VAH/VAL and POC. |
| NQN - BOS Retrace | Lower low created by a swing high → price breaks back above that high (BOS) → continuation line at the base of that swing-high candle → triangle when price retraces into it. Mirrored for shorts. |

## Install
In ATAS X: Indicators window → **Add custom indicator** (bottom-left) → choose `OrderFlowSuite.dll`.
Or copy the DLL to `~/Library/Application Support/ATAS/Indicators` (ATAS picks it up without a restart).

## Rebuild
`dotnet build -c Release` in this folder (references the ATAS X app bundle).

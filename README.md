# RuneshapePriceChecker — Grand Expedition Autopilot

A fast, lightweight Path of Exile 2 overlay for **Runeshape Remnants & Grand Expedition** (forked from [Barragek0/RuneshapePriceChecker](https://github.com/Barragek0/RuneshapePriceChecker)).

Open any Remnant and it instantly reads every **rune glyph**, **gold carry-forward Power Rune slot**, **blue inscribed rune**, and **live `poe.ninja` Chaos price** — then highlights the single best row to click, or tells you to **Reroll with Liquid Verisium** or **Skip**.

## What's New in This Fork

- **Zero-thinking Grand Expedition Autopilot (Minimal Mode):**
  - **Green/Gold `◀ PICK` highlight bar** directly beside the single winning row — no cluttered badges on the other rows.
  - **Purple `REROLL (Liquid Verisium)` banner** when a Remnant is garbage (`<= 2c` and no S-tier carry).
  - **Automatic Reroll Detection:** Apply Liquid Verisium and click the Remnant again — it reads the new roll and tells you either **`◀ REROLLED PICK`** or red **`IGNORE / SKIP REMNANT`**.
- **1-Click Build Selector + Clickable Hard-Avoid Chips (no JSON editing):**
  - Choose from **8 curated PoE2 build archetypes** right in Settings (`Phys Melee / Cyclone (Leech)`, `Armour Tank / Slam`, `Life Regen Tank`, `Chaos Inoculation / ES`, `Ranged Elemental`, `Minion / Summoner`, `Chaos / Poison / Curse`, `Strict Safe / Hardcore`) to automatically curate which runes are **Hard Avoid (never run)** vs **1x Soft Avoid** vs **Safe**.
  - Click any hazard rune chip (`Bloodletting`, `Volcanic`, `Celestial`, `Toxic`, `Cyclonic`, `Electrocuting`, `Vision`, `Life`, etc. — hover for exact PoE2 mod effect) to customize your build in 2 seconds, or expand **Customize More** to tweak all 33 runes and carry priority order.
- **Smart Decision Logic:**
  - **Prioritizes carrying S-tier Power Runes first** (`Opulent > Power > Death > Bond > Oath > Soul > Time`), tie-breaking by live Chaos value.
  - **2 Chaos keep floor** when there's no S-tier carry (drops `> 2c` are highlighted to run instead of wasting Liquid Verisium).
  - **Hard-Brick vs 1x Soft-Avoid (`0.5 Div` tax):** Never runs your build's Hard Avoid runes (e.g. **Bloodletting** for leech builds) or carries any Avoid rune in a gold slot. Tolerates 1x non-carried soft-avoid for S-tier carries or drops, applying a **`0.5 Div` tax** so clean rows win if within `0.5d` while never giving up `> 0.5d` (e.g. `3d` vs `2d`) to dodge a one-time mod.
- **Live `poe.ninja` Chaos Pricing:** Uses `poe.ninja` in Chaos out of the box (plus a low-volume guard against stale `poe2scout` price-fixes).
- **10x+ Faster Open / Close:** Instant 1-frame hide when closing a Remnant, SIMD glyph correlation, parallel row scanning, and parallel direct-buffer Windows OCR (~25 ms scan).

## 3-Step Quick Start

1. **Download** `RuneshapePriceChecker.zip` from [Releases](https://github.com/LLRHook/RuneshapePriceChecker/releases/) and extract it anywhere.
2. **Run `RuneshapePriceChecker.exe`** (it comes pre-configured with Autopilot Mode, `poe.ninja` Chaos pricing, and fast desktop capture).
3. **Play PoE2 in Borderless Windowed** (UI Brightness `>= 0.0`) and click any Remnant:
   - **Green/Gold `◀ PICK`** -> click that row.
   - **Purple `REROLL (Liquid Verisium)`** -> hit it with Liquid Verisium and click again.
   - **Red `IGNORE / SKIP REMNANT`** -> walk past it.

> Want to tweak your `Never-run runes`, `Min drop (Chaos)`, `Soft-avoid tax (Divines)`, S-tier order, or switch to **Full Row Badges**? Click the gear icon (⚙) in the app — everything saves live with one click.

## Requirements

- Windows 10 (build 1809+) or Windows 11 (uses built-in Windows OCR)
- In-game **UI Brightness** (`Graphics`) at `0.0` or higher (must be above `-0.8`)
- **Borderless Windowed** or **Windowed** display mode (exclusive fullscreen blocks capture)

## Download
The latest build is here: https://github.com/LLRHook/RuneshapePriceChecker/releases/
- Download `RuneshapePriceChecker.zip`, extract to any folder, and run `RuneshapePriceChecker.exe`.

## How it Looks

![example](https://i.vgy.me/4Huhu4.png)

## Known Issues / Limitations

- New Skills and Supports don't have price data from pricing sources yet — the tool warns when it detects them.
- If you use Lossless Scaling, use the **WGC** Capture API. The tool may cause frame pacing issues with DXGI.
- When starting the tool with Lossless Scaling active, the cursor may disappear. Enable **Multi-display mode** in Lossless Scaling, then tab out and back in to restore the cursor.

## Troubleshooting

- **Bug report tool** — Click the 🐛 icon in the dashboard to automatically collect logs, crash reports, debug images, and system info into a `.zip` file.
- **No price on known items:**
	- Re-run the initial setup from Settings and verify the capture box matches the example.
	- Confirm the item exists in your selected league and pricing source.
	- Change `Log Level` to **Debug** or **Trace** in Settings — takes effect immediately without restarting the app.
	- Enable Show Debug Overlay in Settings and verify the scan brackets cover the item rows correctly.
	- If "n/a" appears in logs for an item that should have a price, or if text isn't matching correctly, use the 🐛 bug report tool to submit an issue.
- **No OCR output:**
	- Re-run the initial setup from Settings and verify the capture box matches the example.
	- Confirm you're in borderless windowed or windowed mode (exclusive fullscreen not supported).
	- Confirm the game is in the foreground (tabbed in).
	- A popup warns on startup if UI Brightness is too low or fullscreen is detected — follow its advice.
	- Enable Show Debug Overlay in Settings to see what region is being captured.
	- Enable Save Debug Images in Settings to inspect captured images in the `debug-images/` folder.
- **No overlay visible:**
	- Enable Show Debug Overlay in Settings to see the red capture bounds overlay.
	- If the overlay appears misaligned, re-run the initial setup to reposition the capture region.
- **Lossless Scaling or other overlay tools behaving oddly:**
	- If you're using Lossless Scaling, ensure that you set the capture mode to `WGC`.
	- There's a known issue that I cannot find a fix for, causing your mouse cursor to disappear when the app overlays initially get created. To workaround this, enable `Multi-display mode`, scale, tab into the game, tab out of the game, and tab back into the game, and your cursor should then be visible.
	- The price overlay fully destroys its window when there are no prices to show, minimizing interference with frame generation tools. If issues persist on the latest version, use the 🐛 bug report tool to submit an issue.

## Quick Start

```powershell
dotnet run --project RuneshapePriceChecker.csproj -c Release
```

For development with hot reload:

```powershell
dotnet watch --project RuneshapePriceChecker.csproj run
```

To produce a single-file release build:

```powershell
dotnet publish RuneshapePriceChecker.csproj -c Release
```

## Testing

The project includes an automated test suite that runs with mock data — no game window needed.

```powershell
powershell -ExecutionPolicy Bypass -File "./tests/run-all.ps1"
```

The release build runs these tests automatically before packaging.

Additional test tools in `tests/`:
- `OcrPricingSimulator` — drives the automated pricing and parsing checks.

## Configuration

Most settings can be changed from the in-app Settings window (click the gear icon). They're stored in `config/appsettings.json` and reload automatically every 5 seconds.

```json
{
	"App": {
		"LogLevel": "Information",
		"BringToForeground": true,
		"AlwaysOnTop": false,
		"RememberDebugPanel": false,
		"CloseWithPoE2": false,
		"OpenWithPoE2": false,
		"AllOverlaysDisabled": false,
		"PricingOverlay": true,
		"Banner": true
	},
	"Pricing": {
		"PricingSource": "poe2scout",
		"League": "Runes of Aldur",
		"AutoPriceThresholds": true,
		"RedThreshold": 0.5,
		"OrangeThreshold": 1.0,
		"GreenThreshold": 5.0,
		"DisplayCurrency": "exalt"
	},
	"OCR": {
		"Language": "eng",
		"OcrBackend": "windows",
		"CaptureMode": "printwindow",
		"SaveDebugImages": false,
		"DebugImageIntervalSeconds": 15,
		"DebugOverlay": false,
		"HideDebugOverlayWhenInterfaceNotDetected": false,
		"ScanIntervalMs": 100,
		"OverlayScale": null,
		"EnableImagePreprocessing": true,
		"BinarizationThreshold": 145,
		"EnableTextColorFiltering": true,
		"TextColorTargetR": 50,
		"TextColorTargetG": 42,
		"TextColorTargetB": 34,
		"TextColorTolerance": 47,
		"TextColorMaxLuminance": 145,
		"TextColorMaxChannelSpread": 29,
		"OcrEngineMode": 2,
		"BypassOcrCache": false,
		"TesseractDataPath": ""
	},
	"Update": {
		"AutoUpdate": true,
		"GithubToken": null
	},
	"Window": {
		"InitialSetupComplete": false,
		"CustomOffsetX": null,
		"CustomOffsetY": null,
		"CustomWidth": null,
		"CustomHeight": null
	}
}
```

### App Settings

| Key | Type | Default | Description |
|---|---|---|---|
| `LogLevel` | `"Trace"`, `"Debug"`, `"Information"`, `"Warning"`, `"Error"` | `"Information"` | How much detail to show in the log window. Changes take effect immediately. |
| `BringToForeground` | bool | `true` | Bring the app window to the front when launched or on update |
| `AlwaysOnTop` | bool | `false` | Keep the dashboard window above other windows at all times |
| `RememberDebugPanel` | bool | `false` | Remember whether the debug panel was open across restarts |
| `CloseWithPoE2` | bool | `false` | Automatically close the app when Path of Exile 2 is no longer running |
| `OpenWithPoE2` | bool | `false` | Launch the app automatically when PoE2 starts (uses a background watcher service) |
| `AllOverlaysDisabled` | bool | `false` | Disable all in-game overlays (pricing and banner) |
| `PricingOverlay` | bool | `true` | Show the side pricing overlay in-game |
| `Banner` | bool | `true` | Show the unpriceable-items banner (skill gems, supports) |

### Pricing Settings

| Key | Type | Default | Description |
|---|---|---|---|
| `PricingSource` | `"poe2scout"` or `"poe.ninja"` | `"poe2scout"` | Which pricing API to use |
| `League` | string | `"Runes of Aldur"` | League name for your pricing source |
| `AutoPriceThresholds` | bool | `true` | Automatically set color thresholds based on the highest-priced item in each scan |
| `RedThreshold` | decimal | `0.5` | Items at or below this value appear red |
| `OrangeThreshold` | decimal | `1.0` | Items at or below this value appear orange (must be > RedThreshold) |
| `GreenThreshold` | decimal | `5.0` | Items at or above this value appear green (must be > OrangeThreshold) |
| `DisplayCurrency` | `"exalt"` or `"chaos"` | `"exalt"` | Currency used for displayed values |

### OCR Settings

| Key | Type | Default | Description |
|---|---|---|---|
| `Language` | string | `"eng"` | OCR language (must match your game client). Available: `eng`, `deu`, `fra`, `spa`, `por`, `rus`, `jpn`, `kor`, `chi_tra` |
| `OcrBackend` | `"windows"` or `"tesseract"` | `"windows"` | OCR engine — Windows is faster and uses less CPU; Tesseract is a fallback for compatibility |
| `CaptureMode` | `"printwindow"` or `"desktop"` | `"printwindow"` | Screen capture method. `printwindow` is faster. `desktop` is compatible with Lossless Scaling WGC. |
| `SaveDebugImages` | bool | `false` | Save captured and processed OCR images to `debug-images/` |
| `DebugImageIntervalSeconds` | number (1–30) | `15` | How often to save debug images when enabled |
| `DebugOverlay` | bool | `false` | Show the capture-bounds overlay on screen |
| `HideDebugOverlayWhenInterfaceNotDetected` | bool | `false` | Hide the overlay when the league panel isn't detected |
| `ScanIntervalMs` | number (50–200) | `100` | Milliseconds between OCR scan cycles |
| `OverlayScale` | float or null | `null` | Scale factor for overlay text (e.g. `1.5` for 150% size). Set via the slider in Settings. |
| `EnableImagePreprocessing` | bool | `true` | Enable OCR image preprocessing pipeline (binarization + color filtering) |
| `BinarizationThreshold` | number (0–255) | `145` | Threshold for converting grayscale pixels to black or white |
| `EnableTextColorFiltering` | bool | `true` | Filter out pixels that don't match the in-game text color |
| `TextColorTargetR` | number (0–255) | `50` | Target red channel for in-game text color |
| `TextColorTargetG` | number (0–255) | `42` | Target green channel for in-game text color |
| `TextColorTargetB` | number (0–255) | `34` | Target blue channel for in-game text color |
| `TextColorTolerance` | number (0–255) | `47` | Max Euclidean distance from the target color for a pixel to be kept |
| `TextColorMaxLuminance` | number (0–255) | `145` | Maximum luminance for a pixel to be considered text (filters out bright artifacts) |
| `TextColorMaxChannelSpread` | number (0–255) | `29` | Maximum difference between the highest and lowest RGB channel (filters out colored UI elements) |
| `OcrEngineMode` | number (0–2) | `2` | Tesseract engine mode. Default (`2`) is LSTM-only. `1` is LSTM + legacy, `0` is legacy-only. |
| `BypassOcrCache` | bool | `false` | Skip cached OCR results and re-process every frame (debugging only) |
| `TesseractDataPath` | string | `""` (auto) | Path to Tesseract training data. Leave empty to use the bundled `ocr/tesseract/` directory. |

### Update Settings

| Key | Type | Default | Description |
|---|---|---|---|
| `AutoUpdate` | bool | `true` | Check for updates on startup and every 5 minutes |

### Window Settings

| Key | Type | Default | Description |
|---|---|---|---|
| `InitialSetupComplete` | bool | `false` | Whether the initial capture-region setup has been completed |
| `CustomOffsetX` | number or null | `null` | Override the auto-detected capture region X offset (pixels from game window top-left) |
| `CustomOffsetY` | number or null | `null` | Override the auto-detected capture region Y offset |
| `CustomWidth` | number or null | `null` | Override the auto-detected capture region width |
| `CustomHeight` | number or null | `null` | Override the auto-detected capture region height |
| `ControllerFrame` | object or null | `null` | Optional second capture region for automatic layout switching |

#### Switching between mouse and controller

Keep the mouse and keyboard frame in the four existing `Custom` fields. To enable automatic switching, add a second frame inside `Window` in `config/appsettings.json`. This example is for a 3440 × 1440 game window. Adjust the values for your own UI.

```json
"ControllerFrame": { "OffsetX": 438, "OffsetY": 209, "Width": 770, "Height": 981 }
```

Offsets are in pixels from the top left of the game client. The app checks both positions for the reward list and runs OCR on one frame. It keeps the last detected layout when the list closes. In Settings, choose **Set controller** or **Set keyboard** to adjust either frame directly, even when the list is hidden. **Re-run initial setup** adjusts the last detected layout. Remove `ControllerFrame` to return to a single frame.

Set these to override the auto-detected capture region. `null` means auto-detect. Values are in pixels relative to the game window's top-left corner.

## What It Does

- Detects the PoE2 window and captures a profile-based OCR region.
- Reads item names using Windows OCR (or Tesseract as fallback).
- Translates non-English item names using community-maintained translation data.
- Parses quantity prefixes like `1x`, `3x`, and OCR-misread quantities like `Lx` or `ix`.
- Fetches market prices from community pricing APIs and caches them.
- Multiplies price by detected quantity before rendering.
- Displays a side overlay with value labels and threshold-based colors.
- Resolves range prices for unique item categories and uncut gems when exact prices aren't available.
- Applies tier fallbacks: GREATER/PERFECT orbs and runes fall back to their base item price.
- Matches OCR-smeared text with fuzzy correction against known pricing keys.

## How Pricing Works

1. The tool captures the OCR region and extracts text with the selected OCR engine.
2. OCR text is normalized, cleaned of quantity prefixes and artifacts, then mapped to pricing keys.
3. A pricing cache refreshes from the selected pricing source on a fixed interval (default: 15 minutes).
4. Lookup uses multiple candidates per item — normalized name, level-stripped, orb-suffix-stripped, and alias-expanded forms (e.g. `gcp` → `Gemcutter's Prism`).
5. If no exact price is found, the system tries tier fallbacks, unique category min/max ranges, and uncut gem family ranges.
6. As a last resort, fuzzy matching corrects common OCR substitution errors against known pricing keys.
7. Matched quotes are adjusted by detected quantity before rendering.
8. Overlay output is rendered next to the captured item rows with threshold-based color coding.

If an item is not recognized or not available in the current pricing data, it doesn't show a value.

## Pricing Sources

### poe2scout (default)
- **Website:** [poe2scout.com](https://poe2scout.com)
- **API:** `https://api.poe2scout.com/poe2`
- **Accuracy:** Averages prices from the last 24 hours for more stable values.
- Fetches currency, expedition, rune, verisium, uncut gem, and unique item prices.
- League data is fetched automatically — just select your league in Settings.

### poe.ninja
- **Website:** [poe.ninja](https://poe.ninja)
- **API:** `https://poe.ninja/poe2/api/economy/`
- **Accuracy:** Uses the latest listed price only (no 24-hour averaging available via the API).
- Supports currency, fragment, and item category pricing.
- League name must match the poe.ninja league slug (e.g. `Runes of Aldur`).

You can switch pricing sources anytime in Settings under **Pricing**.

## Credits

- **[Exiled Exchange 2](https://github.com/Kvan7/Exiled-Exchange-2)** — Item name translation data sourced from their curated game data files (`items.ndjson` generated from PoE2's `BaseItemTypes.json`).
- **AI** — While the vast majority of code in this project was written by a person, AI was used to:
 - Update documentation
 - Help fix bugs I couldn't find a solution for
 - Analyse the codebase and look for the areas in need of refactoring the most for readability.
 - Write all tests in the /tests/ project (this would have taken me weeks to do myself, with AI it only took a day or so)
 - Generate translation data files (`ocr/unique-category-map.json`) by extracting and mapping base-type keywords across all 7 supported languages — a task that would have required manual translation of hundreds of game terms

 1.0 Update: I have much less free time as I'm working on developing a game, so i'll be using AI more extensively to make changes for the next few leagues

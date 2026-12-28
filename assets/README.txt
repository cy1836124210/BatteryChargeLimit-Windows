Battery Charge Limit (电池充电上限) — app icon assets
=====================================================

Original, procedurally generated artwork. No third-party icons or images.

Files
-----
app.ico
    Windows icon file, 381,038 bytes.
    9 frames: 16, 20, 24, 32, 40, 48, 64, 128, 256 px.
    Each frame is 32-bit RGBA (1 plane, 32 bpp), stored as an uncompressed
    BMP/DIB icon resource (BITMAPINFOHEADER, bottom-up BGRA pixels, 1-bit
    AND mask). DIB frames are used instead of PNG-compressed frames so that
    legacy .NET Framework System.Drawing.Icon as well as the Windows shell
    and resource compilers can read every frame.

app-512.png
    512 x 512 master, 8-bit RGBA PNG, transparent rounded corners
    (102,757 bytes). README / store preview source.

app-256.png
    256 x 256 export, 8-bit RGBA PNG, transparent rounded corners
    (44,915 bytes).

make_icon.py
    Procedural Pillow generator that renders every size from scratch and writes
    app.ico, app-512.png and app-256.png. Also validates the ICO after writing.

README.txt
    This file.

Design
------
A deep navy squircle (#14233B -> #0B1220, teal/emerald ambient glows, thin top
rim light) holds a rounded battery body filled with a mint-to-green gradient
(#8FF5E4 -> #2DD4BF -> #34D399 -> #22C55E). A bold navy lightning cut-out
marks the battery as charging, and a mint/green leaf with a cut-out vein grows
from the positive terminal, signalling battery care and longevity. The bolt and
leaf are both vector-like silhouettes with no text and no hairline strokes, so
the icon stays legible from 512 px down to 16 px.

Optical tuning by size
----------------------
- 16, 20 px: slightly taller battery, wider/bolder bolt and leaf, no leaf vein,
  a little extra fill and a softer rim; drawn with 16x supersampling.
- 24, 32 px: wider bolt, slightly larger leaf, no vein; 12x / 10x supersampling.
- 40, 48 px: slightly bolder marks, no vein; 8x supersampling.
- 64 px: midrib only; 8x supersampling.
- 128, 256, 512 px: full detail including midrib + side vein; 6x / 4x / 3x
  supersampling, premultiplied-alpha LANCZOS downsample.

Palette
-------
Navy #0B1220, #14233B (background), #162D4C highlight; mint #2DD4BF,
#34D399, #22C55E; light #F1F5F9; bolt #0A1B2D. The squircle is a superellipse
(exponent 4.6) with a 20 px transparent margin at 512 px.

Regenerate
----------
From D:\work\charge (PowerShell):

    python -m pip install pillow
    python assets/make_icon.py

or from the assets directory: python make_icon.py

Dependencies: Python 3.15.3 and Pillow 13.0.0. Output is deterministic for a
given Pillow version. Running the script rewrites app.ico, app-512.png and
app-256.png.

Validation performed on the final artifacts
-------------------------------------------
- make_icon.py re-parses app.ico: 9 ICONDIR entries in ascending size order,
  1 plane / 32 bpp / 0 colors, contiguous DIB payloads; each frame's
  BITMAPINFOHEADER and 40 + w*h*4 + mask byte length are verified.
- Pillow 13.0.0 opens app.ico as ICO, decodes all 9 frames as RGBA at the exact
  sizes and pixel-matches every frame against its rendered source (diff 0).
- Windows PowerShell 5.1 (.NET Framework 4.8) System.Drawing.Icon:
  new Icon(path, s, s) + ToBitmap() succeeded for s = 16, 20, 24, 32, 40, 48,
  64 and 128 with pixel-exact output (max channel diff 0). Default Icon() loads
  at 32x32. Icon.ExtractAssociatedIcon(app.ico) loads at 32x32 and its bitmap
  matches the 32 px frame pixel-for-pixel.
- Win32 user32 PrivateExtractIcons and LoadImage(LR_LOADFROMFILE) returned valid
  icon handles (error code 0) for all nine sizes, including 256x256.
- Note on 256 px and System.Drawing: when a 256x256 size is requested,
  System.Drawing.Icon's frame picker (both .NET Framework 4.8 here and
  PowerShell 7's System.Drawing) returns the 128 px frame from a multi-frame
  ICO. The 256 px DIB frame is present and valid: it is decoded pixel-exact by
  Pillow and extracted successfully by Win32 PrivateExtractIcons/LoadImage at
  256x256, and a 256-only ICO loads in System.Drawing.Icon at 256x256. This is
  a System.Drawing selection limitation, not a missing or malformed frame.
- PNG-compressed ICO frames were tried first; legacy .NET Framework 4.8
  System.Drawing.Icon failed to convert the 128/256 px PNG frames, which is why
  the shipped ICO uses uncompressed DIB frames.

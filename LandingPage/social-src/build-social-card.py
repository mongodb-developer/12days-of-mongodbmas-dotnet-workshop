#!/usr/bin/env python3
"""
Renders social-card.html to ../wwwroot/social-card.png (1200 x 630), the picture link previews show.

    python3 LandingPage/social-src/build-social-card.py

Needs Google Chrome (or CHROME=/path/to/chrome). No Python packages. Commit the PNG: the build does not run this.
"""
import os, pathlib, subprocess, sys

here = pathlib.Path(__file__).resolve().parent
source = here / "social-card.html"
target = here.parent / "wwwroot" / "social-card.png"

chrome = os.environ.get("CHROME") or "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"
if not pathlib.Path(chrome).exists():
    sys.exit(f"Chrome not found at {chrome}. Set CHROME=/path/to/chrome.")

subprocess.run(
    [chrome, "--headless=new", "--disable-gpu", "--hide-scrollbars", "--force-device-scale-factor=1",
     "--window-size=1200,630", f"--screenshot={target}", source.as_uri()],
    check=True, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
)
print(f"wrote {target} ({target.stat().st_size // 1024} KB)")

from pathlib import Path
import json
from PIL import Image

root = Path(__file__).parent
atlas = Image.new("RGBA", (1024, 512))
for item in json.loads((root / "cells.json").read_text()):
    icon = Image.open(root / (item["key"] + ".png")).convert("RGBA")
    if icon.size != (64, 64):
        raise ValueError("Expected a centered 64 x 64 tile for " + item["key"])
    mask = Image.new("RGBA", icon.size, "white")
    mask.putalpha(icon.getchannel("A"))
    for cell, tile in [(item["cell"], icon), (item["maskCell"], mask)]:
        atlas.paste(tile, ((cell % 16) * 64, (cell // 16) * 64))
atlas.save(root / "MerserRadar125.tga")

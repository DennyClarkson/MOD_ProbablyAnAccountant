"""Rebuild the offline PDF face after changing bilingual statement labels.

python tools/BuildReportFace.py path/to/NotoSansSC[wght].ttf
Requires fonttools and reportlab only on the maintainer's machine. The mod
reads the standard cmap and hmtx tables in the subsetted TrueType file, never
a player's fonts. See Reports/OFL.txt for the font license.
"""
import hashlib
import io
from pathlib import Path
import re
import sys

from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont
from reportlab.pdfbase.ttfonts import TTFont as PdfFace

ROOT = Path(__file__).resolve().parents[1]
SOURCE = "https://raw.githubusercontent.com/google/fonts/main/ofl/notosanssc/NotoSansSC%5Bwght%5D.ttf"
SHA = "a3041811a78c361b1de50f953c805e0244951c21c5bd412f7232ef0d899af0da"


def repertoire():
    chars = {chr(i) for i in range(32, 127)}
    layout = (ROOT / "Core/StatementLayout.cs").read_text(encoding="utf-8")
    keys = set(re.findall(r'"([a-zA-Z]+)"', layout))
    keys.update(("aSuspense", "aCapital", "aDraw", "aRetained", "aInterest", "aAccum", "aEnergy"))
    for lang in ("zh", "en"):
        lines = (ROOT / f"Localization/{lang}.csv").read_text(encoding="utf-8-sig")
        for line in lines.splitlines():
            key, _, label = line.partition(",")
            if key.startswith(("pdf", "apName", "apFormula", "apWhy", "apUnit")) or key in keys or re.match("a[A-Z]", key):
                chars.update(label)
    return sorted(map(ord, chars))


def build(path):
    if hashlib.sha256(path.read_bytes()).hexdigest() != SHA:
        raise ValueError("Check the font revision and license before using a different source: " + SOURCE)
    face = TTFont(path, recalcTimestamp=False)
    codes = repertoire()
    missing = set(codes).difference(face.getBestCmap())
    if missing:
        raise ValueError("Missing " + str(missing))
    options = subset.Options(hinting=False, layout_features=[], name_IDs=[0, 1, 2, 3, 4, 5, 6, 13, 14])
    smaller = subset.Subsetter(options=options)
    smaller.populate(unicodes=codes)
    smaller.subset(face)
    instantiateVariableFont(face, {"wght": 430}, inplace=True)
    for record in face["name"].names:
        name = {1: "Shop Ledger", 2: "Regular", 3: "ShopLedger-1", 4: "Shop Ledger",
                6: "ShopLedger"}.get(record.nameID)
        if name:
            record.string = name.encode(record.getEncoding())
    program = io.BytesIO()
    face.save(program)
    raw = program.getvalue()
    pdf = PdfFace("ShopLedger", io.BytesIO(raw)).face
    dest = ROOT / "Reports/ShopLedger.ttf"
    # One BMP mapping per glyph. Validate the same subset with a second
    # font reader before making it available to the game.
    check = TTFont(io.BytesIO(raw))
    if check["head"].unitsPerEm != 1000 or check["cmap"].getcmap(3, 1).format != 4:
        raise ValueError("Unexpected font metrics or cmap")
    if len(set(pdf.charToGlyph[c] for c in codes)) != len(codes):
        raise ValueError("Ambiguous ToUnicode mapping")
    for c in codes:
        glyph = check.getBestCmap()[c]
        if not pdf.charToGlyph[c] or round(pdf.charWidths[c]) != check["hmtx"][glyph][0]:
            raise ValueError("Invalid PDF character or width")
    dest.write_bytes(raw)
    print(len(codes), "characters,", dest.stat().st_size, "bytes")


if __name__ == "__main__":
    build(Path(sys.argv[1]))

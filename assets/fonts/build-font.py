"""Builds the embedded logotype font: the SemiBold (600) static TTF of Bricolage Grotesque cut to the subset defined once in docs/TRD.md.

Subset: the letters of "kalei", A-Z, 0-9, and the characters . + -  (Format names and Donut labels). Nothing else is shipped.
Needs fontTools (pip install fonttools). Usage:  python build-font.py <BricolageGrotesque-SemiBold.ttf> <output.ttf>
Source and hashes: SOURCE.md. Licence: OFL.txt (SIL OFL 1.1, no Reserved Font Name declared).
"""
import string
import sys

from fontTools import subset

SUBSET = "kalei" + string.ascii_uppercase + string.digits + ".+-"


def main(source: str, output: str) -> None:
    options = subset.Options()
    options.hinting = False
    options.layout_features = ["kern"]  # pair spacing of the logotype; no ligatures or alternates
    options.name_IDs = [0, 1, 2, 3, 4, 5, 6, 13, 14, 16, 17]  # keeps the copyright, the licence and the family names
    options.notdef_outline = True
    font = subset.load_font(source, options)
    subsetter = subset.Subsetter(options)
    subsetter.populate(text=SUBSET)
    subsetter.subset(font)
    subset.save_font(font, output, options)


if __name__ == "__main__":
    if len(sys.argv) != 3:
        sys.exit(__doc__)
    main(sys.argv[1], sys.argv[2])

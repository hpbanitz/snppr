#!/usr/bin/env python3
"""Packt eine gebaute App: paketieren.py <app.zip aus dem Prüflauf> <Zielordner>"""
import plistlib, sys, zipfile
from pathlib import Path
quelle, ziel = zipfile.ZipFile(sys.argv[1]), Path(sys.argv[2])
v = plistlib.loads(quelle.read("snppr.app/Contents/Info.plist"))["CFBundleShortVersionString"]
name = f"snppr-{v}-mac"; ziel.mkdir(parents=True, exist_ok=True)
with zipfile.ZipFile(ziel / f"{name}.zip", "w", zipfile.ZIP_DEFLATED) as z:
    for i in quelle.infolist():     # Rechte übernehmen, sonst startet die App nicht
        n = zipfile.ZipInfo(f"{name}/{i.filename}", i.date_time); n.create_system = 3; n.external_attr = i.external_attr; n.compress_type = zipfile.ZIP_DEFLATED
        z.writestr(n, quelle.read(i))
    # Mit BOM, damit TextEdit die Umlaute sicher erkennt
    n = zipfile.ZipInfo(f"{name}/LIESMICH.txt", quelle.infolist()[0].date_time); n.create_system = 3; n.external_attr = 0o100644 << 16; n.compress_type = zipfile.ZIP_DEFLATED
    z.writestr(n, b"\xef\xbb\xbf" + (Path(__file__).parent / "LIESMICH.txt").read_bytes())
print(ziel / f"{name}.zip")

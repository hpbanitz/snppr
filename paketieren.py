#!/usr/bin/env python3
"""Packt snppr für Chrome/Brave und Firefox. Gemeinsamer Code liegt in snppr/,
snppr/manifest.json gilt für Chrome und Brave; das Firefox-Manifest wird daraus abgeleitet."""
import json
import pathlib
import zipfile

HERE = pathlib.Path(__file__).resolve().parent
SRC = HERE / 'snppr'
OUT = HERE / 'pakete'


def firefox_manifest(chrome):
    m = dict(chrome)
    del m['minimum_chrome_version']
    # Firefox kennt keine Service Worker für Erweiterungen, sondern eine Hintergrundseite.
    m['background'] = {'scripts': ['db.js', 'background.js']}
    m['browser_specific_settings'] = {'gecko': {
        # Die ID darf sich nie ändern, sonst gilt snppr als neue Erweiterung.
        'id': 'snppr@hpbanitz',
        # Älteste getestete Version (Firefox ESR 153).
        'strict_min_version': '153.0',
        'data_collection_permissions': {'required': ['none']},
    }}
    return m


def pack(target, prefix, manifest):
    with zipfile.ZipFile(target, 'w', zipfile.ZIP_DEFLATED) as z:
        for f in sorted(SRC.rglob('*')):
            if f.is_file() and f.name not in ('manifest.json', 'LIESMICH.txt'):
                z.write(f, prefix + f.relative_to(SRC).as_posix())
        z.write(SRC / 'LIESMICH.txt', prefix + 'LIESMICH.txt')
        z.writestr(prefix + 'manifest.json', manifest)
    print(target.relative_to(HERE))


text = (SRC / 'manifest.json').read_text(encoding='utf-8')
chrome = json.loads(text)
version = chrome['version']
OUT.mkdir(exist_ok=True)
# Der entpackte Ordner heißt wie das Archiv.
name = f'snppr-{version}-chrome-brave'
pack(OUT / f'{name}.zip', f'{name}/', text)
# Der Chrome Web Store und Mozilla erwarten manifest.json auf der obersten Ebene des ZIP.
pack(HERE / 'store' / f'snppr-{version}-chrome-web-store.zip', '', text)
pack(OUT / f'snppr-{version}-firefox.zip', '',
     json.dumps(firefox_manifest(chrome), ensure_ascii=False, indent=2) + '\n')

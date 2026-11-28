#!/usr/bin/env python3
"""Prepare signed update metadata for existing GitHub Release assets."""
import argparse
import base64
import datetime
import hashlib
import json
import pathlib
import re
import subprocess
import tempfile
import zipfile

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('version', help='Version embedded in both packages, e.g. 1.2.3')
parser.add_argument('--mac', type=pathlib.Path, required=True, help='SimiOS app zip')
parser.add_argument('--windows', type=pathlib.Path, required=True, help='Windows installer')
parser.add_argument('--key', type=pathlib.Path, default=pathlib.Path.home() / '.simios/update-key.pem')
parser.add_argument('--output', type=pathlib.Path, default=pathlib.Path('release-update'))
parser.add_argument('--notes-fr', default='')
parser.add_argument('--notes-en', default='')
args = parser.parse_args()
if not re.fullmatch(r'\d+\.\d+\.\d+(?:\.\d+)?', args.version):
    parser.error('Version must have three or four numeric components')
if args.mac.name == args.windows.name or not args.mac.name.endswith('.zip') or not args.windows.name.endswith('.exe'):
    parser.error('Provide distinct .zip and .exe files')

with zipfile.ZipFile(args.mac) as archive:
    names = archive.namelist()
    if not any(name.startswith('SimiOS.app/') for name in names):
        parser.error('The macOS zip must contain SimiOS.app at its root')
    if any(name.startswith('SimiOS.app/Contents/Data/') for name in names):
        parser.error('The macOS zip must not contain player data')

def package(path):
    digest = hashlib.sha256()
    with path.open('rb') as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b''):
            digest.update(chunk)
    return {'file': path.name, 'size': path.stat().st_size, 'sha256': digest.hexdigest()}

manifest = {'version': args.version, 'date': datetime.date.today().isoformat(),
            'notes_fr': args.notes_fr, 'notes_en': args.notes_en,
            'mac': package(args.mac), 'windows': package(args.windows)}
args.output.mkdir(parents=True, exist_ok=True)
manifest_path = args.output / 'latest.json'
manifest_path.write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
with tempfile.TemporaryDirectory() as temp:
    sig = pathlib.Path(temp) / 'signature.der'
    pub = pathlib.Path(temp) / 'public.pem'
    subprocess.run(['openssl', 'dgst', '-sha256', '-sign', str(args.key), '-out', str(sig), str(manifest_path)], check=True)
    with pub.open('wb') as output:
        subprocess.run(['openssl', 'pkey', '-in', str(args.key), '-pubout'], stdout=output, check=True)
    expected = ('MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEujQasUCa+CTCpXdq9Jrq+fM0zxRL'
                '1Oa8WtNFwu4POTJ8o42ELXDt97ExEUj5GUMyy72HSUo3eh23vDdPbMidRg==')
    actual = ''.join(line for line in pub.read_text().splitlines() if not line.startswith('-----'))
    if actual != expected:
        raise SystemExit('Signing key does not match the public key embedded in SimiOS')
    subprocess.run(['openssl', 'dgst', '-sha256', '-verify', str(pub), '-signature', str(sig), str(manifest_path)], check=True)
    (args.output / 'latest.json.sig').write_text(base64.b64encode(sig.read_bytes()).decode('ascii'), encoding='ascii')
print(f'Upload {args.mac}, {args.windows}, {manifest_path} and {args.output / "latest.json.sig"} to release v{args.version}.')

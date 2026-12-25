"""Packs a Unity package folder into a .unitypackage that installs it into Packages/ of a project.

unitypackage.py <package folder> <output file> [top-level folder to leave out ...]
"""
import gzip
import io
import re
import sys
import tarfile
from pathlib import Path


def pack(package, output, left_out):
    # Documentation~ has no .meta files, and without a GUID a file can't be in a .unitypackage.
    left_out = {'Documentation~', *left_out}
    assets, errors = {}, []
    for path in sorted(package.rglob('*'), key=lambda p: p.relative_to(package).as_posix()):
        relative = path.relative_to(package)
        top = relative.parts[0]
        if top in left_out or top.removesuffix('.meta') in left_out:
            continue
        if path.suffix != '.meta':
            if path.is_file() and not path.with_name(path.name + '.meta').is_file():
                errors.append(f'{relative.as_posix()} has no .meta')
            continue
        asset = path.with_suffix('')
        name = asset.relative_to(package).as_posix()
        guid = re.search(r'^guid: ([0-9a-f]{32})\s*$', path.read_text(encoding='utf-8'), re.M)
        if not asset.exists():
            errors.append(f'{relative.as_posix()} belongs to no file or folder')
        elif not guid:
            errors.append(f'{relative.as_posix()} has no GUID')
        elif guid[1] in assets:
            errors.append(f'{name} has the same GUID as {assets[guid[1]][1]}')
        else:
            assets[guid[1]] = asset, name
    if not assets:
        errors.append(f'no assets in {package}')
    if errors:
        sys.exit('\n'.join(errors))

    # No times and a fixed order, so the same package always gives the same file.
    with open(output, 'wb') as file, \
            gzip.GzipFile(filename='', mode='wb', fileobj=file, mtime=0) as zipped, \
            tarfile.open(fileobj=zipped, mode='w', format=tarfile.USTAR_FORMAT) as tar:
        for guid, (asset, name) in sorted(assets.items()):
            folder = tarfile.TarInfo(guid)
            folder.type, folder.mode = tarfile.DIRTYPE, 0o755
            tar.addfile(folder)
            contents = {
                'asset.meta': asset.with_name(asset.name + '.meta').read_bytes(),
                'pathname': f'Packages/{package.name}/{name}'.encode(),
            }
            if asset.is_file():
                contents['asset'] = asset.read_bytes()
            for entry, data in sorted(contents.items()):
                info = tarfile.TarInfo(f'{guid}/{entry}')
                info.size = len(data)
                tar.addfile(info, io.BytesIO(data))
    print(f'{output}: {len(assets)} assets')


if __name__ == '__main__':
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    pack(Path(sys.argv[1]).resolve(), sys.argv[2], sys.argv[3:])

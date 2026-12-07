"""Create a local connection file in a Unity project."""

import argparse
import json
import os
from pathlib import Path

from server import unity_token


def main():
    app = Path(__file__).resolve().parent
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--unity-project', type=Path, default=app.parent,
                        help='Folder containing the Unity project’s ProjectSettings directory')
    project = parser.parse_args().unity_project.resolve()
    if not (project / 'ProjectSettings' / 'ProjectVersion.txt').is_file():
        parser.error('--unity-project must point to the Unity project root')
    if os.environ.get('ARI_UNITY_TOKEN'):
        raise SystemExit('Unset ARI_UNITY_TOKEN for the default file-based local setup.')

    data = app / 'ari-data'
    settings_path = project / 'UserSettings' / 'ARIAppConnection.json'
    settings = {
        'appUrl': 'http://127.0.0.1:8765',
        'controlUrl': 'ws://127.0.0.1:8766/unity',
        'tokenFile': str(data / 'unity-token.txt'),
    }
    if settings_path.exists() and json.loads(settings_path.read_text(encoding='utf-8-sig')) != settings:
        raise SystemExit(f'The existing Unity connection settings were kept. Check {settings_path}.')

    unity_token(data)
    settings_path.parent.mkdir(parents=True, exist_ok=True)
    if not settings_path.exists():
        with settings_path.open('x', encoding='utf-8') as stream:
            json.dump(settings, stream, ensure_ascii=False, indent=2)
            stream.write('\n')
    print(f'Local Unity connection is ready: {settings_path}')


if __name__ == '__main__':
    main()

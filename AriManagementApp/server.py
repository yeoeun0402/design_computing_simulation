"""Local ARI exhibition store and Unity control relay."""

import argparse
import asyncio
from contextlib import closing
from functools import partial
from hmac import compare_digest
from http import HTTPStatus
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
import json
import os
from pathlib import Path
import re
import secrets
import sqlite3
from threading import Thread
from time import monotonic
from urllib.parse import parse_qs, urlsplit
from uuid import uuid4

from websockets.asyncio.server import serve
from websockets.exceptions import ConnectionClosed
from planning_jobs import PlanningJobs, PlanningJobError


ROOT = Path(__file__).resolve().parent
STATIC_FILES = {
    'index.html', 'control.html', 'style.css', 'installation-map.js', 'docent-route.js',
    'ari-integration.js', 'planning-exchange.js', 'planning-panel.js', 'planning-automation.js', 'exhibit-editor.js', 'route-editor.js',
    'exhibitions.js', 'control.js', 'example-installation-map.json',
}
MEDIA_TYPES = {
    'image/png': 'png', 'image/jpeg': 'jpg', 'image/webp': 'webp',
    'image/gif': 'gif', 'video/webm': 'webm', 'video/mp4': 'mp4',
}
EXHIBITION = re.compile(r'/api/exhibitions/([A-Za-z0-9_-]{1,64})\Z')
MEDIA = re.compile(r'/media/([a-f0-9]{32}\.(?:png|jpg|webp|gif|webm|mp4))\Z')
ROBOTS = {'ARI_1', 'ARI_2'}
COMMAND_TIMEOUT = 0.25


def unity_token(location):
    configured = os.environ.get('ARI_UNITY_TOKEN')
    if configured:
        return configured
    location.mkdir(parents=True, exist_ok=True)
    path = location / 'unity-token.txt'
    try:
        with path.open('x', encoding='utf-8') as stream:
            stream.write(secrets.token_urlsafe(32))
    except FileExistsError:
        pass
    token = path.read_text(encoding='utf-8').strip()
    if not token:
        raise ValueError('Unity connection token file is empty.')
    return token


class Store:
    def __init__(self, location):
        self.location = location
        self.media = location / 'media'
        self.media.mkdir(parents=True, exist_ok=True)
        with closing(self.connection()) as connection, connection:
            connection.execute('CREATE TABLE IF NOT EXISTS exhibitions (id TEXT PRIMARY KEY, document TEXT NOT NULL)')

    def connection(self):
        return sqlite3.connect(self.location / 'ari.sqlite3')

    def all(self):
        with closing(self.connection()) as connection:
            return [json.loads(row[0]) for row in connection.execute('SELECT document FROM exhibitions ORDER BY rowid')]

    def save(self, identifier, version, changes):
        with closing(self.connection()) as connection, connection:
            connection.execute('BEGIN IMMEDIATE')
            row = connection.execute('SELECT document FROM exhibitions WHERE id = ?', (identifier,)).fetchone()
            existing = json.loads(row[0]) if row else {}
            if existing.get('version', 0) != version:
                return None
            record = {**existing, **changes, 'id': identifier, 'version': version + 1}
            if not isinstance(record.get('title'), str) or not record['title'].strip():
                raise ValueError('전시 이름이 필요합니다.')
            if record.get('status') not in ('draft', 'submitted', 'approved'):
                raise ValueError('전시 상태를 확인하세요.')
            connection.execute(
                'INSERT INTO exhibitions VALUES (?, ?) ON CONFLICT(id) DO UPDATE SET document = excluded.document',
                (identifier, json.dumps(record, ensure_ascii=False, allow_nan=False)),
            )
            return record


class Handler(SimpleHTTPRequestHandler):
    def __init__(self, *args, store, settings, **kwargs):
        self.store = store
        self.settings = settings
        super().__init__(*args, directory=str(ROOT), **kwargs)

    def end_headers(self):
        self.send_header('Cache-Control', 'no-store')
        self.send_header('X-Content-Type-Options', 'nosniff')
        super().end_headers()

    def json_response(self, status, data):
        body = json.dumps(data, ensure_ascii=False, allow_nan=False).encode('utf-8')
        self.send_response(status)
        self.send_header('Content-Type', 'application/json; charset=utf-8')
        self.send_header('Content-Length', str(len(body)))
        self.end_headers()
        if self.command != 'HEAD':
            self.wfile.write(body)

    def fail(self, status, error):
        self.json_response(status, {'error': error})

    def trusted_request(self):
        if self.headers.get('Host') not in self.settings.http_hosts:
            self.fail(403, '이 주소는 아리 앱 서버에 설정되지 않았습니다.')
            return False
        origin = self.headers.get('Origin')
        if origin and origin not in self.settings.origins:
            self.fail(403, '아리 앱과 같은 주소에서 요청하세요.')
            return False
        return True

    def translate_path(self, path):
        clean_path = urlsplit(path).path
        media = MEDIA.fullmatch(clean_path)
        if media:
            return str(self.store.media / media[1])
        return str(ROOT / clean_path.removeprefix('/'))

    def serve_get(self):
        if not self.trusted_request():
            return
        path = urlsplit(self.path).path
        if self.planning_api('GET'):
            return
        if path == '/api/config':
            self.json_response(200, {'bridgePort': self.settings.ws_port})
        elif path == '/api/exhibitions':
            self.json_response(200, self.store.all())
        elif path == '/' or path.removeprefix('/') in STATIC_FILES or MEDIA.fullmatch(path):
            if path == '/':
                self.path = '/index.html'
            if self.command == 'HEAD':
                super().do_HEAD()
            else:
                super().do_GET()
        else:
            self.fail(404, '요청한 항목이 없습니다.')

    do_GET = serve_get
    do_HEAD = serve_get

    def planning_api(self, method):
        parsed = urlsplit(self.path)
        path = parsed.path
        if not path.startswith(('/api/planning/', '/api/unity/planning')):
            return False
        try:
            broker = self.settings.planning
            if path.startswith('/api/unity/'):
                broker.authorize(self.headers.get('Authorization', ''))
            job_match = re.fullmatch(r'/api/planning/jobs/([a-f0-9]{32})', path)
            completed_match = re.fullmatch(r'/api/unity/planning/([a-f0-9]{32})/complete', path)
            if method == 'GET' and path == '/api/planning/status':
                data = broker.status()
            elif method == 'GET' and job_match:
                data = broker.get(job_match[1])
            elif method == 'GET' and path == '/api/unity/planning':
                query = parse_qs(parsed.query)
                job = broker.poll(query.get('workerId', [''])[0], query.get('canCalculate') == ['1'], query.get('canApply') == ['1'])
                data = {'job': job, 'registered': broker.status()['reference'] is not None}
            elif method == 'POST' and path == '/api/planning/jobs':
                body = json.loads(self.read_body(4 * 1024**2))
                if not isinstance(body, dict):
                    raise ValueError('동선 작업을 확인하세요.')
                data = broker.create(body.get('kind'), body.get('payload'))
            elif method == 'POST' and path == '/api/unity/planning/register':
                body = json.loads(self.read_body(4 * 1024**2))
                if not isinstance(body, dict):
                    raise ValueError('Unity 참조 정보를 확인하세요.')
                data = broker.register(body.get('workerId'), body.get('reference'))
            elif method == 'POST' and completed_match:
                body = json.loads(self.read_body(4 * 1024**2))
                data = broker.complete(completed_match[1], self.headers.get('X-ARI-Worker', ''), body)
            else:
                raise PlanningJobError(404, '동선 작업 경로를 찾을 수 없습니다.')
            self.json_response(200, data)
        except PlanningJobError as error:
            self.fail(error.status, str(error))
        except (ValueError, UnicodeError) as error:
            self.fail(400, str(error))
        return True

    def read_body(self, limit):
        length = int(self.headers.get('Content-Length', '0'))
        if length <= 0 or length > limit:
            raise ValueError(f'파일 또는 요청 크기가 허용 범위(최대 {limit // 1024 // 1024} MB)를 벗어났습니다.')
        body = self.rfile.read(length)
        if len(body) != length:
            raise ValueError('요청 본문이 중간에 끊겼습니다.')
        return body

    def do_PUT(self):
        if not self.trusted_request():
            return
        match = EXHIBITION.fullmatch(urlsplit(self.path).path)
        if not match:
            return self.fail(404, '전시를 찾을 수 없습니다.')
        if self.headers.get_content_type() != 'application/json':
            return self.fail(415, '전시 정보는 JSON으로 보내야 합니다.')
        try:
            body = json.loads(self.read_body(4 * 1024**2))
            if not isinstance(body, dict) or type(body.get('version')) is not int or not isinstance(body.get('changes'), dict):
                raise ValueError('전시 데이터 형식을 확인하세요.')
            record = self.store.save(match[1], body['version'], body['changes'])
        except (ValueError, UnicodeError) as error:
            return self.fail(400, str(error))
        if record is None:
            return self.fail(409, '다른 화면에서 전시가 변경됐습니다. 새로고침한 뒤 다시 시도하세요.')
        self.json_response(200, record)

    def do_POST(self):
        if not self.trusted_request():
            return
        if self.planning_api('POST'):
            return
        if urlsplit(self.path).path != '/api/media':
            return self.fail(404, '요청한 항목이 없습니다.')
        suffix = MEDIA_TYPES.get(self.headers.get_content_type())
        if not suffix:
            return self.fail(415, 'PNG, JPEG, WebP, GIF, WebM, MP4 파일을 올리세요.')
        try:
            body = self.read_body(40 * 1024**2)
        except ValueError as error:
            return self.fail(400, str(error))
        filename = f'{uuid4().hex}.{suffix}'
        (self.store.media / filename).write_bytes(body)
        self.json_response(201, {'url': f'/media/{filename}'})


class Relay:
    def __init__(self, settings):
        self.settings = settings
        self.unity = None
        self.controllers = set()
        self.drivers = {}
        self.latest = {}
        self.control_map = None
        self.telemetry_at = float('-inf')

    async def handshake(self, connection, request):
        if request.path == '/operator' and request.headers.get('Origin') in self.settings.origins:
            return None
        if request.path == '/unity' and self.settings.token:
            value = request.headers.get('Authorization', '').encode('utf-8')
            if compare_digest(value, f'Bearer {self.settings.token}'.encode('utf-8')):
                return None
        return connection.respond(HTTPStatus.FORBIDDEN, 'ARI connection rejected\n')

    @staticmethod
    async def send(socket, message, timeout=0.15):
        if socket is None:
            return False
        try:
            await asyncio.wait_for(socket.send(json.dumps(message, allow_nan=False)), timeout)
            return True
        except (ConnectionClosed, TimeoutError):
            return False

    async def notify(self, message):
        await asyncio.gather(*(self.send(socket, message) for socket in list(self.controllers)))

    @staticmethod
    def decode(raw):
        try:
            payload = json.loads(raw)
            return payload if isinstance(payload, dict) else {}
        except (ValueError, UnicodeError):
            return {}

    @staticmethod
    def finite(value):
        return type(value) in (int, float) and abs(value) <= 1e9

    async def unity_session(self, socket):
        if self.unity is not None:
            await socket.close(1008, 'Unity already connected')
            return
        self.unity = socket
        try:
            async for raw in socket:
                message = self.decode(raw)
                if message.get('format') == 'ari-unity-scene-v1' and isinstance(message.get('map'), dict):
                    self.control_map = {'type': 'map', 'map': message['map']}
                    await self.notify(self.control_map)
                    continue
                if message.get('type') != 'telemetry' or not isinstance(message.get('robots'), list):
                    continue
                robots = []
                for robot in message['robots']:
                    if isinstance(robot, dict) and isinstance(robot.get('robotId'), str) and robot['robotId'] in ROBOTS and all(
                        self.finite(robot.get(key)) for key in ('x', 'z', 'yawDeg')
                    ) and type(robot.get('stopped')) is bool:
                        robots.append(robot)
                if not robots:
                    continue
                self.latest = {'type': 'telemetry', 'robots': robots, 'bounds': message.get('bounds')}
                self.telemetry_at = monotonic()
                await self.notify(self.latest)
        finally:
            self.unity = None
            self.drivers.clear()
            self.latest = {}
            self.control_map = None
            self.telemetry_at = float('-inf')
            await self.notify({'type': 'offline'})

    async def operator_session(self, socket):
        self.controllers.add(socket)
        try:
            if self.latest and monotonic() - self.telemetry_at < 1:
                await self.send(socket, self.latest)
            else:
                await self.send(socket, {'type': 'offline'})
            if self.control_map:
                await self.send(socket, self.control_map)
            async for raw in socket:
                message = self.decode(raw)
                robot, kind = message.get('robotId'), message.get('type')
                if not isinstance(robot, str) or robot not in ROBOTS or self.unity is None:
                    continue
                now = monotonic()
                if kind == 'drive':
                    linear, angular = message.get('linearMps'), message.get('angularRadps')
                    if not self.finite(linear) or not self.finite(angular) or abs(linear) > 0.7 or abs(angular) > 1.25:
                        continue
                    owner, last = self.drivers.get(robot, (None, 0))
                    if owner is not socket and (not (linear or angular) or now - last < COMMAND_TIMEOUT):
                        continue
                    if now - self.telemetry_at >= 1:
                        continue
                    self.drivers[robot] = (socket, now)
                    await self.send(self.unity, {'type': 'drive', 'robotId': robot, 'linearMps': linear, 'angularRadps': angular})
                    if not (linear or angular) and self.drivers.get(robot) == (socket, now):
                        self.drivers.pop(robot, None)
                elif isinstance(kind, str) and kind in {'emergencyStop', 'resume'}:
                    self.drivers.pop(robot, None)
                    await self.send(self.unity, {'type': kind, 'robotId': robot})
        finally:
            self.controllers.discard(socket)
            for robot, (owner, last) in list(self.drivers.items()):
                if owner is socket and self.drivers.get(robot) == (owner, last):
                    self.drivers.pop(robot, None)
                    await self.send(self.unity, {'type': 'drive', 'robotId': robot, 'linearMps': 0, 'angularRadps': 0})

    async def connect(self, socket):
        try:
            if socket.request.path == '/unity':
                await self.unity_session(socket)
            else:
                await self.operator_session(socket)
        except ConnectionClosed:
            pass


async def run(settings):
    store = Store(settings.data_dir)
    settings.planning = PlanningJobs(settings.token)
    server = ThreadingHTTPServer((settings.host, settings.port), partial(Handler, store=store, settings=settings))
    relay = Relay(settings)
    try:
        async with serve(relay.connect, settings.bridge_host, settings.ws_port, process_request=relay.handshake,
                         compression=None, max_size=1024 * 1024, ping_interval=5, ping_timeout=5):
            listener = Thread(target=server.serve_forever, daemon=True)
            listener.start()
            print(f'ARI app: http://{settings.host}:{settings.port}/', flush=True)
            print(f'Unity bridge: ws://{settings.bridge_host}:{settings.ws_port}/unity', flush=True)
            try:
                await asyncio.Future()
            finally:
                server.shutdown()
    finally:
        server.server_close()


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--host', default='127.0.0.1')
    parser.add_argument('--port', type=int, default=8765)
    parser.add_argument('--bridge-host', default='127.0.0.1')
    parser.add_argument('--ws-port', type=int, default=8766)
    parser.add_argument('--data-dir', type=Path, default=ROOT / 'ari-data')
    parser.add_argument('--app-hostname', action='append', default=[], help='HTTP hostname or LAN IP as used by the browser')
    settings = parser.parse_args()
    settings.token = unity_token(settings.data_dir)
    hosts = {settings.host, '127.0.0.1', 'localhost', *settings.app_hostname} - {'0.0.0.0'}
    settings.http_hosts = {f'{host}:{settings.port}' for host in hosts}
    settings.origins = {f'http://{host}' for host in settings.http_hosts}
    try:
        asyncio.run(run(settings))
    except KeyboardInterrupt:
        pass

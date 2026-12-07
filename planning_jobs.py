"""One-at-a-time handoff between the web app and the connected Unity planner."""

from copy import deepcopy
from hmac import compare_digest
from threading import Lock
from time import monotonic
from uuid import uuid4
import json


class PlanningJobError(Exception):
    def __init__(self, status, message):
        self.status = status
        super().__init__(message)


class PlanningJobs:
    def __init__(self, token):
        self.token = token
        self.lock = Lock()
        self.worker = None
        self.jobs = {}

    def _expire(self):
        for job in self.jobs.values():
            if job['state'] in ('queued', 'running') and monotonic() - job['created'] > 180:
                job.update(state='failed', error='Unity 응답 시간이 지났습니다. 연결 상태를 확인하고 다시 시도하세요.')

    def status(self):
        with self.lock:
            self._expire()
            connected = bool(self.worker and monotonic() - self.worker['seen'] < 5)
            return {
                'connected': connected,
                'canCalculate': connected and self.worker['canCalculate'],
                'canApply': connected and self.worker['canApply'],
                'busy': any(job['state'] in ('queued', 'running') for job in self.jobs.values()),
                'reference': deepcopy(self.worker.get('reference')) if connected else None,
            }

    @staticmethod
    def public(job):
        return {key: deepcopy(job[key]) for key in ('id', 'kind', 'state', 'requestId', 'result', 'error') if key in job}

    def create(self, kind, payload):
        expected = {'calculate': 'ari-exhibition-plan-request-v1', 'apply': 'ari-exhibition-plan-approved-v1'}
        if not isinstance(kind, str) or kind not in expected or not isinstance(payload, dict) or payload.get('format') != expected[kind]:
            raise PlanningJobError(400, '동선 작업 형식을 확인하세요.')
        request = payload if kind == 'calculate' else payload.get('request')
        if not isinstance(request, dict) or not isinstance(request.get('requestId'), str) or not request['requestId']:
            raise PlanningJobError(400, '계산 요청 ID가 필요합니다.')
        json.dumps(payload, allow_nan=False)
        with self.lock:
            self._expire()
            for job in self.jobs.values():
                if job['state'] in ('queued', 'running'):
                    if job['kind'] == kind and job['payload'] == payload:
                        return self.public(job)
                    raise PlanningJobError(409, 'Unity가 다른 전시 작업을 처리 중입니다. 작업이 끝난 뒤 다시 시도하세요.')
            capability = 'canCalculate' if kind == 'calculate' else 'canApply'
            if not self.worker or monotonic() - self.worker['seen'] >= 5 or not self.worker[capability]:
                raise PlanningJobError(503, 'Unity의 동선 연결이 준비되면 사용할 수 있습니다.')
            # Completed jobs are retained during the server session for page reload recovery.
            if len(self.jobs) >= 64:
                oldest = next(iter(self.jobs))
                del self.jobs[oldest]
            job = {
                'id': uuid4().hex, 'kind': kind, 'state': 'queued', 'requestId': request['requestId'],
                'payload': deepcopy(payload), 'created': monotonic(),
            }
            self.jobs[job['id']] = job
            return self.public(job)

    def get(self, identifier):
        with self.lock:
            self._expire()
            job = self.jobs.get(identifier)
            if job is None:
                raise PlanningJobError(404, '작업을 찾을 수 없습니다. 서버를 다시 시작했다면 새로 계산하세요.')
            return self.public(job)

    def authorize(self, authorization):
        if not self.token or not compare_digest(authorization.encode('utf-8'), f'Bearer {self.token}'.encode('utf-8')):
            raise PlanningJobError(403, 'Unity 연결 인증을 확인하세요.')

    def register(self, worker_id, reference):
        if not isinstance(worker_id, str) or not worker_id or len(worker_id) > 80 or not isinstance(reference, dict):
            raise PlanningJobError(400, 'Unity 참조 정보를 확인하세요.')
        if not all(isinstance(reference.get(key), str) and reference[key].strip() for key in ('name', 'revision')):
            raise PlanningJobError(400, 'Unity 씬 이름과 버전이 필요합니다.')
        stops = reference.get('stops')
        if not isinstance(stops, list) or not stops:
            raise PlanningJobError(400, 'Unity 작품 정보가 필요합니다.')
        orders = set()
        for stop in stops:
            if not isinstance(stop, dict) or type(stop.get('order')) is not int or stop['order'] < 1 or stop['order'] in orders:
                raise PlanningJobError(400, 'Unity 작품 번호를 확인하세요.')
            orders.add(stop['order'])
        json.dumps(reference, allow_nan=False)
        with self.lock:
            self._expire()
            if self.worker and self.worker['id'] != worker_id and (monotonic() - self.worker['seen'] < 5 or
                any(job['state'] == 'running' for job in self.jobs.values())):
                raise PlanningJobError(409, '다른 Unity 동선 연결이 사용 중입니다.')
            self.worker = {'id': worker_id, 'seen': monotonic(), 'canCalculate': False, 'canApply': False, 'reference': deepcopy(reference)}
        return {'registered': True}

    def poll(self, worker_id, can_calculate, can_apply):
        if not isinstance(worker_id, str) or not worker_id or len(worker_id) > 80:
            raise PlanningJobError(400, 'Unity 작업자 ID가 필요합니다.')
        with self.lock:
            self._expire()
            if self.worker and self.worker['id'] != worker_id:
                active = any(job.get('worker') == self.worker['id'] and job['state'] == 'running' for job in self.jobs.values())
                if active or monotonic() - self.worker['seen'] < 5:
                    raise PlanningJobError(409, '다른 Unity 동선 연결이 사용 중입니다.')
            reference = self.worker.get('reference') if self.worker and self.worker['id'] == worker_id else None
            self.worker = {'id': worker_id, 'seen': monotonic(), 'canCalculate': can_calculate, 'canApply': can_apply, 'reference': reference}
            for job in self.jobs.values():
                if job['state'] == 'running':
                    return None
            for job in self.jobs.values():
                capability = can_calculate if job['kind'] == 'calculate' else can_apply
                if job['state'] == 'queued' and capability:
                    job.update(state='running', worker=worker_id)
                    return {**self.public(job), 'payload': deepcopy(job['payload'])}
            return None

    def complete(self, identifier, worker_id, response):
        if not isinstance(response, dict) or type(response.get('ok')) is not bool:
            raise PlanningJobError(400, 'Unity 작업 결과를 확인하세요.')
        with self.lock:
            self._expire()
            job = self.jobs.get(identifier)
            if job is None or job.get('worker') != worker_id:
                raise PlanningJobError(409, 'Unity 작업 소유자가 일치하지 않습니다.')
            if job['state'] in ('succeeded', 'failed') and job.get('completion') == response:
                return self.public(job)
            if job['state'] != 'running':
                raise PlanningJobError(409, '이미 종료된 Unity 작업입니다.')
            if response['ok']:
                result = response.get('result')
                expected = 'ari-exhibition-plan-result-v1' if job['kind'] == 'calculate' else 'ari-exhibition-apply-result-v1'
                if not isinstance(result, dict) or result.get('format') != expected or result.get('requestId') != job['requestId']:
                    raise PlanningJobError(400, 'Unity의 결과가 계산 요청과 일치하지 않습니다.')
                json.dumps(result, allow_nan=False)
                job.update(state='succeeded', result=deepcopy(result))
            else:
                job.update(state='failed', error=str(response.get('error') or 'Unity 작업을 완료하지 못했습니다.')[:1000])
            job['completion'] = deepcopy(response)
            # Unity's editor can be busy with a scene operation until this response.
            if self.worker and self.worker['id'] == worker_id:
                self.worker['seen'] = monotonic()
            return self.public(job)

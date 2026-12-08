'use strict';

const calculateAutomatically = document.querySelector('#planning-auto-calculate');
const applyAutomatically = document.querySelector('#planning-auto-apply');
const planningConnection = document.querySelector('#planning-connection');
const planningFlowHelp = document.querySelector('#planning-flow-help');
const applyFeedback = document.querySelector('#planning-apply-feedback');
const mappingDetails = document.querySelector('#planning-mapping');
let planningConnectionState = { connected: false, canCalculate: false, canApply: false, busy: false };
let startingPlanningJob = false;
const watchedPlanningJobs = new Set();

function planningWorkingRecord(record) {
  if (!record) return record;
  const reference = planningConnectionState.reference;
  if (!planningConnectionState.connected || !reference || record.planningJob || currentPlanningResult(record)) return record;
  return { ...record, unityScene: reference };
}

function renderPlanningAutomation(record) {
  const request = currentPlanningRequest(record);
  const result = currentPlanningResult(record);
  const approved = Boolean(result && record.route?.status === 'approved' && record.route.planningRequestId === result.requestId);
  const editsMatch = approved && planningStopsMatch(editStops, record.route.stops);
  const job = record.planningJob?.requestId === request?.data.requestId ? record.planningJob : null;
  const busy = Boolean(job || startingPlanningJob || planningConnectionState.busy);
  record = planningWorkingRecord(record);
  const inputsReady = Boolean(record.installationMap && record.unityScene && record.works?.length);
  const matching = resolvePlanningBindings(record);
  const matchingReady = !matching.issues.length;
  const frontsReady = !missingPlanningFronts(record, matching.bindings).length;
  calculateAutomatically.disabled = !inputsReady || !matchingReady || !frontsReady || !planningConnectionState.canCalculate || !planningConnectionState.canApply || busy;
  calculateAutomatically.textContent = job?.kind === 'calculate' ? '계산 중…' : job?.kind === 'apply' ? '아리에 적용 중…' : '계산하기';
  planningConnection.textContent = planningConnectionState.connected
    ? planningConnectionState.canCalculate && planningConnectionState.canApply ? '아리 연결됨' : '아리 계산·적용 기능 연결 필요'
    : '아리 연결 대기';
  planningFlowHelp.textContent = planningConnectionState.canCalculate && planningConnectionState.canApply
    ? '계산하기를 누르면 지도와 관람 순서로 동선을 만들고 아리에 바로 적용해요.'
    : '설치 지도와 작품 정보를 준비하고 Unity에서 전시장 씬을 편집 모드로 열어 주세요.';
  applyAutomatically.hidden = !result;
  applyAutomatically.disabled = !editsMatch || !planningConnectionState.canApply || busy;
  const applied = approved && record.appliedPlan?.requestId === result.requestId;
  applyAutomatically.textContent = job?.kind === 'apply' ? '아리에 적용 중…' : applied ? '아리에 다시 적용' : '아리에 적용';
  applyFeedback.hidden = !result;
  applyFeedback.textContent = job?.kind === 'apply' ? '아리에 이 전시의 동선과 해설을 적용하고 있어요.'
    : !approved || !editsMatch ? '계산하기를 누르면 동선을 다시 계산해 적용해요.'
    : applied ? 'Unity에서 이 동선의 적용 완료를 확인했어요.'
    : planningConnectionState.canApply ? '아리에 동선과 해설을 적용할 준비가 됐어요.'
    : 'Unity 적용 기능을 연결하면 여기서 승인한 동선을 적용할 수 있어요.';
  if (job && !watchedPlanningJobs.has(job.id)) void watchPlanningJob(record.id, job);
}

async function refreshPlanningConnection() {
  if (document.hidden || role.value !== 'admin' || !selectedRecord()) return;
  const before = JSON.stringify([planningConnectionState.connected, planningConnectionState.reference]);
  try { planningConnectionState = await appRequest('/api/planning/status'); }
  catch { planningConnectionState = { connected: false, canCalculate: false, canApply: false, busy: false }; }
  const record = selectedRecord();
  if (record && before !== JSON.stringify([planningConnectionState.connected, planningConnectionState.reference])) renderPlanning(record);
  else if (record) renderPlanningAutomation(record);
}

const planningDelay = (ms) => new Promise((resolve) => setTimeout(resolve, ms));

async function watchPlanningJob(exhibitionId, pointer) {
  if (watchedPlanningJobs.has(pointer.id)) return;
  watchedPlanningJobs.add(pointer.id);
  try {
    while (role.value === 'admin' && selectedRecord()?.id === exhibitionId) {
      let record = selectedRecord();
      if (record.planningJob?.id !== pointer.id || currentPlanningRequest(record)?.data.requestId !== pointer.requestId) return;
      const job = await appRequest(`/api/planning/jobs/${pointer.id}`);
      if (job.state === 'failed') throw new Error(job.error);
      if (job.state !== 'succeeded' || saving) { await planningDelay(700); continue; }
      record = selectedRecord();
      if (role.value !== 'admin' || record?.id !== exhibitionId || record.planningJob?.id !== pointer.id ||
          currentPlanningRequest(record)?.data.requestId !== pointer.requestId) return;
      if (pointer.kind === 'calculate') {
        const planningResult = readPlanningResult(record, job.result);
        if (record.planningAutoApply) {
          try { validatePlanningApproval({ ...record, planningResult }, planningResult.stops); }
          catch (error) {
            await persist({ id: record.id, planningResult, route: null, planningJob: null, appliedPlan: null }, error.message, announcePlanning);
            return;
          }
          const route = { status: 'approved', planningRequestId: planningResult.requestId, mapId: planningResult.mapId,
            mapRevision: planningResult.mapRevision, stops: planningResult.stops };
          const updated = await persist({ id: record.id, planningResult, route, planningJob: null, appliedPlan: null }, '계산한 동선을 아리에 적용하고 있어요.', announcePlanning);
          if (updated && role.value === 'admin' && selectedRecord()?.id === record.id) await startPlanningJob('apply', true);
        } else await persist({ id: record.id, planningResult, route: null, planningJob: null, appliedPlan: null }, '지도에 계산한 동선을 표시했어요.', announcePlanning);
      } else {
        const plan = approvedPlanningPackage(record, window.location.href);
        if (job.result?.format !== 'ari-exhibition-apply-result-v1' || job.result.requestId !== plan.result.requestId ||
            job.result.sceneName !== plan.result.scene.name || job.result.sceneRevision !== plan.result.scene.revision) {
          throw new Error('Unity의 적용 완료 정보가 승인한 전시와 달라요.');
        }
        await persist({ id: record.id, planningJob: null, appliedPlan: job.result }, 'Unity에서 동선과 해설을 적용했어요.', announcePlanning);
      }
      return;
    }
  } catch (error) {
    const record = selectedRecord();
    if (record?.id === exhibitionId && role.value === 'admin' && record.planningJob?.id === pointer.id) {
      while (saving) await planningDelay(100);
      if (selectedRecord()?.id === exhibitionId && selectedRecord().planningJob?.id === pointer.id) {
        await persist({ id: exhibitionId, planningJob: null }, error.message, announcePlanning);
      }
    }
  } finally {
    watchedPlanningJobs.delete(pointer.id);
    void refreshPlanningConnection();
  }
}

async function startPlanningJob(kind, automaticContinuation = false) {
  if (automaticContinuation) while (startingPlanningJob) await planningDelay(50);
  const record = kind === 'calculate' ? planningWorkingRecord(selectedRecord()) : selectedRecord();
  if (!record || role.value !== 'admin' || startingPlanningJob) return;
  startingPlanningJob = true;
  renderPlanningAutomation(record);
  try {
    let payload;
    let prepared = record;
    if (kind === 'calculate') {
      const bindings = readPlanningBindings();
      try { validatePlanningBindings(record, bindings); }
      catch (error) { mappingDetails.hidden = false; throw error; }
      const result = currentPlanningResult(record);
      const proposed = result && !planningStopsMatch(editStops, result.stops) ? editStops : [];
      const planningRequest = buildPlanningRequest(record, bindings, crypto.randomUUID(), proposed);
      prepared = await persist({ id: record.id, unityScene: record.unityScene, planBindings: bindings, planningRequest, planningResult: null,
        route: null, planningJob: null, appliedPlan: null, planningAutoApply: !developerToolsEnabled }, '아리가 이동할 동선을 계산하고 있어요.', announcePlanning);
      if (!prepared) return;
      payload = planningRequest.data;
    } else {
      if (!automaticContinuation && !planningStopsMatch(editStops, record.route?.stops ?? [])) throw new Error('수정한 동선을 다시 계산하세요.');
      payload = approvedPlanningPackage(record, window.location.href);
    }
    const job = await appRequest('/api/planning/jobs', {
      method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ kind, payload }),
    });
    if (role.value !== 'admin' || selectedRecord()?.id !== record.id || selectedRecord().version !== prepared.version) {
      announcePlanning('전시가 변경됐어요. Unity의 작업이 끝나면 현재 전시를 다시 확인하세요.');
      return;
    }
    const pointer = { id: job.id, requestId: job.requestId, kind };
    await persist({ id: record.id, planningJob: pointer }, kind === 'calculate' ? 'Unity가 동선을 계산하고 있어요.' : 'Unity에 승인한 동선과 해설을 적용하고 있어요.', announcePlanning);
  } catch (error) { announcePlanning(error.message); }
  finally {
    startingPlanningJob = false;
    const selected = selectedRecord();
    if (selected) renderPlanningAutomation(selected);
  }
}

calculateAutomatically.addEventListener('click', () => startPlanningJob('calculate'));
applyAutomatically.addEventListener('click', () => startPlanningJob('apply'));
setInterval(refreshPlanningConnection, 2000);
window.addEventListener('DOMContentLoaded', refreshPlanningConnection);

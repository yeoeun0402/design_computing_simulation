'use strict';

const planningPanel = document.querySelector('#planning-panel');
const planningStatus = document.querySelector('#planning-status');
const planningReadiness = document.querySelector('#planning-readiness');
const planningBindingTable = document.querySelector('#planning-binding-table');
const planningBindings = document.querySelector('#planning-bindings');
const planningRequestButton = document.querySelector('#planning-request');
const planningRequestAgain = document.querySelector('#planning-request-again');
const planningResultFile = document.querySelector('#planning-result-file');
const planningSummary = document.querySelector('#planning-summary');
const planningFeedback = document.querySelector('#planning-feedback');

function announcePlanning(message) {
  planningFeedback.hidden = !message;
  planningFeedback.textContent = message;
}

function bindingSelect(label, options, selected) {
  const select = document.createElement('select');
  select.setAttribute('aria-label', label);
  for (const [value, name] of [['', '선택하세요'], ...options]) {
    const option = document.createElement('option');
    option.value = value;
    option.textContent = name;
    select.append(option);
  }
  select.value = String(selected ?? '');
  return select;
}

function readPlanningBindings() {
  const resolved = resolvePlanningBindings(planningWorkingRecord(selectedRecord()));
  if (resolved.issues.length) throw new Error('구분하지 못한 작품 정보만 먼저 확인해 주세요.');
  return resolved.bindings;
}

async function confirmPlanningArtwork(exhibitId, field, value) {
  const record = planningWorkingRecord(selectedRecord());
  if (!record || role.value !== 'admin') return;
  const bindings = resolvePlanningBindings(record).bindings;
  const binding = bindings.find((item) => item.exhibitId === exhibitId);
  if (!binding) return;
  binding[field] = value;
  const controls = [...planningBindings.querySelectorAll('select')];
  controls.forEach((control) => { control.disabled = true; });
  try {
    const resolved = resolvePlanningBindings({ ...record, planBindings: bindings });
    await persist({ id: record.id, planBindings: resolved.bindings, planningRequest: null, planningResult: null,
      route: null, planningJob: null, appliedPlan: null }, resolved.issues.length
      ? '선택한 작품 정보를 저장했어요. 남은 항목을 확인해 주세요.' : '모든 작품을 자동으로 연결했어요. 동선을 만들 수 있어요.', announcePlanning);
  } finally { controls.forEach((control) => { control.disabled = false; }); }
}

function renderPlanning(record) {
  record = planningWorkingRecord(record);
  const map = record?.installationMap;
  planningPanel.hidden = !record || role.value !== 'admin';
  planningBindings.replaceChildren();
  planningReadiness.replaceChildren();
  mappingDetails.hidden = true;
  planningBindingTable.hidden = !map;
  if (!record) return;
  const resolved = resolvePlanningBindings(record);
  const matchingReady = Boolean(map && record.unityScene && record.works?.length);
  mappingDetails.hidden = !matchingReady || !resolved.issues.length;
  const requirements = [
    [Boolean(record.works?.length), '작품과 관람 순서 등록'],
    [Boolean(map), '설치 맵 가져오기'],
  ];
  if (matchingReady) requirements.push([!resolved.issues.length, resolved.issues.length ? '작품 정보 확인' : `작품 ${resolved.bindings.length}점 설치 위치 연결`]);
  const missingFronts = matchingReady && !resolved.issues.length ? missingPlanningFronts(record, resolved.bindings) : [];
  if (missingFronts.length) requirements.push([false, `설치 지도에 작품 정면 방향 포함 · ${missingFronts.join(', ')}`]);
  for (const [ready, label] of requirements) {
    const item = document.createElement('li');
    item.textContent = `${ready ? '준비됨' : '필요'} · ${label}`;
    planningReadiness.append(item);
  }
  const request = currentPlanningRequest(record);
  const result = currentPlanningResult(record);
  const approved = result && record.route?.planningRequestId === result.requestId && record.route.status === 'approved';
  planningStatus.textContent = !map ? '설치 맵 필요' : !record.unityScene ? '아리 연결 필요' : resolved.issues.length ? '작품 확인 필요' : record.appliedPlan?.requestId === result?.requestId && result ? '적용 완료' : result ? '계산 완료' : request ? '계산 중' : '계산 준비 완료';
  planningRequestAgain.hidden = !request;
  planningResultFile.disabled = !request;
  planningRequestButton.disabled = !matchingReady || Boolean(resolved.issues.length) || Boolean(missingFronts.length);
  renderPlanningAutomation(record);
  if (!map) {
    planningSummary.textContent = '설치팀 지도를 불러오면 등록한 작품과 합쳐 동선을 만들어요.';
    return;
  }

  const placements = map.exhibitPlacements.map(({ exhibitId }) => [exhibitId, exhibitId]);
  resolved.issues.forEach((issue) => {
    const work = record.works[issue.index];
    const row = document.createElement('tr');
    const title = document.createElement('th');
    title.scope = 'row';
    title.textContent = work.title;
    const reason = document.createElement('small');
    reason.className = 'matching-reason';
    reason.textContent = issue.message;
    title.append(reason);
    row.dataset.exhibitId = work.id;
    const binding = resolved.bindings[issue.index];
    const installation = bindingSelect(`${work.title}의 설치 작품`, placements, binding.installationExhibitId);
    installation.addEventListener('change', () => confirmPlanningArtwork(work.id, 'installationExhibitId', installation.value));
    row.append(title);
    const cell = document.createElement('td');
    cell.append(installation);
    row.append(cell);
    planningBindings.append(row);
  });
  if (result) {
    const blocked = result.segments.filter(({ reachable }) => !reachable).length;
    const stopWarnings = result.stops.filter(({ stopCellBlocked }) => stopCellBlocked === true).length;
    planningSummary.textContent = `이동 구간 ${result.segments.length}개 · 도달 불가 ${blocked}개 · 목표 격자 점검 필요 ${stopWarnings}개 · ${result.scene.revision}`;
  } else planningSummary.textContent = request ? 'Unity의 계산 결과를 기다리고 있어요.' : '저장한 관람 순서대로 아리가 설 위치와 이동할 길을 만들어요.';
}

planningRequestButton.addEventListener('click', async () => {
  const record = selectedRecord();
  if (!record || role.value !== 'admin') return;
  try {
    const bindings = readPlanningBindings();
    const result = currentPlanningResult(record);
    const proposed = result && !planningStopsMatch(editStops, result.stops) ? editStops : [];
    const planningRequest = buildPlanningRequest(record, bindings, crypto.randomUUID(), proposed);
    const updated = await persist({ id: record.id, planBindings: bindings, planningRequest, planningResult: null, route: null, planningJob: null, appliedPlan: null }, '파일을 저장했어요. Unity에서 이 파일로 계산한 뒤 결과를 불러오세요.', announcePlanning);
    if (updated) downloadJson(planningRequest.data, 'ari_plan_request.json');
  } catch (error) { announcePlanning(error.message); }
});

planningRequestAgain.addEventListener('click', () => {
  const request = currentPlanningRequest(selectedRecord());
  if (request && role.value === 'admin') downloadJson(request.data, 'ari_plan_request.json');
});

planningResultFile.addEventListener('change', async () => {
  const record = selectedRecord();
  const file = planningResultFile.files[0];
  if (!file || !record || role.value !== 'admin') return;
  planningResultFile.disabled = true;
  try {
    const payload = await readMapJson(file);
    if (selectedRecord()?.id !== record.id || selectedRecord().version !== record.version || role.value !== 'admin') return;
    const planningResult = readPlanningResult(record, payload);
    await persist({ id: record.id, planningResult, route: null, planningJob: null, appliedPlan: null }, '지도에 동선을 표시했어요. 아래에서 확인하고 승인하세요.', announcePlanning);
  } catch (error) {
    if (selectedId === record.id) announcePlanning(error instanceof SyntaxError ? '올바른 JSON 결과 파일이 필요합니다.' : error.message);
  } finally {
    planningResultFile.value = '';
    planningResultFile.disabled = !currentPlanningRequest(selectedRecord());
  }
});

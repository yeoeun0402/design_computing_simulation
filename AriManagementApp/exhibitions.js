'use strict';

const storageKey = 'ari.exhibitions.v1';
const statusLabels = { draft: '작성 중', submitted: '검토 중', approved: '승인 완료' };
const role = document.querySelector('#role');
const form = document.querySelector('#exhibition-form');
const fields = document.querySelector('#details');
const list = document.querySelector('#exhibitions');
const newButton = document.querySelector('#new-exhibition');
const saveButton = document.querySelector('#save');
const submitButton = document.querySelector('#submit');
const approveButton = document.querySelector('#approve');
const returnButton = document.querySelector('#return-to-artist');
const recordStatus = document.querySelector('#record-status');
const selectionHint = document.querySelector('#selection-hint');
const feedback = document.querySelector('#feedback');
const fieldNames = ['title', 'startDate', 'endDate', 'feeWon', 'hours', 'description'];
const mapPanel = document.querySelector('#installation-map');
const mapAdmin = document.querySelector('#map-admin');
const mapFile = document.querySelector('#map-file');
const teamMapFile = document.querySelector('#team-map-file');
const unitySceneFile = document.querySelector('#unity-scene-file');
const normalizedMapFile = document.querySelector('#normalized-map-file');
const unityReferenceSummary = document.querySelector('#unity-reference-summary');
const teamMapUpload = document.querySelector('#team-map-upload');
const mapIntegrationStatus = document.querySelector('#map-integration-status');
const mapExport = document.querySelector('#map-export');
const mapVersion = document.querySelector('#map-version');
const mapEmpty = document.querySelector('#map-empty');
const mapDetails = document.querySelector('#map-details');
const mapCanvas = document.querySelector('#map-preview');
const mapSummary = document.querySelector('#map-summary');
const mapExhibits = document.querySelector('#map-exhibits');
const practiceMapNote = document.querySelector('#practice-map-note');
const mapFeedback = document.querySelector('#map-feedback');

let records = [];
let selectedId = null;
let creating = false;
let saving = false;
const developerToolsEnabled = new URLSearchParams(window.location.search).get('developer') === '1';
document.querySelectorAll('[data-developer-tool]').forEach((tool) => { tool.hidden = !developerToolsEnabled; });

function announce(message) {
  feedback.hidden = !message;
  feedback.textContent = message;
}

async function appRequest(path, options = {}) {
  const response = await fetch(path, { cache: 'no-store', ...options });
  const result = await response.json().catch(() => null);
  if (!response.ok) throw new Error(result?.error ?? '아리 앱 서버에 연결할 수 없습니다.');
  return result;
}

function writeRecord(record, version) {
  return appRequest(`/api/exhibitions/${record.id}`, {
    method: 'PUT', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ version, changes: record }),
  });
}

async function loadRecords() {
  records = await appRequest('/api/exhibitions');
  if (records.length) return;
  const legacy = localStorage.getItem(storageKey);
  if (!legacy) return;
  for (const record of JSON.parse(legacy)) records.push(await writeRecord(record, 0));
}

function selectedRecord() {
  const record = records.find((entry) => entry.id === selectedId);
  return record && { ...record, ...practiceMapChanges(record) };
}

function announceMap(message) {
  mapFeedback.hidden = !message;
  mapFeedback.textContent = message;
}

function renderMap(record) {
  const map = record?.installationMap;
  mapPanel.hidden = !record;
  mapAdmin.hidden = role.value !== 'admin';
  unityReferenceSummary.hidden = !developerToolsEnabled || !record?.unityScene;
  unityReferenceSummary.textContent = record?.unityScene ? `Unity 해설 기준 · ${record.unityScene.name} · ${record.unityScene.revision}` : '';
  teamMapUpload.hidden = !ariIntegration.installation;
  mapIntegrationStatus.hidden = Boolean(ariIntegration.installation);
  mapEmpty.hidden = Boolean(map);
  mapVersion.hidden = !map;
  mapDetails.hidden = !map;
  mapExport.hidden = !developerToolsEnabled || !map || Boolean(record?.unityScene);
  if (!map) return;

  mapVersion.textContent = record.installationMapSource === unitySceneSource && record.unityScene
    ? `${record.unityScene.name} · ${record.unityScene.revision}`
    : `${map.mapId} · v${map.revision}${isDemoMap(record) ? ' · 시연 형식' : ''}`;
  mapExport.textContent = '지도 파일 저장';
  const width = map.bounds.max.x - map.bounds.min.x;
  const depth = map.bounds.max.z - map.bounds.min.z;
  const partitions = map.walls.filter((wall) => wall.kind === 'partition').length;
  const description = `${width.toLocaleString('ko-KR')} × ${depth.toLocaleString('ko-KR')} m · 벽 ${map.walls.length - partitions} · 가벽 ${partitions} · 다이 ${map.plinths.length} · 설치 작품 ${map.exhibitPlacements.length}`;
  mapSummary.textContent = description;
  mapCanvas.setAttribute('aria-label', `설치 맵 평면도, ${description}`);
  const works = new Map((record.works ?? []).map((work) => [work.id, work]));
  const boundIds = new Map((record.planBindings ?? []).map(({ installationExhibitId, exhibitId }) => [installationExhibitId, exhibitId]));
  const coordinates = map.exhibitPlacements.map(({ exhibitId, position }, index) => {
    const item = document.createElement('li');
    const x = (map.origin.x + position.x).toLocaleString('ko-KR');
    const z = (map.origin.z + position.z).toLocaleString('ko-KR');
    const work = works.get(boundIds.get(exhibitId) ?? exhibitId);
    const label = work ? `${work.title} · ID ${work.id}` : `지도 ID ${exhibitId} · 연결된 전시 작품 없음`;
    item.textContent = `${index + 1}. ${label} · (${x}, ${z}) m`;
    return item;
  });
  mapExhibits.replaceChildren(...coordinates);
  const unplaced = works.size - map.exhibitPlacements.length;
  practiceMapNote.hidden = !record.practiceSlots;
  practiceMapNote.textContent = !works.size ? '전시에 작품을 등록하면 연습용 위치에 배치돼요.' :
    unplaced > 0 ? `연습용 위치는 ${record.practiceSlots?.length ?? 0}개예요. ${unplaced}점은 지도에 배치되지 않았어요.` :
      '등록한 작품을 연습용 위치에 배치했어요.';
}

function render() {
  const artist = role.value === 'artist';
  const record = selectedRecord();
  const editing = artist && (creating || record?.status === 'draft');
  newButton.hidden = !artist;
  form.hidden = !record && !creating;
  selectionHint.hidden = !form.hidden;
  selectionHint.textContent = artist ? '목록에서 전시를 선택하거나 새 전시를 등록하세요.' : '목록에서 검토할 전시를 선택하세요.';
  fields.disabled = !editing;
  saveButton.hidden = !editing;
  submitButton.hidden = !editing;
  approveButton.hidden = artist || record?.status !== 'submitted';
  returnButton.hidden = approveButton.hidden;
  recordStatus.hidden = !record;
  recordStatus.textContent = record ? statusLabels[record.status] : '';

  form.reset();
  form.elements.endDate.setCustomValidity('');
  for (const name of fieldNames) form.elements[name].value = record?.[name] ?? '';
  renderWorks(record?.works ?? [], editing);

  list.replaceChildren();
  const visibleRecords = records.filter((entry) => artist || entry.status !== 'draft');
  if (!visibleRecords.length) {
    const empty = document.createElement('li');
    empty.textContent = artist ? '등록된 전시가 없습니다.' : '검토 요청을 받은 전시가 없습니다.';
    list.append(empty);
  }
  for (const entry of visibleRecords) {
    const item = document.createElement('li');
    const button = document.createElement('button');
    const title = document.createElement('strong');
    const badge = document.createElement('span');
    const dates = document.createElement('small');
    button.type = 'button';
    button.setAttribute('aria-pressed', String(entry.id === selectedId));
    title.textContent = entry.title;
    badge.className = 'badge';
    badge.textContent = statusLabels[entry.status];
    dates.textContent = `${entry.startDate} ~ ${entry.endDate}`;
    button.append(title, badge, dates);
    button.addEventListener('click', () => select(entry.id));
    item.append(button);
    list.append(item);
  }
  renderMap(record);
  renderRoute(record);
  renderPlanning(record);
  redrawMap();
}

function select(id, newRecord = false) {
  selectedId = id;
  creating = newRecord;
  announce('');
  announceMap('');
  announceRoute('');
  announcePlanning('');
  render();
  if (creating) form.elements.title.focus();
}

async function persist(record, message, report = announce) {
  if (saving) return;
  saving = true;
  const wasSelected = selectedId;
  const previousRole = role.value;
  try {
    const index = records.findIndex((entry) => entry.id === record.id);
    const previous = records[index];
    const updated = await writeRecord({ ...practiceMapChanges(previous), ...record }, previous?.version ?? 0);
    if (index < 0) records.push(updated);
    else records[index] = updated;
    if (selectedId === wasSelected && role.value === previousRole) {
      select(updated.status === 'draft' && previousRole === 'admin' ? null : record.id);
      report(message);
    } else render();
    return updated;
  } catch (error) {
    report(error.message === 'Failed to fetch' ? '아리 앱 서버에 연결할 수 없습니다.' : error.message);
  } finally {
    saving = false;
  }
}

async function importMap(input, provider) {
  const file = input.files[0];
  const record = selectedRecord();
  if (!file || !provider || role.value !== 'admin' || !record || [mapFile, teamMapFile, unitySceneFile, normalizedMapFile].some((field) => field.disabled)) return;
  input.disabled = true;
  announceMap('설치 맵을 확인 중입니다.');
  try {
    const result = await provider.read(file);
    const snapshot = provider.id === unitySceneSource;
    const map = snapshot ? result.map : validateInstallationMap(result);
    if (selectedRecord()?.version !== record.version || selectedId !== record.id || role.value !== 'admin') return;
    const keepInstallation = snapshot && record.installationMap && record.installationMapSource !== unitySceneSource;
    const updated = { id: record.id, route: null, planningRequest: null, planningResult: null };
    if (!keepInstallation) {
      Object.assign(updated, { installationMap: map, installationMapSource: provider.id, planBindings: [], practiceSlots: null });
      Object.assign(updated, practiceMapChanges({ ...record, ...updated }));
    }
    if (snapshot) Object.assign(updated, { unityScene: result.scene, unityReferenceMap: map });
    const merged = planningWorkingRecord({ ...record, ...updated });
    if (merged.installationMap && merged.unityScene) {
      updated.unityScene = merged.unityScene;
      updated.planBindings = resolvePlanningBindings(merged).bindings;
    }
    const message = snapshot ? 'Unity 씬의 해설 기준을 연결했습니다.' : updated.practiceSlots ?
      `연습용 지도에 전시 작품 ${updated.installationMap.exhibitPlacements.length}점을 배치했어요.` : `설치 맵 ${map.mapId} v${map.revision}을 저장했습니다.`;
    await persist(updated, message, announceMap);
  } catch (error) {
    if (selectedId === record.id && role.value === 'admin') {
      const reason = error instanceof SyntaxError ? '파일에 유효한 JSON이 필요합니다.' : error.message;
      announceMap(`맵을 가져올 수 없습니다. ${reason}`);
    }
  } finally {
    input.value = '';
    input.disabled = false;
  }
}

mapFile.addEventListener('change', () => importMap(mapFile, demoInstallation));
teamMapFile.addEventListener('change', () => importMap(teamMapFile, ariIntegration.installation));
unitySceneFile.addEventListener('change', () => importMap(unitySceneFile, unitySceneInstallation));
normalizedMapFile.addEventListener('change', () => importMap(normalizedMapFile, normalizedInstallation));

mapExport.addEventListener('click', () => {
  const record = selectedRecord();
  const map = record?.installationMap;
  if (!map || record.unityScene || role.value !== 'admin') return;
  downloadJson(installationMapForUnity(record), `ari-${map.mapId}-v${map.revision}.json`);
});

function downloadJson(data, filename) {
  const json = JSON.stringify(data, null, 2);
  const url = URL.createObjectURL(new Blob([json], { type: 'application/json' }));
  const link = document.createElement('a');
  link.href = url;
  link.download = filename;
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

new ResizeObserver(redrawMap).observe(mapCanvas);

role.addEventListener('change', () => select(null));
newButton.addEventListener('click', () => select(null, true));
form.addEventListener('input', () => form.elements.endDate.setCustomValidity(''));
form.addEventListener('submit', (event) => {
  event.preventDefault();
  if (fields.disabled) return;
  const values = Object.fromEntries(new FormData(form));
  const title = values.title.trim();
  if (!title) {
    announce('전시명을 입력하세요.');
    form.elements.title.focus();
    return;
  }
  if (values.endDate < values.startDate) {
    form.elements.endDate.setCustomValidity('종료일은 시작일 이후여야 합니다.');
    form.elements.endDate.reportValidity();
    return;
  }
  const status = event.submitter?.dataset.next ?? 'draft';
  let works;
  try { works = readWorks(); }
  catch (error) { announce(error.message); return; }
  if (!works.length && status === 'submitted') { announce('관람 순서에 작품을 한 점 이상 추가하세요.'); return; }
  const routeWorkKeys = (items) => items.map(({ id, unityOrder }) => [id, unityOrder ?? null]);
  const previousOrder = routeWorkKeys(selectedRecord()?.works ?? []);
  const orderChanged = JSON.stringify(previousOrder) !== JSON.stringify(routeWorkKeys(works));
  const changes = {
    ...values,
    id: selectedId ?? String(crypto.getRandomValues(new BigUint64Array(1))[0]),
    title,
    feeWon: values.feeWon === '' ? null : Number(values.feeWon),
    status,
    works,
    ...(orderChanged ? { route: null, planningRequest: null, planningResult: null, planBindings: [] } : {}),
  };
  const previous = selectedRecord();
  const confirmed = (previous?.planBindings ?? []).filter((binding) => {
    const oldWork = previous.works?.find(({ id }) => id === binding.exhibitId);
    const newWork = works.find(({ id }) => id === binding.exhibitId);
    return newWork && oldWork?.unityOrder === newWork.unityOrder;
  });
  const practiceChanges = practiceMapChanges({ ...previous, ...changes });
  Object.assign(changes, practiceChanges);
  const merged = planningWorkingRecord({ ...previous, ...changes, planBindings: practiceChanges.planBindings ?? confirmed });
  if (merged.installationMap && merged.unityScene) {
    changes.unityScene = merged.unityScene;
    changes.planBindings = resolvePlanningBindings(merged).bindings;
  }
  persist(changes, status === 'submitted' ? '검토 요청을 저장했습니다.' : '전시 정보를 저장했습니다.');
});

approveButton.addEventListener('click', () => {
  const record = selectedRecord();
  if (role.value === 'admin' && record?.status === 'submitted') persist({ id: record.id, status: 'approved' }, '전시를 승인했습니다.');
});

returnButton.addEventListener('click', () => {
  const record = selectedRecord();
  if (role.value === 'admin' && record?.status === 'submitted') persist({ id: record.id, status: 'draft' }, '전시자 화면으로 수정 요청을 보냈습니다.');
});

loadRecords().then(render).catch(() => announce('전시 서버에 연결할 수 없습니다. server.py를 실행한 주소에서 앱을 여세요.'));

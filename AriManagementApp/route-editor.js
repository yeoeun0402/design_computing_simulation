'use strict';

const routePanel = document.querySelector('#route-panel');
const routeStatus = document.querySelector('#route-status');
const routeHint = document.querySelector('#route-hint');
const routeRows = document.querySelector('#route-rows');
const routeGenerate = document.querySelector('#route-generate');
const routeApplyAppOrder = document.querySelector('#route-apply-app-order');
const routeSave = document.querySelector('#route-save');
const routeApprove = document.querySelector('#route-approve');
const routeExport = document.querySelector('#route-export');
const routeFeedback = document.querySelector('#route-feedback');
let editStops = [];
let selectedStop = -1;

function announceRoute(message) {
  routeFeedback.hidden = !message;
  routeFeedback.textContent = message;
}

function redrawMap() {
  const record = selectedRecord();
  const result = currentPlanningResult(record);
  const segments = result && planningStopsMatch(editStops, result.stops) ? result.segments : [];
  if (record?.installationMap && !mapPanel.hidden) drawInstallationMap(mapCanvas, record.installationMap, editStops, selectedStop, segments);
}

function renderRoute(record) {
  const map = record?.installationMap;
  const admin = role.value === 'admin';
  const planned = currentPlanningResult(record);
  const snapshot = !planned && record?.installationMapSource === unitySceneSource ? record.unityScene : null;
  const editing = admin && developerToolsEnabled;
  const demo = isDemoMap(record);
  const provider = docentProvider(record);
  routePanel.hidden = !map;
  routeRows.replaceChildren();
  selectedStop = -1;
  const works = record?.works ?? [];
  let savedRoute = snapshot ? activeUnityOverrideRoute(record) : record?.route;
  if (savedRoute?.planningRequestId && savedRoute.planningRequestId !== planned?.requestId) savedRoute = null;
  const stops = planned ? (savedRoute?.stops ?? planned.stops) : snapshot ? unitySnapshotRows(savedRoute ?? snapshot, works) : savedRoute?.stops ?? [];
  editStops = stops.map((stop) => ({ ...stop }));
  mapCanvas.classList.remove('route-editing');
  routeStatus.textContent = { approved: '승인 완료', draft: '검토 중' }[savedRoute?.status] ?? (snapshot ? 'Unity에서 가져옴' : provider ? '생성 전' : 'Unity 연동 대기');
  routeGenerate.hidden = !editing || Boolean(snapshot) || Boolean(planned) || !provider;
  routeApplyAppOrder.hidden = !editing || !snapshot || !works.length;
  routeGenerate.textContent = demo ? '연습용 해설 위치 만들기' : '아리 해설 위치 불러오기';
  routeSave.hidden = !editing || !editStops.length;
  routeApprove.hidden = !editing || !editStops.length;
  routeExport.hidden = !editing || savedRoute?.status !== 'approved';
  routeExport.textContent = demo && !planned ? '연습용 동선 파일 저장' : '아리에 적용할 파일 저장';
  if (planned) routeHint.textContent = '지도에 아리의 이동 경로와 작품 앞 해설 위치를 표시했어요.';
  else if (snapshot) {
    const requested = works.map(unityWorkId);
    const matches = new Set(editStops.map(({ exhibitId }) => exhibitId));
    const mapped = requested.filter((id) => matches.has(id));
    const mappedIds = new Set(mapped);
    const unityOrder = editStops.filter(({ exhibitId }) => mappedIds.has(exhibitId)).map(({ exhibitId }) => exhibitId);
    const comparison = mapped.some((id, index) => id !== unityOrder[index]) ? ' 앱에 저장한 관람 순서와 다릅니다.' : '';
    const unmatched = requested.length - mapped.length;
    routeHint.textContent = (savedRoute ? '이 Unity 씬에 저장한 경로입니다.' : 'Unity 씬의 해설 위치와 방문 순서를 불러왔습니다.') + comparison +
      (unmatched ? ` Unity 번호와 연결되지 않은 앱 작품이 ${unmatched}점 있습니다.` : '');
  }
  else if (!provider && !editStops.length) routeHint.textContent = 'Unity의 작품별 해설 위치 연동을 기다리고 있습니다.';
  else if (demo) routeHint.textContent = '공통 거리 규칙을 쓰는 시연용 해설 위치입니다. 작품 행을 선택해 지도에서 위치를 바꿀 수 있습니다.';
  else routeHint.textContent = 'Unity에서 가져온 작품별 해설 위치와 방향입니다.';
  editStops.forEach((stop, index) => {
    const row = document.createElement('div');
    const name = document.createElement(editing ? 'button' : 'strong');
    row.className = 'route-row';
    const title = snapshot ? (stop.title ?? stop.exhibitId) : (works[index]?.title ?? stop.exhibitId);
    name.textContent = `${index + 1}. ${title}`;
    if (editing) {
      name.type = 'button';
      name.addEventListener('click', () => selectStop(index));
    }
    row.append(name);
    for (const [key, label] of [['x', 'x (m)'], ['z', 'z (m)'], ['yawDeg', '방향 (°)']]) {
      const field = document.createElement('input');
      field.type = 'number';
      field.step = 'any';
      field.value = stop[key];
      field.readOnly = !editing;
      field.dataset.coordinate = key;
      field.addEventListener('focus', () => { if (editing) selectStop(index); });
      field.addEventListener('input', () => {
        stop[key] = field.valueAsNumber;
        markRouteEdited();
        redrawMap();
      });
      row.append(workLabel(label, field));
    }
    routeRows.append(row);
  });
}

function markRouteEdited() {
  routeExport.hidden = true;
  routeStatus.textContent = currentPlanningResult(selectedRecord()) ? '다시 계산 필요' : '편집 중';
  renderPlanningAutomation(selectedRecord());
}

function selectStop(index) {
  selectedStop = index;
  [...routeRows.children].forEach((row, i) => row.firstElementChild.setAttribute('aria-pressed', String(i === index)));
  mapCanvas.classList.add('route-editing');
  redrawMap();
}

async function routeAction(status, generate = false) {
  const record = selectedRecord();
  const map = record?.installationMap;
  const works = record?.works ?? [];
  if (!map || role.value !== 'admin') return;
  const provider = docentProvider(record);
  try {
    if (generate && !provider) throw new Error('Unity 해설 위치 연동이 필요합니다.');
    const supplied = generate ? await provider.getStops({ record, map, works }) : editStops;
    const stops = Array.isArray(supplied) ? supplied.map((stop) => ({ ...stop })) : supplied;
    const planned = currentPlanningResult(record);
    if (planned) {
      validateStopShape(planningValidationMap(record.planningRequest.data), works, stops);
      if (status === 'approved') validatePlanningApproval(record, stops);
    }
    else if (record.installationMapSource === unitySceneSource && record.unityScene) validateUnityOverrides(record, stops);
    else {
      validateStopShape(map, works, stops);
      await provider?.validateStops?.(map, works, stops);
    }
    if (selectedRecord()?.id !== record.id || selectedRecord().version !== record.version || role.value !== 'admin') return;
    const route = { status, mapId: map.mapId, mapRevision: map.revision, stops };
    if (planned) route.planningRequestId = planned.requestId;
    else if (record.installationMapSource === unitySceneSource && record.unityScene) {
      route.sceneRevision = record.unityScene.revision;
      route.stops = stops.map(({ exhibitId, order, x, z, yawDeg }) => ({ exhibitId, order, x, z, yawDeg }));
    }
    return persist({ id: record.id, route }, status === 'approved' ? '경로를 승인했습니다.' : '해설 위치를 저장했습니다.', announceRoute);
  } catch (error) {
    announceRoute(error.message);
  }
}

routeGenerate.addEventListener('click', () => routeAction('draft', true));
routeApplyAppOrder.addEventListener('click', () => {
  const record = selectedRecord();
  if (!record?.unityScene || record.installationMapSource !== unitySceneSource || currentPlanningResult(record) || role.value !== 'admin') return;
  try {
    editStops = unityStopsInAppOrder(record.works ?? [], editStops);
    return routeAction('draft');
  } catch (error) { announceRoute(error.message); }
});
routeSave.addEventListener('click', () => routeAction('draft'));
routeApprove.addEventListener('click', () => routeAction('approved'));

mapRouteClick();
function mapRouteClick() {
  const canvas = document.querySelector('#map-preview');
  canvas.addEventListener('click', (event) => {
    const record = selectedRecord();
    const map = record?.installationMap;
    if (!map || !developerToolsEnabled || role.value !== 'admin' || selectedStop < 0) return;
    const bounds = canvas.getBoundingClientRect();
    const { pointAt } = installationMapProjection(canvas, map);
    const clicked = pointAt(event.clientX - bounds.left - canvas.clientLeft, event.clientY - bounds.top - canvas.clientTop);
    const point = { x: roundCoordinate(clicked.x), z: roundCoordinate(clicked.z) };
    const planned = currentPlanningResult(record);
    const error = !planned && isDemoMap(record) ? routePointError(map, point) : '';
    if (error) { announceRoute(error); return; }
    const stop = editStops[selectedStop];
    const placement = map.exhibitPlacements.find(({ exhibitId }) => exhibitId === stop.exhibitId);
    Object.assign(stop, point);
    if (!planned && isDemoMap(record) && placement) stop.yawDeg = faceExhibit(point, placement.position);
    for (const field of routeRows.children[selectedStop].querySelectorAll('[data-coordinate]')) field.value = stop[field.dataset.coordinate];
    markRouteEdited();
    announceRoute('해설 위치를 옮겼습니다. 저장하거나 승인하세요.');
    redrawMap();
  });
}

function unityExhibition(record, baseUrl) {
  const works = (record.works ?? []).map((work) => ({
    ...work,
    imageUrl: work.imageUrl ? new URL(work.imageUrl, baseUrl).href : '',
    videoUrl: work.videoUrl ? new URL(work.videoUrl, baseUrl).href : '',
  }));
  return {
    ...installationMapForUnity(record),
    exhibition: Object.fromEntries(['title', 'startDate', 'endDate', 'feeWon', 'hours', 'description'].map((key) => [key, record[key]])),
    works,
    route: record.route,
  };
}

routeExport.addEventListener('click', () => {
  const record = selectedRecord();
  if (record?.route?.status !== 'approved' || role.value !== 'admin') return;
  try {
    if (record.route.planningRequestId) downloadJson(approvedPlanningPackage(record, window.location.href), 'ari_plan_approved.json');
    else if (record.installationMapSource === unitySceneSource && record.unityScene) downloadJson(unityOverridePackage(record, window.location.href), 'ari_docent_overrides.json');
    else downloadJson(unityExhibition(record, window.location.href), `ari-exhibition-${record.id}.json`);
  } catch (error) { announceRoute(error.message); }
});

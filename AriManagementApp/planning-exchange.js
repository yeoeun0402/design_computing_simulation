'use strict';

function planningArtworkTitle(value) {
  return typeof value === 'string' ? value.normalize('NFKC').trim().replace(/\s+/g, ' ').toLocaleLowerCase('ko-KR') : '';
}

function resolvePlanningBindings(record) {
  const works = record.works ?? [];
  const placements = record.installationMap?.exhibitPlacements ?? [];
  const existing = new Map((record.planBindings ?? []).map((binding) => [binding.exhibitId, binding]));
  const unique = (items) => items.length === 1 ? items[0] : undefined;
  const bindings = works.map((work) => {
    const title = planningArtworkTitle(work.title);
    const saved = existing.get(work.id);
    const placement = placements.find(({ exhibitId }) => exhibitId === saved?.installationExhibitId)
      ?? placements.find(({ exhibitId }) => exhibitId === work.id)
      ?? unique(placements.filter((item) => item.appExhibitId === work.id))
      ?? (title ? unique(placements.filter((item) => planningArtworkTitle(item.title ?? item.titleKo) === title)) : undefined);
    return { exhibitId: work.id, installationExhibitId: placement?.exhibitId ?? '' };
  });
  const issues = bindings.flatMap((binding, index) => {
    const reasons = [];
    if (!binding.installationExhibitId) reasons.push('지도에서 이 작품을 찾지 못했어요.');
    if (binding.installationExhibitId && bindings.some((other, otherIndex) => otherIndex !== index && other.installationExhibitId === binding.installationExhibitId)) reasons.push('같은 지도 작품이 두 번 연결됐어요.');
    return reasons.length ? [{ index, exhibitId: binding.exhibitId, title: works[index].title, message: reasons.join(' ') }] : [];
  });
  return { bindings, issues };
}

function planningInputs(record, bindings = record.planBindings ?? []) {
  return {
    mapSource: record.installationMapSource ?? demoInstallation.id,
    map: record.installationMap,
    scene: record.unityScene ? { name: record.unityScene.name, revision: record.unityScene.revision } : null,
    bindings,
    exhibition: Object.fromEntries(['title', 'startDate', 'endDate', 'feeWon', 'hours', 'description'].map((key) => [key, record[key] ?? null])),
    works: record.works ?? [],
  };
}

function validatePlanningBindings(record, bindings) {
  if (!record.installationMap || !record.unityScene) throw new Error('설치 맵을 가져오고 Unity 동선 계산에 연결하세요.');
  if (!record.works?.length) throw new Error('먼저 전시에 작품과 관람 순서를 등록하세요.');
  const ids = new Set(record.installationMap.exhibitPlacements.map(({ exhibitId }) => exhibitId));
  const usedPlacements = new Set();
  if (bindings.length !== record.works.length) throw new Error('모든 작품에 설치 위치를 연결하세요.');
  bindings.forEach((binding, index) => {
    const work = record.works[index];
    if (binding.exhibitId !== work.id || !ids.has(binding.installationExhibitId)) {
      throw new Error(`${work.title || work.id}의 설치 위치를 확인하세요.`);
    }
    if (usedPlacements.has(binding.installationExhibitId)) throw new Error('같은 설치 위치를 두 작품에 연결할 수 없어요.');
    usedPlacements.add(binding.installationExhibitId);
  });
}

function missingPlanningFronts(record, bindings) {
  const placements = new Map((record.installationMap?.exhibitPlacements ?? []).map((placement) => [placement.exhibitId, placement]));
  return bindings.filter(({ installationExhibitId }) => {
    const placement = placements.get(installationExhibitId);
    return placement && (placement.hasYaw === false || !Number.isFinite(placement.yawDeg));
  }).map(({ exhibitId }) => record.works?.find(({ id }) => id === exhibitId)?.title || exhibitId);
}

function validatePlanningFronts(record, bindings) {
  const missing = missingPlanningFronts(record, bindings);
  if (missing.length) throw new Error(`설치 지도에 작품 정면 방향이 빠져 있어요. ${missing.join(', ')}. 설치팀 지도에 작품이 바라보는 방향을 포함해 주세요.`);
}

function buildPlanningRequest(record, bindings, requestId, proposedStops = []) {
  validatePlanningBindings(record, bindings);
  validatePlanningFronts(record, bindings);
  const inputs = planningInputs(record, bindings);
  const { map, scene, works, exhibition, mapSource } = inputs;
  const stops = proposedStops.map(({ exhibitId, x, z, yawDeg }) => ({ exhibitId, x, z, yawDeg }));
  if (stops.length) validateStopShape(map, works.map((work, index) => ({ id: bindings[index].installationExhibitId })),
    stops.map((stop, index) => ({ ...stop, exhibitId: bindings[index]?.installationExhibitId })));
  if (stops.some((stop, index) => stop.exhibitId !== works[index]?.id)) throw new Error('편집 중인 작품의 순서가 바뀌었습니다.');
  const data = {
    format: 'ari-exhibition-plan-request-v1', requestId, exhibitionId: record.id,
    mapSource,
    map: { ...map, exhibitPlacements: map.exhibitPlacements.map((placement) => ({ ...placement,
      hasYaw: placement.hasYaw !== false && Number.isFinite(placement.yawDeg), yawDeg: placement.yawDeg ?? 0,
    })) },
    referenceScene: scene, exhibition, works,
    bindings, visitOrder: works.map(({ id }) => id),
    placementOrientation: 'installation-front-required',
    proposedStops: stops,
  };
  return { data, inputState: JSON.stringify(inputs) };
}

function currentPlanningRequest(record) {
  const request = record?.planningRequest;
  if (!request || request.inputState !== JSON.stringify(planningInputs(record))) return null;
  return request;
}

function planningValidationMap(request) {
  return { ...request.map, exhibitPlacements: request.bindings.map(({ exhibitId }) => ({ exhibitId })) };
}

function planningStopsMatch(stops, verified) {
  return stops.length === verified.length && stops.every((stop, index) => stop.exhibitId === verified[index].exhibitId &&
    ['x', 'z', 'yawDeg'].every((key) => Number.isFinite(stop[key]) && Math.abs(stop[key] - verified[index][key]) <= 0.001));
}

function readPlanningResult(record, payload) {
  const request = currentPlanningRequest(record);
  if (!request) throw new Error('맵·작품·연결 정보가 바뀌었습니다. 경로 계산 요청을 다시 내보내세요.');
  const { data } = request;
  if (payload?.format !== 'ari-exhibition-plan-result-v1' || payload.requestId !== data.requestId || payload.exhibitionId !== record.id ||
      payload.mapId !== data.map.mapId || payload.mapRevision !== data.map.revision ||
      payload.referenceSceneRevision !== data.referenceScene.revision) throw new Error('이 전시의 최신 맵·씬·계산 요청에 대한 결과 파일이 필요합니다.');
  if (payload.scene?.name !== data.referenceScene.name || typeof payload.scene?.revision !== 'string' || !payload.scene.revision.trim()) {
    throw new Error('새 설치 배치를 적용한 Unity 씬 이름과 배치 버전이 필요합니다.');
  }
  validateStopShape(planningValidationMap(data), data.works.map(({ id }) => ({ id })), payload.stops);
  const { min, max } = data.map.bounds;
  if (!Array.isArray(payload.segments) || payload.segments.length !== payload.stops.length + 1) throw new Error('집결→작품별 해설 위치→퇴장의 구간별 이동 경로가 필요합니다.');
  payload.stops.forEach((stop, index) => {
    if ((stop.unityOrder ?? 0) !== (data.bindings[index].unityOrder ?? 0)) throw new Error(`${stop.exhibitId}의 참조 정보가 계산 요청과 달라요.`);
    if (stop.stopCellBlocked !== undefined && typeof stop.stopCellBlocked !== 'boolean') throw new Error(`${stop.exhibitId}의 목표 격자 상태를 확인하세요.`);
  });
  if (data.proposedStops.length && data.proposedStops.some((stop, index) =>
    ['x', 'z', 'yawDeg'].some((key) => Math.abs(stop[key] - payload.stops[index][key]) > 0.001))) {
    throw new Error('전시장 관리자가 요청한 해설 위치와 결과가 다릅니다. Unity에서 승인 요청 좌표를 확인하세요.');
  }
  payload.segments.forEach((segment, index) => {
    const from = index === 0 ? 'gathering' : data.visitOrder[index - 1];
    const to = index === data.visitOrder.length ? 'exit' : data.visitOrder[index];
    if (segment?.from !== from || segment?.to !== to || typeof segment.reachable !== 'boolean') throw new Error(`${index + 1}번 이동 구간의 연결 정보를 확인하세요.`);
    if (!Array.isArray(segment.points) || (segment.reachable && segment.points.length < 2) || segment.points.some((point) =>
      !point || !Number.isFinite(point.x) || !Number.isFinite(point.z) || point.x < min.x || point.x > max.x || point.z < min.z || point.z > max.z)) {
      throw new Error(`${index + 1}번 이동 구간의 좌표를 확인하세요.`);
    }
  });
  return structuredClone(payload);
}

function currentPlanningResult(record) {
  const request = currentPlanningRequest(record);
  return request && record.planningResult?.requestId === request.data.requestId ? record.planningResult : null;
}

function validatePlanningApproval(record, stops) {
  const result = currentPlanningResult(record);
  if (!result) throw new Error('Unity에서 현재 맵과 관람 순서로 계산한 결과를 가져오세요.');
  validatePlanningFronts(record, record.planningRequest.data.bindings);
  const blocked = result.stops.filter(({ stopCellBlocked }) => stopCellBlocked).map(({ exhibitId }) =>
    record.works.find(({ id }) => id === exhibitId)?.title ?? exhibitId);
  if (blocked.length) throw new Error(`로봇이 설 공간이 부족해요. ${blocked.join(', ')}의 해설 위치를 옮긴 뒤 다시 계산하세요.`);
  if (result.segments.some(({ reachable }) => !reachable)) throw new Error('도달할 수 없는 이동 구간이 있습니다. 설치 배치나 해설 위치를 검토하세요.');
  if (!planningStopsMatch(stops, result.stops)) {
    throw new Error('해설 위치를 수정했습니다. 수정 위치로 Unity 계산 요청을 내보내고 새 결과를 가져오세요.');
  }
  return result;
}

function approvedPlanningPackage(record, baseUrl) {
  if (record.route?.status !== 'approved' || record.route.planningRequestId !== record.planningRequest?.data.requestId) throw new Error('현재 계산 결과를 먼저 승인하세요.');
  const result = validatePlanningApproval(record, record.route.stops);
  const request = structuredClone(record.planningRequest.data);
  request.works = request.works.map((work) => ({ ...work,
    imageUrl: work.imageUrl ? new URL(work.imageUrl, baseUrl).href : '',
    videoUrl: work.videoUrl ? new URL(work.videoUrl, baseUrl).href : '',
  }));
  return { format: 'ari-exhibition-plan-approved-v1', exhibitionId: record.id, request, result };
}

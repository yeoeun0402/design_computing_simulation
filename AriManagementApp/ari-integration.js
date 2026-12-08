'use strict';

// The installation team's transport and Unity's per-exhibit rules are integration points.
const ariIntegration = {
  installation: null,
  docent: null,
};

async function readMapJson(file) {
  return JSON.parse((await file.text()).replace(/^\uFEFF/, ''));
}

const demoInstallation = { id: 'demo-json-v1', read: readMapJson };
const normalizedInstallation = { id: 'installation-normalized-v1', read: readMapJson };

const unitySceneSource = 'unity-scene-v1';
const unitySceneInstallation = {
  id: unitySceneSource,
  async read(file) { return readUnitySceneSnapshot(await readMapJson(file)); },
};

function readUnitySceneSnapshot(payload) {
  if (payload?.format !== 'ari-unity-scene-v1' || typeof payload.scene?.name !== 'string' || !payload.scene.name.trim()) {
    throw new Error('ari-unity-scene-v1 형식과 Unity 씬 이름이 필요합니다.');
  }
  if (typeof payload.scene.revision !== 'string' || !payload.scene.revision.trim()) {
    throw new Error('Unity 씬의 배치 버전을 입력하세요.');
  }
  const map = validateInstallationMap(payload.map);
  if (!Array.isArray(payload.stops) || !payload.stops.length) throw new Error('Unity에서 계산한 해설 위치가 필요합니다.');
  const artworkIds = new Set(map.exhibitPlacements.map(({ exhibitId }) => exhibitId));
  const orders = new Set();
  const stops = payload.stops.map((stop) => {
    if (!Number.isSafeInteger(stop?.order) || stop.order < 1 || orders.has(stop.order)) {
      throw new Error('Unity 작품 번호(order)는 중복 없는 양의 정수여야 합니다.');
    }
    const nativeId = `ex-${stop.order}`;
    if (!artworkIds.has(nativeId)) throw new Error(`설치 위치가 빠졌습니다. ${nativeId}`);
    if (![stop.x, stop.z, stop.yawDeg].every(Number.isFinite)) throw new Error(`${nativeId}의 Unity 월드 좌표와 방향을 확인하세요.`);
    const x = stop.x - map.origin.x;
    const z = stop.z - map.origin.z;
    const { min, max } = map.bounds;
    if (x < min.x || x > max.x || z < min.z || z > max.z) throw new Error(`${nativeId}의 해설 위치가 맵 경계 밖에 있습니다.`);
    const heading = stop.yawDeg % 360;
    const yawDeg = heading < 0 ? heading + 360 : heading;
    const tourRank = Number.isFinite(stop.tourRank) && stop.tourRank > 0 ? stop.tourRank : stop.order;
    orders.add(stop.order);
    return { ...stop, exhibitId: nativeId, x, z, yawDeg, tourRank };
  });
  stops.sort((a, b) => a.tourRank - b.tourRank || a.order - b.order);
  return { map, scene: { name: payload.scene.name, revision: payload.scene.revision, stops } };
}

function unitySnapshotRows(scene, works) {
  const titleByNativeId = new Map(works.map((work) => [unityWorkId(work), work.title]));
  return scene.stops.map((stop) => ({ ...stop, title: titleByNativeId.get(stop.exhibitId) }));
}

function unityWorkId({ id, unityOrder }) {
  return unityOrder ? `ex-${unityOrder}` : id;
}

function unityStopsInAppOrder(works, stops) {
  const byId = new Map(stops.map((stop) => [stop.exhibitId, stop]));
  const order = works.map(unityWorkId);
  if (new Set(order).size !== byId.size || order.length !== stops.length || !order.every((id) => byId.has(id))) {
    throw new Error('앱 관람 순서를 쓰려면 씬의 모든 작품에 Unity 작품 번호를 한 번씩 연결하세요.');
  }
  return order.map((id) => byId.get(id));
}

function validateUnityOverrides(record, stops) {
  const originals = new Map(record.unityScene.stops.map((stop) => [stop.exhibitId, stop.order]));
  if (!Array.isArray(stops) || stops.length !== originals.size || new Set(stops.map((stop) => stop.exhibitId)).size !== originals.size ||
      !stops.every((stop) => originals.has(stop.exhibitId) && originals.get(stop.exhibitId) === stop.order)) {
    throw new Error('해설 위치는 현재 Unity 씬의 모든 작품과 일치해야 합니다.');
  }
  validateStopShape(record.installationMap, stops.map(({ exhibitId }) => ({ id: exhibitId })), stops);
}

function activeUnityOverrideRoute(record) {
  const { unityScene, installationMap, route } = record;
  if (!unityScene || !installationMap || route?.sceneRevision !== unityScene.revision ||
      route.mapId !== installationMap.mapId || route.mapRevision !== installationMap.revision) return null;
  return route;
}

function unityOverridePackage(record, baseUrl) {
  const route = activeUnityOverrideRoute(record);
  if (route?.status !== 'approved') throw new Error('현재 Unity 씬에서 승인한 경로가 필요합니다.');
  validateUnityOverrides(record, route.stops);
  const { origin } = record.installationMap;
  const works = new Map((record.works ?? []).map((work) => [unityWorkId(work), work]));
  return {
    format: 'ari-unity-docent-overrides-v1',
    exhibitionId: record.id,
    scene: { name: record.unityScene.name, revision: record.unityScene.revision },
    stops: route.stops.map(({ exhibitId, order, x, z, yawDeg }) => ({
      exhibitId, order, x: x + origin.x, z: z + origin.z, yawDeg,
    })),
    works: route.stops.flatMap(({ exhibitId, order }) => {
      const work = works.get(exhibitId);
      if (!work) return [];
      return [{
        id: exhibitId, order, title: work.title, artist: work.artist, year: work.year,
        description: work.description, touchText: work.touchText,
        imageUrl: work.imageUrl ? new URL(work.imageUrl, baseUrl).href : '',
        videoUrl: work.videoUrl ? new URL(work.videoUrl, baseUrl).href : '',
      }];
    }),
  };
}

function isDemoMap(record) {
  // Older app versions only had the demonstration importer.
  return !record?.installationMapSource || record.installationMapSource === demoInstallation.id;
}

function practiceMapChanges(record) {
  const map = record?.installationMap;
  if (map?.mapId !== 'gallery-demo' || !isDemoMap(record)) return {};

  const slots = record.practiceSlots ?? map.exhibitPlacements.map((placement) => ({ placement, workId: placement.exhibitId }));
  const workIds = (record.works ?? []).map(({ id }) => id);
  const registered = new Set(workIds);
  const assigned = new Set(slots.map(({ workId }) => workId));
  const waiting = workIds.filter((id) => !assigned.has(id));
  const practiceSlots = slots.map(({ placement, workId }) => ({
    placement, workId: registered.has(workId) ? workId : (waiting.shift() ?? null),
  }));
  const exhibitPlacements = practiceSlots.flatMap(({ placement, workId }) => workId ? [{ ...placement, exhibitId: workId }] : []);
  const changed = exhibitPlacements.length !== map.exhibitPlacements.length ||
    exhibitPlacements.some(({ exhibitId }, index) => exhibitId !== map.exhibitPlacements[index].exhibitId);

  return {
    practiceSlots,
    ...(changed ? {
      installationMap: { ...map, exhibitPlacements },
      route: null, planBindings: [], planningRequest: null, planningResult: null, planningJob: null, appliedPlan: null,
    } : {}),
  };
}

function docentProvider(record) {
  if (!isDemoMap(record)) return ariIntegration.docent;
  return { getStops: ({ map, works }) => generateDocentStops(map, works), validateStops: validateDocentStops };
}

function validateStopShape(map, works, stops) {
  if (!Array.isArray(stops) || !works.length || stops.length !== works.length) throw new Error('모든 작품의 해설 위치가 필요합니다.');
  const { min, max } = map.bounds;
  const placements = new Set(map.exhibitPlacements.map(({ exhibitId }) => exhibitId));
  stops.forEach((stop, index) => {
    if (stop?.exhibitId !== works[index].id || !placements.has(stop.exhibitId)) throw new Error('작품 ID 또는 관람 순서를 확인하세요.');
    const { exhibitId, x, z, yawDeg } = stop;
    if (![x, z, yawDeg].every(Number.isFinite) || x < min.x || x > max.x || z < min.z || z > max.z || yawDeg < 0 || yawDeg >= 360) {
      throw new Error(`${exhibitId}의 해설 좌표 또는 방향을 확인하세요.`);
    }
  });
}

'use strict';

const robotClearanceM = 0.55;

function segmentDistance(point, from, to) {
  const x = to.x - from.x;
  const z = to.z - from.z;
  const lengthSquared = x * x + z * z;
  const t = lengthSquared ? Math.max(0, Math.min(1, ((point.x - from.x) * x + (point.z - from.z) * z) / lengthSquared)) : 0;
  return Math.hypot(point.x - from.x - t * x, point.z - from.z - t * z);
}

function polygonContains(point, polygon) {
  let inside = false;
  for (let index = 0, last = polygon.length - 1; index < polygon.length; last = index++) {
    const a = polygon[last];
    const b = polygon[index];
    if ((a.z > point.z) !== (b.z > point.z) && point.x < (b.x - a.x) * (point.z - a.z) / (b.z - a.z) + a.x) inside = !inside;
  }
  return inside;
}

function segmentGap(a, b, c, d) {
  if (mapSegmentsIntersect(a, b, c, d)) return 0;
  return Math.min(segmentDistance(a, c, d), segmentDistance(b, c, d), segmentDistance(c, a, b), segmentDistance(d, a, b));
}

function canFaceWork(map, point, target) {
  const beforeWork = { x: point.x + 0.95 * (target.x - point.x), z: point.z + 0.95 * (target.z - point.z) };
  if (map.walls.some(({ from, to, thickness }) => segmentGap(point, beforeWork, from, to) < thickness / 2)) return false;
  const obstructions = [...map.noGoZones, ...map.plinths.filter(({ footprint }) => !polygonContains(target, footprint))];
  return !obstructions.some(({ footprint }) => mapEdges(footprint).some(([a, b]) => mapSegmentsIntersect(point, beforeWork, a, b)));
}

function routePointError(map, point) {
  if (!Number.isFinite(point.x) || !Number.isFinite(point.z)) return 'x와 z를 숫자로 입력하세요.';
  const { min, max } = map.bounds;
  if (point.x < min.x + robotClearanceM || point.x > max.x - robotClearanceM ||
    point.z < min.z + robotClearanceM || point.z > max.z - robotClearanceM) return '전시장 경계에서 0.55 m 이상 떨어져야 합니다.';
  const wall = map.walls.find(({ from, to, thickness }) => segmentDistance(point, from, to) < thickness / 2 + robotClearanceM);
  if (wall) return `벽 또는 가벽 ${wall.id}에 너무 가깝습니다.`;
  for (const { id, footprint } of [...map.noGoZones, ...map.plinths]) {
    if (polygonContains(point, footprint) || footprint.some((vertex, index) =>
      segmentDistance(point, vertex, footprint[(index + 1) % footprint.length]) < robotClearanceM)) {
      return `다이 또는 진입 금지 구역 ${id}에 너무 가깝습니다.`;
    }
  }
  return '';
}

function roundCoordinate(value) { return Math.round(value * 1000) / 1000; }

function faceExhibit(point, target) {
  return roundCoordinate((Math.atan2(target.x - point.x, target.z - point.z) * 180 / Math.PI + 360) % 360) % 360;
}

function assignedPlacements(map, works) {
  return new Map(map.exhibitPlacements.filter(({ exhibitId }) => works.some(({ id }) => id === exhibitId))
    .map(({ exhibitId, position }) => [exhibitId, position]));
}

function generateDocentStops(map, works) {
  if (!works.length) throw new Error('전시에 작품을 등록하고 관람 순서를 정하세요.');
  const placements = assignedPlacements(map, works);
  const missing = works.filter(({ id }) => !placements.has(id)).map(({ id }) => id);
  if (missing.length) throw new Error(`설치 맵에서 작품 ID를 찾을 수 없습니다. ${missing.join(', ')}`);
  let previous = map.gatheringPoints[0]?.position ?? map.docks[0]?.position ?? map.bounds.min;
  return works.map(({ id }) => {
    const target = placements.get(id);
    const candidates = [];
    for (const distance of [1.5, 2, 2.5, 3, 4]) {
      for (let direction = 0; direction < 24; direction++) {
        const angle = direction * Math.PI / 12;
        const point = { x: roundCoordinate(target.x + distance * Math.sin(angle)), z: roundCoordinate(target.z + distance * Math.cos(angle)) };
        if (routePointError(map, point)) continue;
        if (canFaceWork(map, point, target)) candidates.push(point);
      }
      if (candidates.length) break;
    }
    if (!candidates.length) throw new Error(`${id} 앞에 해설 위치를 찾을 수 없습니다. 설치 맵과 작품 위치를 확인하세요.`);
    candidates.sort((a, b) => Math.hypot(a.x - previous.x, a.z - previous.z) - Math.hypot(b.x - previous.x, b.z - previous.z));
    const point = candidates[0];
    previous = point;
    return { exhibitId: id, ...point, yawDeg: faceExhibit(point, target) };
  });
}

function validateDocentStops(map, works, stops) {
  if (!works.length || stops.length !== works.length) throw new Error('모든 작품의 해설 위치를 생성하세요.');
  const placements = assignedPlacements(map, works);
  stops.forEach((stop, index) => {
    if (stop.exhibitId !== works[index].id || !placements.has(stop.exhibitId)) throw new Error('작품 순서 또는 설치 맵이 바뀌었습니다. 해설 위치를 다시 생성하세요.');
    const issue = routePointError(map, stop);
    if (issue) throw new Error(`${stop.exhibitId} · ${issue}`);
    if (!canFaceWork(map, stop, placements.get(stop.exhibitId))) throw new Error(`${stop.exhibitId} · 해설 위치와 작품 사이에 장애물이 있습니다.`);
    if (!Number.isFinite(stop.yawDeg) || stop.yawDeg < 0 || stop.yawDeg >= 360) throw new Error(`${stop.exhibitId} · 방향은 0° 이상 360° 미만으로 입력하세요.`);
  });
}

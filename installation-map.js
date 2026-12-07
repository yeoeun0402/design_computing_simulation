'use strict';

function mapEdges(vertices) {
  return vertices.map((point, index) => [point, vertices[(index + 1) % vertices.length]]);
}

function mapOrientation(a, b, c) {
  return (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x);
}

function mapSegmentsIntersect(a, b, c, d) {
  if (Math.max(a.x, b.x) < Math.min(c.x, d.x) || Math.max(c.x, d.x) < Math.min(a.x, b.x) ||
      Math.max(a.z, b.z) < Math.min(c.z, d.z) || Math.max(c.z, d.z) < Math.min(a.z, b.z)) return false;
  return Math.sign(mapOrientation(a, b, c)) * Math.sign(mapOrientation(a, b, d)) <= 0 &&
         Math.sign(mapOrientation(c, d, a)) * Math.sign(mapOrientation(c, d, b)) <= 0;
}

function validateInstallationMap(map) {
  function requireMapValue(valid, path, message) {
    if (!valid) throw new Error(`${path} — ${message}`);
  }

  const isObject = (value) => value !== null && typeof value === 'object' && !Array.isArray(value);
  const isPoint = (point) => isObject(point) && Number.isFinite(point.x) && Number.isFinite(point.z);
  const isId = (value) => typeof value === 'string' && /^[A-Za-z0-9][A-Za-z0-9_-]{0,63}$/.test(value);
  requireMapValue(isObject(map), '맵', 'JSON 객체를 입력하세요.');
  requireMapValue(map.schemaVersion === 1, 'schemaVersion', '버전 1 형식을 사용하세요.');
  requireMapValue(isId(map.mapId), 'mapId', '영문·숫자·하이픈·밑줄로 맵 ID를 입력하세요.');
  requireMapValue(Number.isSafeInteger(map.revision) && map.revision >= 1, 'revision', '1 이상의 정수를 입력하세요.');
  requireMapValue(map.units === 'm' && map.axes === 'unity-xz', '좌표계', 'units는 m, axes는 unity-xz여야 합니다.');
  requireMapValue(isPoint(map.origin), 'origin', 'Unity 기준 원점의 x와 z를 입력하세요.');

  const { min, max } = map.bounds ?? {};
  requireMapValue(isPoint(min) && isPoint(max) && min.x < max.x && min.z < max.z &&
    Number.isFinite(max.x - min.x) && Number.isFinite(max.z - min.z), 'bounds', '유효한 최소·최대 경계 좌표를 입력하세요.');

  function checkPosition(point, path) {
    requireMapValue(isPoint(point), path, 'x와 z 좌표를 숫자로 입력하세요.');
    requireMapValue(point.x >= min.x && point.x <= max.x && point.z >= min.z && point.z <= max.z, path, '맵 경계 안에 있어야 합니다.');
    requireMapValue(Number.isFinite(map.origin.x + point.x) && Number.isFinite(map.origin.z + point.z), path, 'Unity의 절대 좌표가 유효해야 합니다.');
  }

  function checkSegment(entry, path) {
    checkPosition(entry.from, `${path}.from`);
    checkPosition(entry.to, `${path}.to`);
    requireMapValue(entry.from.x !== entry.to.x || entry.from.z !== entry.to.z, path, '시작점과 끝점이 달라야 합니다.');
  }

  function checkPolygon(entry, path) {
    let { footprint } = entry;
    requireMapValue(Array.isArray(footprint) && footprint.length >= 3, `${path}.footprint`, '꼭짓점이 세 개 이상이어야 합니다.');
    footprint.forEach((point, index) => checkPosition(point, `${path}.footprint[${index}]`));
    const first = footprint[0];
    const last = footprint[footprint.length - 1];
    if (first.x === last.x && first.z === last.z) footprint = footprint.slice(0, -1);
    requireMapValue(footprint.length >= 3, `${path}.footprint`, '서로 다른 꼭짓점이 세 개 이상 필요합니다.');
    let twiceArea = 0;
    for (let index = 1; index < footprint.length - 1; index++) {
      const a = footprint[index];
      const b = footprint[index + 1];
      twiceArea += (a.x - first.x) * (b.z - first.z) - (a.z - first.z) * (b.x - first.x);
    }
    requireMapValue(Number.isFinite(twiceArea) && twiceArea !== 0, `${path}.footprint`, '면적이 있는 바닥 영역을 입력하세요.');
    const edges = mapEdges(footprint);
    edges.forEach(([a, b], index) => {
      requireMapValue(a.x !== b.x || a.z !== b.z, `${path}.footprint`, '같은 꼭짓점을 연속으로 사용할 수 없습니다.');
      for (let other = index + 2; other < edges.length; other++) {
        if (index === 0 && other === edges.length - 1) continue;
        requireMapValue(!mapSegmentsIntersect(a, b, ...edges[other]), `${path}.footprint`, '바닥 영역의 변이 서로 교차합니다.');
      }
    });
    return { ...entry, footprint };
  }

  function checkList(key, idKey, checkEntry, required = false) {
    const entries = !required && map[key] === undefined ? [] : map[key];
    requireMapValue(Array.isArray(entries), key, '목록을 배열로 입력하세요.');
    const ids = new Set();
    return entries.map((entry, index) => {
      const path = `${key}[${index}]`;
      requireMapValue(isObject(entry) && isId(entry[idKey]), `${path}.${idKey}`, '유효한 ID를 입력하세요.');
      requireMapValue(!ids.has(entry[idKey]), `${path}.${idKey}`, '같은 목록에 중복된 ID가 있습니다.');
      ids.add(entry[idKey]);
      return checkEntry(entry, path) ?? entry;
    });
  }

  return {
    ...map,
    walls: checkList('walls', 'id', (wall, path) => {
      checkSegment(wall, path);
      requireMapValue(wall.kind === 'wall' || wall.kind === 'partition', `${path}.kind`, 'wall(벽) 또는 partition(가벽)을 사용하세요.');
      requireMapValue(Number.isFinite(wall.thickness) && wall.thickness > 0, `${path}.thickness`, '두께는 0보다 큰 미터 값이어야 합니다.');
    }, true),
    plinths: checkList('plinths', 'id', checkPolygon, true),
    exhibitPlacements: checkList('exhibitPlacements', 'exhibitId', (entry, path) => {
      checkPosition(entry.position, `${path}.position`);
      requireMapValue(entry.yawDeg === undefined || Number.isFinite(entry.yawDeg), `${path}.yawDeg`, '작품 정면 방향은 도 단위 숫자여야 합니다.');
      requireMapValue(entry.hasYaw === undefined || typeof entry.hasYaw === 'boolean', `${path}.hasYaw`, '방향 정보의 유무는 true 또는 false여야 합니다.');
    }, true),
    doors: checkList('doors', 'id', checkSegment),
    noGoZones: checkList('noGoZones', 'id', checkPolygon),
    docks: checkList('docks', 'id', (entry, path) => {
      checkPosition(entry.position, `${path}.position`);
      requireMapValue(Number.isFinite(entry.yawDeg), `${path}.yawDeg`, '도크 방향을 도 단위로 입력하세요.');
    }),
    gatheringPoints: checkList('gatheringPoints', 'id', (entry, path) => checkPosition(entry.position, `${path}.position`)),
  };
}

function installationMapForUnity(exhibition) {
  return {
    schemaVersion: 1,
    exhibitionId: exhibition.id,
    mapSource: exhibition.installationMapSource ?? demoInstallation.id,
    map: exhibition.installationMap,
  };
}

function installationMapProjection(canvas, map) {
  const width = canvas.clientWidth;
  const height = canvas.clientHeight;
  const { min, max } = map.bounds;
  const depth = max.z - min.z;
  const span = max.x - min.x;
  const scale = Math.min((width - 32) / span, (height - 32) / depth);
  const left = (width - span * scale) / 2;
  const top = (height - depth * scale) / 2;
  const x = (point) => left + (point.x - min.x) * scale;
  const y = (point) => top + (max.z - point.z) * scale;
  const pointAt = (xPx, yPx) => ({ x: min.x + (xPx - left) / scale, z: max.z - (yPx - top) / scale });
  return { span, depth, scale, left, top, x, y, pointAt };
}

function drawInstallationMap(canvas, map, stops = [], selectedStop = -1, segments = []) {
  const width = canvas.clientWidth;
  const height = canvas.clientHeight;
  if (width <= 32 || height <= 32) return;
  const ratio = window.devicePixelRatio || 1;
  canvas.width = Math.round(width * ratio);
  canvas.height = Math.round(height * ratio);
  const ctx = canvas.getContext('2d');
  ctx.scale(ratio, ratio);
  const { span, depth, scale, left, top, x, y } = installationMapProjection(canvas, map);

  function trace(points) {
    ctx.beginPath();
    ctx.moveTo(x(points[0]), y(points[0]));
    for (const point of points.slice(1)) ctx.lineTo(x(point), y(point));
  }

  function polygon(footprint, fill, outline) {
    trace(footprint);
    ctx.closePath();
    ctx.fillStyle = fill;
    ctx.fill();
    ctx.strokeStyle = outline;
    ctx.lineWidth = 1;
    ctx.stroke();
  }

  function segment(from, to, color, thickness) {
    trace([from, to]);
    ctx.strokeStyle = color;
    ctx.lineWidth = thickness;
    ctx.stroke();
  }

  function point(position, label, color) {
    ctx.beginPath();
    ctx.arc(x(position), y(position), 7, 0, 2 * Math.PI);
    ctx.fillStyle = color;
    ctx.fill();
    ctx.fillStyle = '#fff';
    ctx.font = 'bold 9px sans-serif';
    ctx.textAlign = 'center';
    ctx.textBaseline = 'middle';
    ctx.fillText(label, x(position), y(position));
  }

  ctx.fillStyle = '#fff';
  ctx.fillRect(left, top, span * scale, depth * scale);
  ctx.strokeStyle = '#a6b8b2';
  ctx.strokeRect(left, top, span * scale, depth * scale);
  for (const { footprint } of map.noGoZones) polygon(footprint, '#f6dade', '#ac4b54');
  for (const { footprint } of map.plinths) polygon(footprint, '#e9d8b9', '#947044');
  ctx.setLineDash([4, 3]);
  for (const { from, to } of map.doors) segment(from, to, '#589892', 2);
  ctx.setLineDash([]);
  for (const { kind, from, to, thickness } of map.walls) {
    segment(from, to, kind === 'wall' ? '#243a39' : '#685786', Math.max(1.5, thickness * scale));
  }
  for (const route of segments) {
    if (route.points.length < 2) continue;
    trace(route.points);
    ctx.strokeStyle = route.reachable ? '#366da5' : '#ac4b54';
    ctx.lineWidth = 2;
    ctx.setLineDash([5, 3]);
    ctx.stroke();
  }
  ctx.setLineDash([]);
  for (const { position } of map.docks) point(position, 'D', '#315e99');
  for (const { position } of map.gatheringPoints) point(position, 'G', '#315e99');
  map.exhibitPlacements.forEach(({ position }, index) => point(position, String(index + 1), '#146459'));
  stops.forEach((stop, index) => {
    if (!Number.isFinite(stop.x) || !Number.isFinite(stop.z)) return;
    const color = index === selectedStop ? '#79340b' : '#a44717';
    if (Number.isFinite(stop.yawDeg)) {
      const angle = stop.yawDeg * Math.PI / 180;
      segment(stop, { x: stop.x + Math.sin(angle) * 15 / scale, z: stop.z + Math.cos(angle) * 15 / scale }, color, 2);
    }
    point(stop, String(index + 1), color);
  });
}

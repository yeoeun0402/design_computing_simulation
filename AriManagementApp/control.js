'use strict';

const commandPeriodMs = 100;
const commandTimeoutMs = 250;
const robots = {
  ARI_1: { x: 25.5, z: 19.5, yaw: 0, battery: 92, stopped: false },
  ARI_2: { x: 48.8, z: 19.7, yaw: 0, battery: 78, stopped: false },
};
const robotPicker = document.querySelector('#robot');
const arena = document.querySelector('#control-arena');
const demoCanvas = document.querySelector('#control-map');
const mapLegend = document.querySelector('#control-map-legend');
const marker = document.querySelector('#marker');
const parkedMarker = document.querySelector('#parked-marker');
const position = document.querySelector('#position');
const heading = document.querySelector('#heading');
const battery = document.querySelector('#battery');
const activity = document.querySelector('#activity');
const mode = document.querySelector('#control-mode');
document.querySelector('#control-mode-picker').hidden = new URLSearchParams(window.location.search).get('developer') !== '1';
const connection = document.querySelector('#connection');
const reconnect = document.querySelector('#control-reconnect');
const tourStep = document.querySelector('#tour-step');
const currentExhibit = document.querySelector('#current-exhibit');
const led = document.querySelector('#led');
const nearestPerson = document.querySelector('#nearest-person');
const emergencyStop = document.querySelector('#stop');
const resume = document.querySelector('#resume');
const driveButtons = [...document.querySelectorAll('[data-drive]')];
const directions = new Set(driveButtons.map((button) => button.dataset.drive));
const heldInputs = new Map();
const motionKeys = new Set([' ', 'Enter']);
let robot = robots[robotPicker.value];
let command = { linearMps: 0, angularRadps: 0, receivedAt: -Infinity };
let socket;
let telemetry = new Map();
let telemetryAt = -Infinity;
let liveBounds;
let liveMap;
let demoMap;
let demoProjection;
let selectedRobotId = robotPicker.value;
let connectionAttempt = 0;

function liveRobot() {
  return performance.now() - telemetryAt < 750 ? telemetry.get(selectedRobotId) : null;
}

function sendLive(type, fields = {}) {
  if (socket?.readyState !== WebSocket.OPEN) return;
  if (socket.bufferedAmount > 2048) {
    socket.close();
    return;
  }
  socket.send(JSON.stringify({ type, robotId: selectedRobotId, ...fields }));
}

function setCommand(linearMps, angularRadps) {
  command = { linearMps, angularRadps, receivedAt: performance.now() };
}

function sendInput() {
  const held = new Set(heldInputs.values());
  const forward = Number(held.has('ArrowUp')) - Number(held.has('ArrowDown'));
  const turn = Number(held.has('ArrowRight')) - Number(held.has('ArrowLeft'));
  if (mode.value === 'unity') {
    const state = liveRobot();
    if ((forward || turn) && (!state || state.stopped || state.canDrive === false)) {
      heldInputs.clear();
      for (const button of driveButtons) button.classList.remove('active');
      return;
    }
    // DiffDriveController follows ROS: positive angular velocity turns left.
    sendLive('drive', { linearMps: forward * 0.7, angularRadps: -turn * 1.25 });
  } else setCommand(forward * 0.7, turn * 1.25);
  for (const button of driveButtons) button.classList.toggle('active', held.has(button.dataset.drive));
}

function releaseAll() {
  heldInputs.clear();
  sendInput();
}

function hold(input, direction) {
  const active = mode.value === 'unity' ? liveRobot() : demoMap && robot;
  if (!active || active.stopped || active.canDrive === false || heldInputs.has(input)) return;
  heldInputs.set(input, direction);
  sendInput();
}

function release(input) {
  if (heldInputs.delete(input)) sendInput();
}

function headingDegrees(state) {
  const yaw = state.yawDeg ?? state.yaw * 180 / Math.PI;
  return (Math.floor(yaw) % 360 + 360) % 360;
}

function placeMarker(element, id, state, x, y) {
  element.hidden = false;
  element.style.left = x;
  element.style.top = y;
  element.firstElementChild.style.transform = `rotate(${headingDegrees(state)}deg)`;
  if (element.lastElementChild.textContent !== id) element.lastElementChild.textContent = id;
  element.classList.toggle('is-stopped', state.stopped);
}

function renderDemoMap() {
  const map = mode.value === 'unity' ? liveMap : demoMap;
  const visible = Boolean(map);
  demoCanvas.hidden = !visible;
  mapLegend.hidden = !visible;
  arena.classList.toggle('has-map', visible);
  demoProjection = undefined;
  if (!visible || demoCanvas.clientWidth <= 32 || demoCanvas.clientHeight <= 32) return;
  drawInstallationMap(demoCanvas, map);
  demoProjection = installationMapProjection(demoCanvas, map);
  demoCanvas.setAttribute('aria-label', mode.value === 'unity' ? 'Unity 전시장 지도' : '연습용 전시장 지도');
}

async function loadDemoMap() {
  try {
    const response = await fetch('example-installation-map.json');
    if (!response.ok) throw new Error('Example map unavailable');
    demoMap = validateInstallationMap(await response.json());
    renderDemoMap();
    if (mode.value === 'demo') connection.textContent = '모의 로봇';
  } catch {
    if (mode.value === 'demo') connection.textContent = '예제 맵을 불러오지 못했습니다';
  }
}

function render(moving = false, blocked = false) {
  const simulation = mode.value !== 'unity';
  const active = simulation ? demoMap && robot : liveRobot();
  marker.hidden = !active || (simulation ? !demoProjection : !liveBounds);
  parkedMarker.hidden = true;
  if (!marker.hidden && simulation) {
    const { x, y } = demoProjection;
    placeMarker(marker, selectedRobotId, active, `${x(active)}px`, `${y(active)}px`);
    const parkedId = selectedRobotId === 'ARI_1' ? 'ARI_2' : 'ARI_1';
    const parked = robots[parkedId];
    placeMarker(parkedMarker, parkedId, parked, `${x(parked)}px`, `${y(parked)}px`);
  } else if (!marker.hidden) {
    if (liveMap && demoProjection) {
      const { x, y } = demoProjection;
      const origin = liveMap.origin;
      placeMarker(marker, selectedRobotId, active, `${x({ x: active.x - origin.x })}px`, `${y({ z: active.z - origin.z })}px`);
      const otherId = selectedRobotId === 'ARI_1' ? 'ARI_2' : 'ARI_1';
      const other = telemetry.get(otherId);
      if (other) placeMarker(parkedMarker, otherId, other, `${x({ x: other.x - origin.x })}px`, `${y({ z: other.z - origin.z })}px`);
    } else {
      const clamp = (value) => Math.max(0, Math.min(100, value * 100));
      const { minX, minZ, maxX, maxZ } = liveBounds;
      placeMarker(marker, selectedRobotId, active, `${clamp((active.x - minX) / (maxX - minX))}%`, `${clamp((maxZ - active.z) / (maxZ - minZ))}%`);
    }
  }
  position.textContent = active ? `${active.x.toFixed(2)}, ${active.z.toFixed(2)} m` : '—';
  heading.textContent = active ? `${headingDegrees(active)}°` : '—';
  battery.textContent = Number.isFinite(active?.battery) && active.battery >= 0 ? `${Math.round(active.battery)}%` : '—';
  const status = !active ? (simulation ? '예제 맵 대기' : '상태 수신 대기') : active.stopped ? '긴급 정지' :
    blocked ? '장애물 앞 정지' : active.activity || (moving ? '수동 조종' : '대기');
  if (activity.textContent !== status) activity.textContent = status;
  tourStep.textContent = active?.tourStep || '—';
  currentExhibit.textContent = active?.currentExhibit || '—';
  led.textContent = active?.led || (simulation ? (robot.stopped ? '빨강' : moving ? '초록' : '대기') : '—');
  const nearest = active?.nearestPersonM;
  nearestPerson.textContent = Number.isFinite(nearest) && nearest >= 0 ? `${nearest.toFixed(2)} m` : '—';
  emergencyStop.disabled = simulation ? (!active || robot.stopped) : socket?.readyState !== WebSocket.OPEN;
  resume.disabled = !active?.stopped || active.canDrive === false;
  for (const button of driveButtons) button.disabled = !active || active.stopped || active.canDrive === false;
  if (!simulation && socket?.readyState === WebSocket.OPEN) {
    const text = !active ? 'Unity 상태 대기 중' : active.canDrive === false ? 'Unity 연결됨 · 조종 설정 필요' : 'Unity 연결됨';
    if (connection.textContent !== text) connection.textContent = text;
  }
}

async function connectControl() {
  sendLive('drive', { linearMps: 0, angularRadps: 0 });
  releaseAll();
  setCommand(0, 0);
  const attempt = ++connectionAttempt;
  if (socket) socket.close();
  socket = undefined;
  telemetry.clear();
  telemetryAt = -Infinity;
  liveBounds = undefined;
  liveMap = undefined;
  reconnect.hidden = true;
  renderDemoMap();
  if (mode.value !== 'unity') {
    connection.textContent = demoMap ? '모의 로봇' : '예제 맵 불러오는 중';
    render();
    if (!demoMap) await loadDemoMap();
    return;
  }
  connection.textContent = '중계 서버 연결 중';
  render();
  try {
    const response = await fetch('/api/config', { cache: 'no-store' });
    if (!response.ok) throw new Error('relay configuration unavailable');
    const { bridgePort } = await response.json();
    if (attempt !== connectionAttempt) return;
    const endpoint = new URL('/operator', window.location.href);
    endpoint.protocol = window.location.protocol === 'https:' ? 'wss:' : 'ws:';
    endpoint.port = bridgePort;
    const nextSocket = new WebSocket(endpoint);
    socket = nextSocket;
    nextSocket.addEventListener('message', ({ data }) => {
      if (socket !== nextSocket) return;
      const message = JSON.parse(data);
      if (message.type === 'offline') {
        telemetry.clear();
        telemetryAt = -Infinity;
        liveMap = undefined;
        renderDemoMap();
        releaseAll();
      } else if (message.type === 'map') {
        try {
          liveMap = validateInstallationMap(message.map);
          renderDemoMap();
        } catch {
          liveMap = undefined;
          renderDemoMap();
          connection.textContent = 'Unity 지도 형식 확인 필요';
        }
      } else if (message.type === 'telemetry') {
        telemetry = new Map(message.robots.map((state) => [state.robotId, state]));
        telemetryAt = performance.now();
        const bounds = message.bounds;
        if (bounds && ['minX', 'minZ', 'maxX', 'maxZ'].every((key) => Number.isFinite(bounds[key])) && bounds.maxX > bounds.minX && bounds.maxZ > bounds.minZ) liveBounds = bounds;
      }
      render();
    });
    nextSocket.addEventListener('open', () => { if (socket === nextSocket) render(); });
    nextSocket.addEventListener('close', () => {
      if (socket !== nextSocket) return;
      telemetryAt = -Infinity;
      liveMap = undefined;
      renderDemoMap();
      releaseAll();
      connection.textContent = '연결 끊김';
      reconnect.hidden = false;
      render();
    });
  } catch {
    if (attempt === connectionAttempt) {
      connection.textContent = '중계 서버 연결 실패';
      reconnect.hidden = false;
    }
  }
}

for (const button of driveButtons) {
  button.addEventListener('pointerdown', (event) => {
    if (event.button !== 0) return;
    event.preventDefault();
    button.setPointerCapture(event.pointerId);
    hold(`pointer:${event.pointerId}`, button.dataset.drive);
  }, { passive: false });
  button.addEventListener('touchstart', (event) => event.preventDefault(), { passive: false });
  for (const type of ['contextmenu', 'selectstart', 'dragstart']) {
    button.addEventListener(type, (event) => event.preventDefault());
  }
  for (const type of ['pointerup', 'pointercancel', 'lostpointercapture']) {
    button.addEventListener(type, (event) => release(`pointer:${event.pointerId}`));
  }
  button.addEventListener('keydown', (event) => {
    if (!motionKeys.has(event.key)) return;
    event.preventDefault();
    if (!event.repeat) hold(`key:${event.code}`, button.dataset.drive);
  });
}

window.addEventListener('keydown', (event) => {
  if (!directions.has(event.key) || event.target instanceof HTMLSelectElement) return;
  event.preventDefault();
  if (!event.repeat) hold(`key:${event.code}`, event.key);
});
window.addEventListener('keyup', (event) => release(`key:${event.code}`));
window.addEventListener('blur', releaseAll);
window.addEventListener('pagehide', releaseAll);
document.addEventListener('visibilitychange', () => {
  if (document.hidden) releaseAll();
});

robotPicker.addEventListener('change', () => {
  releaseAll();
  selectedRobotId = robotPicker.value;
  robot = robots[selectedRobotId];
  render();
});
emergencyStop.addEventListener('click', () => {
  releaseAll();
  if (mode.value === 'unity') { sendLive('emergencyStop'); return; }
  robot.stopped = true;
  render();
  resume.focus();
});
resume.addEventListener('click', () => {
  releaseAll();
  if (mode.value === 'unity') { sendLive('resume'); return; }
  robot.stopped = false;
  render();
  emergencyStop.focus();
});
mode.addEventListener('change', connectControl);
reconnect.addEventListener('click', connectControl);

setInterval(() => {
  if (heldInputs.size && !document.hidden) sendInput();
}, commandPeriodMs);

let lastFrame = performance.now();
function tick(now) {
  const elapsedSeconds = Math.min((now - lastFrame) / 1000, 0.05);
  lastFrame = now;
  if (mode.value === 'unity') {
    if (heldInputs.size && !liveRobot()) releaseAll();
    render();
    requestAnimationFrame(tick);
    return;
  }
  const fresh = Boolean(demoMap) && !robot.stopped && now - command.receivedAt < commandTimeoutMs;
  const moving = fresh && Boolean(command.linearMps || command.angularRadps);
  let blocked = false;
  if (moving) {
    robot.yaw += command.angularRadps * elapsedSeconds;
    const distance = command.linearMps * elapsedSeconds;
    if (distance) {
      const next = { x: robot.x + Math.sin(robot.yaw) * distance, z: robot.z + Math.cos(robot.yaw) * distance };
      const parked = robots[selectedRobotId === 'ARI_1' ? 'ARI_2' : 'ARI_1'];
      blocked = Boolean(routePointError(demoMap, next)) || Math.hypot(next.x - parked.x, next.z - parked.z) < 2 * robotClearanceM;
      if (!blocked) Object.assign(robot, next);
    }
  }
  render(moving, blocked);
  requestAnimationFrame(tick);
}

connectControl();
new ResizeObserver(renderDemoMap).observe(arena);
requestAnimationFrame(tick);

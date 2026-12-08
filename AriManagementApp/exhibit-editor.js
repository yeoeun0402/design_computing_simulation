'use strict';

const workList = document.querySelector('#works');
const workAdd = document.querySelector('#add-work');
const workFields = [
  ['id', '작품 ID', 'text', 64], ['title', '작품명', 'text', 100],
  ['unityOrder', 'Unity 작품 번호 (선택)', 'number', null],
  ['artist', '작가', 'text', 100], ['year', '제작 연도', 'text', 40],
  ['description', '작품 설명', 'textarea', 2000], ['touchText', '아리 화면 해설', 'textarea', 4000],
  ['imageUrl', '사진 URL', 'text', 2048], ['videoUrl', '영상 URL', 'text', 2048],
];

function workLabel(text, control) {
  const label = document.createElement('label');
  label.append(text, control);
  return label;
}

function refreshWorkOrder() {
  [...workList.children].forEach((card, index) => {
    card.querySelector('summary').textContent = `${index + 1}. ${card.querySelector('[data-field="title"]').value.trim() || '작품'}`;
    card.querySelector('[data-move="up"]').disabled = index === 0;
    card.querySelector('[data-move="down"]').disabled = index === workList.children.length - 1;
  });
}

function validateMediaUrl(value) {
  if (/^\/media\/[a-f0-9]{32}\.[a-z0-9]+$/.test(value)) return true;
  try { return ['http:', 'https:'].includes(new URL(value).protocol); }
  catch { return false; }
}

function appendWork(work = {}, editing = true, open = false) {
  const card = document.createElement('details');
  const summary = document.createElement('summary');
  const body = document.createElement('div');
  card.className = 'work-card';
  card.open = open;
  body.className = 'work-fields';
  card.append(summary, body);

  for (const [name, text, type, maxLength] of workFields) {
    const field = document.createElement(type === 'textarea' ? 'textarea' : 'input');
    const media = name.endsWith('Url');
    field.dataset.field = name;
    field.value = work[name] ?? '';
    if (maxLength !== null) field.maxLength = maxLength;
    field.readOnly = !editing;
    if (type === 'textarea') field.rows = 3;
    else field.type = type;
    if (name === 'unityOrder') { field.min = '1'; field.step = '1'; }
    if (name === 'title') field.addEventListener('input', refreshWorkOrder);
    const label = workLabel(text, field);
    if (name === 'unityOrder') label.hidden = !developerToolsEnabled;
    body.append(label);
    if (!media) continue;

    const kind = name === 'imageUrl' ? 'image' : 'video';
    const preview = document.createElement(kind === 'image' ? 'img' : 'video');
    const mediaBlock = document.createElement('div');
    mediaBlock.className = 'work-media';
    preview.loading = 'lazy';
    if (kind === 'image') preview.alt = `${work.title || '작품'} 사진`;
    else { preview.controls = true; preview.preload = 'none'; }
    mediaBlock.append(preview);
    body.append(mediaBlock);
    function showMedia() {
      const value = field.value.trim();
      preview.hidden = !validateMediaUrl(value);
      if (preview.hidden) preview.removeAttribute('src');
      else preview.src = value;
    }
    field.addEventListener('change', showMedia);
    showMedia();
    if (!editing) continue;

    const file = document.createElement('input');
    file.type = 'file';
    file.accept = kind === 'image' ? 'image/png,image/jpeg,image/webp,image/gif' : 'video/webm,video/mp4';
    const status = document.createElement('p');
    status.setAttribute('role', 'status');
    status.className = 'small-text';
    mediaBlock.append(workLabel(kind === 'image' ? '사진 파일 추가' : '영상 파일 추가', file), status);
    file.addEventListener('change', async () => {
      const selected = file.files[0];
      if (!selected) return;
      file.disabled = true;
      file.dataset.uploading = 'true';
      status.textContent = '파일 업로드 중';
      try {
        const result = await appRequest('/api/media', {
          method: 'POST', headers: { 'Content-Type': selected.type }, body: selected,
        });
        field.value = result.url;
        showMedia();
        status.textContent = '파일을 올렸습니다. 전시 정보를 저장하면 작품에 연결됩니다.';
      } catch (error) {
        status.textContent = error.message;
      } finally {
        file.disabled = false;
        delete file.dataset.uploading;
        file.value = '';
      }
    });
  }

  const actions = document.createElement('div');
  actions.className = 'actions';
  for (const [direction, label] of [['up', '위로'], ['down', '아래로'], ['remove', '작품 삭제']]) {
    const button = document.createElement('button');
    button.type = 'button';
    button.dataset.move = direction;
    button.textContent = label;
    button.hidden = !editing;
    button.addEventListener('click', () => {
      if (direction === 'up' && card.previousElementSibling) card.previousElementSibling.before(card);
      if (direction === 'down' && card.nextElementSibling) card.nextElementSibling.after(card);
      if (direction === 'remove') card.remove();
      refreshWorkOrder();
    });
    actions.append(button);
  }
  body.append(actions);
  workList.append(card);
  if (open) body.querySelector('input').focus();
}

function renderWorks(works, editing) {
  workAdd.hidden = !editing;
  workList.replaceChildren();
  for (const work of works) appendWork(work, editing);
  refreshWorkOrder();
}

function readWorks() {
  if (workList.querySelector('[data-uploading]')) throw new Error('작품 파일을 올리는 중입니다. 업로드가 끝나면 저장하세요.');
  const seen = new Set();
  const unityOrders = new Set();
  return [...workList.children].map((card, index) => {
    const work = Object.fromEntries([...card.querySelectorAll('[data-field]')].map((field) => [field.dataset.field, field.value.trim()]));
    const fail = (message) => { card.open = true; throw new Error(`${index + 1}번 작품 · ${message}`); };
    if (!/^[A-Za-z0-9][A-Za-z0-9_-]{0,63}$/.test(work.id)) fail('작품 ID는 영문과 숫자로 시작해야 합니다.');
    if (seen.has(work.id)) fail('같은 작품 ID가 이미 있습니다.');
    if (!work.title) fail('작품명을 입력하세요.');
    if (work.unityOrder) {
      work.unityOrder = Number(work.unityOrder);
      if (!Number.isSafeInteger(work.unityOrder) || work.unityOrder < 1) fail('Unity 작품 번호는 양의 정수여야 합니다.');
    } else work.unityOrder = null;
    const nativeId = work.unityOrder ? `ex-${work.unityOrder}` : work.id;
    if (unityOrders.has(nativeId)) fail('같은 Unity 작품에 두 작품을 연결할 수 없습니다.');
    unityOrders.add(nativeId);
    for (const field of ['imageUrl', 'videoUrl']) {
      if (work[field] && !validateMediaUrl(work[field])) fail('사진·영상 링크는 http 또는 https 주소를 사용하세요.');
    }
    seen.add(work.id);
    return work;
  });
}

workAdd.addEventListener('click', () => {
  appendWork({}, true, true);
  refreshWorkOrder();
});

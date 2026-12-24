const params = new URLSearchParams(window.location.search);
const noteId = params.get('id');

const wrapperEl = document.getElementById('note-wrapper');
const canvasEl = document.getElementById('paper-canvas');
const editor = document.getElementById('editor');
const btnNew = document.getElementById('btn-new');
const btnUndo = document.getElementById('btn-undo');
const btnRedo = document.getElementById('btn-redo');
const btnRotLeft = document.getElementById('btn-rot-left');
const btnRotRight = document.getElementById('btn-rot-right');
const btnDelete = document.getElementById('btn-delete');
const colorDots = document.querySelectorAll('.color-dot');

let currentColor = 'yellow';
let currentTilt = 0;
let noteSeed = 42;
let saveTimer = null;

function hashId(str) {
  let h = 2166136261;
  for (let i = 0; i < str.length; i++) {
    h ^= str.charCodeAt(i);
    h = Math.imul(h, 16777619);
  }
  return h >>> 0;
}

function redrawPaper() {
  const ink = window.renderStickyPaper(canvasEl, currentColor, noteSeed);
  if (ink) {
    editor.style.color = ink;
  }
}

function applyTilt(deg) {
  currentTilt = deg;
  wrapperEl.style.transform = `rotate(${currentTilt}deg)`;
}

async function init() {
  if (!noteId) return;
  noteSeed = hashId(noteId);
  const note = await window.stickyAPI.getNote(noteId);
  if (!note) return;

  editor.value = note.text || '';
  currentColor = note.color || 'yellow';
  applyTilt(typeof note.tilt === 'number' ? note.tilt : 0);
  redrawPaper();
}

window.addEventListener('resize', () => {
  redrawPaper();
});

editor.addEventListener('input', () => {
  clearTimeout(saveTimer);
  saveTimer = setTimeout(() => {
    window.stickyAPI.updateNote({ id: noteId, text: editor.value });
  }, 200);
});

btnUndo.addEventListener('click', () => {
  editor.focus();
  document.execCommand('undo');
});

btnRedo.addEventListener('click', () => {
  editor.focus();
  document.execCommand('redo');
});

colorDots.forEach((dot) => {
  dot.addEventListener('click', () => {
    currentColor = dot.dataset.color;
    redrawPaper();
    window.stickyAPI.updateNote({ id: noteId, color: currentColor });
  });
});

btnRotLeft.addEventListener('click', () => {
  applyTilt(Number((currentTilt - 1.5).toFixed(2)));
  window.stickyAPI.updateNote({ id: noteId, tilt: currentTilt });
});

btnRotRight.addEventListener('click', () => {
  applyTilt(Number((currentTilt + 1.5).toFixed(2)));
  window.stickyAPI.updateNote({ id: noteId, tilt: currentTilt });
});

btnNew.addEventListener('click', () => {
  window.stickyAPI.createNote(noteId);
});

btnDelete.addEventListener('click', () => {
  window.stickyAPI.deleteNote(noteId);
});

init();

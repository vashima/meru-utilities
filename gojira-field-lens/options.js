const mapInput   = document.getElementById("map-input");
const btnSave    = document.getElementById("btn-save");
const btnLoad    = document.getElementById("btn-load");
const btnClear   = document.getElementById("btn-clear");
const fileInput  = document.getElementById("file-input");
const status     = document.getElementById("status");
const preview    = document.getElementById("preview");
const countEl    = document.getElementById("count");
const hotkeyDisplay = document.getElementById("hotkey-display");
const btnHotkeyRecord = document.getElementById("btn-hotkey-record");

const DEFAULT_HOTKEY = { alt: true, ctrl: false, shift: false, meta: false, key: "i" };

function setStatus(msg, type) {
  status.textContent = msg;
  status.className = type;
  if (type === "ok") setTimeout(() => { status.textContent = ""; }, 2500);
}

function renderPreview(map) {
  const entries = Object.entries(map);
  countEl.textContent = `(${entries.length})`;

  if (!entries.length) {
    preview.innerHTML = '<div class="preview-empty">No entries.</div>';
    return;
  }

  preview.innerHTML = entries.map(([k, v]) => `
    <div class="preview-row">
      <span class="preview-key">${escapeHtml(k)}</span>
      <span class="preview-val">→ ${escapeHtml(v)}</span>
    </div>
  `).join("");
}

function escapeHtml(s) {
  return String(s)
    .replace(/&/g, "&amp;")
    .replace(/</g, "&lt;")
    .replace(/>/g, "&gt;");
}

function parseAndValidate(text) {
  const parsed = JSON.parse(text); // throws on bad JSON
  if (typeof parsed !== "object" || Array.isArray(parsed) || parsed === null) {
    throw new Error("Must be a JSON object { key: value, ... }");
  }
  // Ensure all values are strings
  for (const [k, v] of Object.entries(parsed)) {
    if (typeof v !== "string") {
      throw new Error(`Value for "${k}" must be a string, got ${typeof v}`);
    }
  }
  return parsed;
}

// Load existing map on open
chrome.storage.local.get("fieldMap", (res) => {
  const map = res.fieldMap || {};
  if (Object.keys(map).length) {
    mapInput.value = JSON.stringify(map, null, 2);
    renderPreview(map);
  }
});

// Save
btnSave.addEventListener("click", () => {
  try {
    const map = parseAndValidate(mapInput.value.trim() || "{}");
    chrome.storage.local.set({ fieldMap: map }, () => {
      setStatus("✓ Saved — reload any open Atlassian tabs to apply.", "ok");
      renderPreview(map);
    });
  } catch (e) {
    setStatus("✗ " + e.message, "err");
  }
});

// Load file
btnLoad.addEventListener("click", () => fileInput.click());

fileInput.addEventListener("change", () => {
  const file = fileInput.files[0];
  if (!file) return;
  const reader = new FileReader();
  reader.onload = (e) => {
    try {
      const map = parseAndValidate(e.target.result);
      mapInput.value = JSON.stringify(map, null, 2);
      chrome.storage.local.set({ fieldMap: map }, () => {
        setStatus(`✓ Loaded ${Object.keys(map).length} entries from ${file.name}`, "ok");
        renderPreview(map);
      });
    } catch (err) {
      setStatus("✗ " + err.message, "err");
    }
  };
  reader.readAsText(file);
  fileInput.value = "";
});

// Clear
btnClear.addEventListener("click", () => {
  mapInput.value = "";
  chrome.storage.local.remove("fieldMap", () => {
    setStatus("Map cleared.", "ok");
    renderPreview({});
  });
});

// ── Field browser hotkey ────────────────────────────────────────────────────
function formatHotkey(hk) {
  const parts = [];
  if (hk.ctrl) parts.push("Ctrl");
  if (hk.alt) parts.push("Alt");
  if (hk.shift) parts.push("Shift");
  if (hk.meta) parts.push(/Mac/.test(navigator.platform) ? "Cmd" : "Win");
  const key = hk.key.length === 1 ? hk.key.toUpperCase() : hk.key;
  parts.push(key);
  return parts.join(" + ");
}

let recording = false;

function stopRecording() {
  recording = false;
  document.removeEventListener("keydown", onRecordKeydown, true);
  hotkeyDisplay.classList.remove("recording");
  btnHotkeyRecord.classList.remove("recording");
  btnHotkeyRecord.textContent = "Change";
}

function onRecordKeydown(e) {
  e.preventDefault();
  e.stopPropagation();

  if (e.key === "Escape") {
    stopRecording();
    chrome.storage.local.get("hotkey", (res) => {
      hotkeyDisplay.textContent = formatHotkey(res.hotkey || DEFAULT_HOTKEY);
    });
    return;
  }

  // Wait for a real, non-modifier key before accepting the combo.
  if (["Alt", "Control", "Shift", "Meta"].includes(e.key)) return;

  if (!e.altKey && !e.ctrlKey && !e.metaKey) {
    setStatus("✗ Hotkey must include Ctrl, Alt, or Cmd.", "err");
    return;
  }

  const hotkey = {
    alt: e.altKey,
    ctrl: e.ctrlKey,
    shift: e.shiftKey,
    meta: e.metaKey,
    key: e.key.length === 1 ? e.key.toLowerCase() : e.key
  };

  chrome.storage.local.set({ hotkey }, () => {
    hotkeyDisplay.textContent = formatHotkey(hotkey);
    setStatus("✓ Hotkey saved.", "ok");
    stopRecording();
  });
}

btnHotkeyRecord.addEventListener("click", () => {
  if (recording) {
    stopRecording();
    return;
  }
  recording = true;
  hotkeyDisplay.textContent = "Press a key combo…";
  hotkeyDisplay.classList.add("recording");
  btnHotkeyRecord.classList.add("recording");
  btnHotkeyRecord.textContent = "Cancel";
  document.addEventListener("keydown", onRecordKeydown, true);
});

chrome.storage.local.get("hotkey", (res) => {
  hotkeyDisplay.textContent = formatHotkey(res.hotkey || DEFAULT_HOTKEY);
});

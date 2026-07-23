(() => {
  // Guard: prevent double-injection
  if (window.__fieldLensLoaded) return;
  window.__fieldLensLoaded = true;

  let fieldMap = {};
  let tooltip = null;

  const DEFAULT_HOTKEY = { alt: true, ctrl: false, shift: false, meta: false, key: "i" };
  let hotkey = DEFAULT_HOTKEY;

  function loadMap(cb) {
    chrome.storage.local.get("fieldMap", (res) => {
      fieldMap = res.fieldMap || {};
      if (cb) cb();
    });
  }

  function loadHotkey(cb) {
    chrome.storage.local.get("hotkey", (res) => {
      hotkey = res.hotkey || DEFAULT_HOTKEY;
      if (cb) cb();
    });
  }

  // ── Tooltip ───────────────────────────────────────────────────────────────
  function createTooltip() {
    const el = document.createElement("div");
    el.id = "field-lens-tooltip";
    document.body.appendChild(el);
    return el;
  }

  function showTooltip(text, x, y) {
    if (!tooltip) tooltip = createTooltip();
    tooltip.innerHTML = text;
    tooltip.classList.add("visible");
    positionTooltip(x, y);
  }

  function positionTooltip(x, y) {
    if (!tooltip) return;
    tooltip.style.left = (x + 14) + "px";
    tooltip.style.top  = (y + 20) + "px";
    requestAnimationFrame(() => {
      if (!tooltip) return;
      const rect = tooltip.getBoundingClientRect();
      const pad = 10;
      if (rect.right  > window.innerWidth  - pad) tooltip.style.left = (window.innerWidth - rect.width - pad) + "px";
      if (rect.bottom > window.innerHeight - pad) tooltip.style.top  = (y - rect.height - 8) + "px";
    });
  }

  function hideTooltip() {
    if (tooltip) tooltip.classList.remove("visible");
  }

  // ── Field browser modal ───────────────────────────────────────────────────
  let modalBackdrop = null;
  let modalList = null;
  let modalSearch = null;

  function createModal() {
    const backdrop = document.createElement("div");
    backdrop.id = "field-lens-modal-backdrop";

    const modal = document.createElement("div");
    modal.id = "field-lens-modal";

    modal.innerHTML = `
      <div class="flm-header">
        <span class="flm-title">GojiLens — Mapped Fields</span>
        <input type="text" id="flm-search" placeholder="Filter by ID or label…" autocomplete="off">
        <button id="flm-close" aria-label="Close">✕</button>
      </div>
      <div class="flm-list"></div>
    `;

    backdrop.appendChild(modal);
    document.body.appendChild(backdrop);

    backdrop.addEventListener("mousedown", (e) => {
      if (e.target === backdrop) closeModal();
    });
    modal.querySelector("#flm-close").addEventListener("click", closeModal);
    modal.querySelector("#flm-search").addEventListener("input", (e) => {
      renderModalList(e.target.value);
    });

    modalBackdrop = backdrop;
    modalList = modal.querySelector(".flm-list");
    modalSearch = modal.querySelector("#flm-search");
    return backdrop;
  }

  function renderModalList(filter) {
    if (!modalList) return;
    const q = (filter || "").trim().toLowerCase();
    const entries = Object.entries(fieldMap)
      .filter(([id, label]) => !q || id.toLowerCase().includes(q) || label.toLowerCase().includes(q))
      .sort((a, b) => a[0].localeCompare(b[0]));

    if (!entries.length) {
      modalList.innerHTML = `<div class="flm-empty">${Object.keys(fieldMap).length ? "No matches." : "No fields mapped yet — add some in the GojiLens popup."}</div>`;
      return;
    }

    modalList.innerHTML = entries.map(([id, label]) => `
      <div class="flm-row">
        <span class="flm-key">${escapeHtml(id)}</span>
        <span class="flm-val">${escapeHtml(label)}</span>
      </div>
    `).join("");
  }

  function openModal() {
    if (!modalBackdrop) createModal();
    renderModalList(modalSearch.value);
    modalBackdrop.classList.add("visible");
    document.addEventListener("keydown", onModalKeydown, true);
    setTimeout(() => modalSearch.focus(), 0);
  }

  function closeModal() {
    if (!modalBackdrop) return;
    modalBackdrop.classList.remove("visible");
    document.removeEventListener("keydown", onModalKeydown, true);
  }

  function isModalOpen() {
    return !!modalBackdrop && modalBackdrop.classList.contains("visible");
  }

  function onModalKeydown(e) {
    if (e.key === "Escape") closeModal();
  }

  function hotkeyMatches(e) {
    return !!hotkey.alt === e.altKey &&
      !!hotkey.ctrl === e.ctrlKey &&
      !!hotkey.shift === e.shiftKey &&
      !!hotkey.meta === e.metaKey &&
      e.key.toLowerCase() === hotkey.key.toLowerCase();
  }

  document.addEventListener("keydown", (e) => {
    if (e.repeat) return;
    if (!hotkeyMatches(e)) return;
    e.preventDefault();
    e.stopPropagation();
    isModalOpen() ? closeModal() : openModal();
  }, true);

  // ── Pattern builder ───────────────────────────────────────────────────────
  function escapeRegex(s) {
    return s.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
  }

  function buildPattern() {
    const keys = Object.keys(fieldMap);
    if (!keys.length) return null;
    keys.sort((a, b) => b.length - a.length);
    return new RegExp(`(${keys.map(escapeRegex).join("|")})`, "g");
  }

  // ── Mirror div: clone field styles so text wraps identically ─────────────
  const MIRROR_STYLES = [
    "border", "boxSizing", "fontFamily", "fontSize", "fontWeight",
    "fontStyle", "letterSpacing", "lineHeight", "padding", "textDecoration",
    "textIndent", "textTransform", "whiteSpace", "wordBreak", "wordSpacing",
    "overflowX", "overflowY", "width", "height", "scrollTop"
  ];

  function getMirror(el) {
    // Reuse or create a mirror div
    let mirror = el._fieldLensMirror;
    if (!mirror) {
      mirror = document.createElement("div");
      mirror.style.cssText = `
        position: absolute;
        visibility: hidden;
        pointer-events: none;
        z-index: -1;
        overflow: hidden;
        white-space: pre-wrap;
        word-wrap: break-word;
      `;
      document.body.appendChild(mirror);
      el._fieldLensMirror = mirror;
    }

    // Sync styles and position
    const cs = window.getComputedStyle(el);
    MIRROR_STYLES.forEach(prop => { mirror.style[prop] = cs[prop]; });

    const rect = el.getBoundingClientRect();
    mirror.style.top    = (rect.top  + window.scrollY) + "px";
    mirror.style.left   = (rect.left + window.scrollX) + "px";
    mirror.style.width  = rect.width  + "px";
    mirror.style.height = rect.height + "px";

    return mirror;
  }

  // ── Get the word/token under the mouse in a field ─────────────────────────
  function getTokenAtPoint(el, clientX, clientY) {
    const text = el.value || el.getAttribute("value") || "";
    if (!text) return null;

    const mirror = getMirror(el);

    // Build mirror content: split into individual character spans
    // so we can binary-search which char is under the cursor.
    // For performance, chunk into word spans instead of per-char.
    const pattern = buildPattern();
    if (!pattern) return null;

    // Mark known tokens in the text as spans, rest as plain text nodes
    pattern.lastIndex = 0;
    let html = "";
    let last = 0;
    let m;
    while ((m = pattern.exec(text)) !== null) {
      if (m.index > last) {
        html += escapeHtml(text.slice(last, m.index));
      }
      html += `<span data-token="${escapeAttr(m[1])}">${escapeHtml(m[1])}</span>`;
      last = pattern.lastIndex;
    }
    if (last < text.length) html += escapeHtml(text.slice(last));
    mirror.innerHTML = html;

    // Adjust scroll to match field scroll
    mirror.scrollTop = el.scrollTop;

    // Hit test: find which element is at the cursor position
    mirror.style.visibility = "visible";
    const mirrorRect = mirror.getBoundingClientRect();
    const relX = clientX - mirrorRect.left + mirror.scrollLeft;
    const relY = clientY - mirrorRect.top  + mirror.scrollTop;

    // Walk token spans and check bounding rects
    let found = null;
    const spans = mirror.querySelectorAll("[data-token]");
    for (const span of spans) {
      const sr = span.getBoundingClientRect();
      if (clientX >= sr.left && clientX <= sr.right &&
          clientY >= sr.top  && clientY <= sr.bottom) {
        found = span.getAttribute("data-token");
        break;
      }
    }

    mirror.style.visibility = "hidden";
    return found;
  }

  function escapeHtml(s) {
    return s.replace(/&/g,"&amp;").replace(/</g,"&lt;").replace(/>/g,"&gt;");
  }
  function escapeAttr(s) {
    return s.replace(/"/g,"&quot;");
  }

  // ── DOM text node wrapping (non-input/textarea) ───────────────────────────
  const WRAPPED_ATTR = "data-field-lens";
  const SKIP_TAGS = new Set(["SCRIPT","STYLE","NOSCRIPT","IFRAME","TEXTAREA","INPUT"]);

  function wrapTextNode(textNode, pattern) {
    const text = textNode.nodeValue;
    if (!pattern.test(text)) return;
    pattern.lastIndex = 0;
    const frag = document.createDocumentFragment();
    let last = 0, match;
    while ((match = pattern.exec(text)) !== null) {
      if (match.index > last) frag.appendChild(document.createTextNode(text.slice(last, match.index)));
      const span = document.createElement("span");
      span.setAttribute(WRAPPED_ATTR, match[0]);
      span.textContent = match[0];
      span.classList.add("field-lens-match");
      frag.appendChild(span);
      last = pattern.lastIndex;
    }
    if (last < text.length) frag.appendChild(document.createTextNode(text.slice(last)));
    textNode.parentNode.replaceChild(frag, textNode);
  }

  function scanNode(root) {
    const pattern = buildPattern();
    if (!pattern) return;
    const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT, {
      acceptNode(node) {
        const p = node.parentElement;
        if (!p) return NodeFilter.FILTER_REJECT;
        if (SKIP_TAGS.has(p.tagName)) return NodeFilter.FILTER_REJECT;
        if (p.closest("#field-lens-tooltip")) return NodeFilter.FILTER_REJECT;
        if (p.hasAttribute(WRAPPED_ATTR)) return NodeFilter.FILTER_REJECT;
        return NodeFilter.FILTER_ACCEPT;
      }
    });
    const nodes = [];
    let n;
    while ((n = walker.nextNode())) nodes.push(n);
    nodes.forEach(n => wrapTextNode(n, pattern));
  }

  // ── Field listeners ───────────────────────────────────────────────────────
  const FIELD_SELECTOR = "textarea, input[type='text'], input:not([type])";

  function onFieldMouseMove(e) {
    const token = getTokenAtPoint(e.currentTarget, e.clientX, e.clientY);
    if (token && fieldMap[token]) {
      showTooltip(fieldMap[token], e.clientX, e.clientY);
    } else {
      hideTooltip();
    }
  }

  function onFieldMouseLeave() {
    hideTooltip();
  }

  function attachFieldListeners(el) {
    if (el.dataset.fieldLensAttached) return;
    el.dataset.fieldLensAttached = "1";
    el.addEventListener("mousemove", onFieldMouseMove);
    el.addEventListener("mouseleave", onFieldMouseLeave);
  }

  function scanFields(root) {
    const els = root.querySelectorAll ? root.querySelectorAll(FIELD_SELECTOR) : [];
    els.forEach(attachFieldListeners);
    if (root.matches && root.matches(FIELD_SELECTOR)) attachFieldListeners(root);
  }

  // ── Span hover ────────────────────────────────────────────────────────────
  document.addEventListener("mouseover", (e) => {
    const target = e.target.closest(`[${WRAPPED_ATTR}]`);
    if (!target) return;
    const label = fieldMap[target.getAttribute(WRAPPED_ATTR)];
    if (label) showTooltip(label, e.clientX, e.clientY);
  });

  document.addEventListener("mousemove", (e) => {
    const tag = e.target.tagName;
    if (tooltip?.classList.contains("visible") && tag !== "TEXTAREA" && tag !== "INPUT") {
      positionTooltip(e.clientX, e.clientY);
    }
  });

  document.addEventListener("mouseout", (e) => {
    const tag = e.target.tagName;
    if (tag !== "TEXTAREA" && tag !== "INPUT" && !e.target.closest(`[${WRAPPED_ATTR}]`)) {
      hideTooltip();
    }
  });

  // ── Full rescan ───────────────────────────────────────────────────────────
  function fullRescan() {
    document.querySelectorAll(`[${WRAPPED_ATTR}]`).forEach(el => {
      el.parentNode.replaceChild(document.createTextNode(el.textContent), el);
    });
    scanNode(document.body);
    scanFields(document.body);
  }

  // Debounced full rescan: any batch of mutations (however many nodes
  // changed, anywhere in the subtree) collapses into a single rescan
  // instead of only looking at the first added node.
  let scanScheduled = false;
  let rescanPending = false;
  function scheduleRescan() {
    rescanPending = true;
    if (scanScheduled) return;
    scanScheduled = true;
    setTimeout(() => {
      scanScheduled = false;
      if (rescanPending) {
        rescanPending = false;
        fullRescan();
        lastSignature = getContentSignature();
      }
    }, 400);
  }

  const observer = new MutationObserver(() => scheduleRescan());

  // ── Polling backstop ──────────────────────────────────────────────────────
  // The automation editor re-renders parts of the page (e.g. inside shadow
  // roots, or via patterns MutationObserver doesn't reliably catch), so
  // typed changes can go unnoticed by the observer alone. Poll on an
  // interval as a safety net, but skip the expensive rescan unless a cheap
  // signature of the page's text actually changed.
  const POLL_INTERVAL_MS = 1500;
  function getContentSignature() {
    return document.body.textContent.length;
  }
  let lastSignature = 0;
  setInterval(() => {
    if (scanScheduled) return;
    const sig = getContentSignature();
    if (sig !== lastSignature) {
      lastSignature = sig;
      fullRescan();
    }
  }, POLL_INTERVAL_MS);

  window.addEventListener("hashchange", () => setTimeout(fullRescan, 800));

  chrome.storage.onChanged.addListener((changes) => {
    if (changes.fieldMap) {
      fieldMap = changes.fieldMap.newValue || {};
      fullRescan();
      if (isModalOpen()) renderModalList(modalSearch.value);
    }
    if (changes.hotkey) {
      hotkey = changes.hotkey.newValue || DEFAULT_HOTKEY;
    }
  });

  loadHotkey();

  loadMap(() => {
    fullRescan();
    lastSignature = getContentSignature();
    observer.observe(document.body, { childList: true, subtree: true, characterData: true });
    [1000, 2500, 5000].forEach(d => setTimeout(fullRescan, d));
  });

})();

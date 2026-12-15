"use strict";

// Each panel uses the page's existing session refresh. No polling or admin credentials here.
window.createCamera = function (panel, {status, help, onInactive} = {}) {
  const keys = new Map();
  const slots = [];
  let current = null;
  function add(parent, tag, label, className) {
    const node = document.createElement(tag);
    if (label) node.textContent = label;
    if (className) node.className = className;
    parent.append(node);
    return node;
  }
  if (!status) {
    status = add(panel, "p", "", "camera-status");
    status.setAttribute("role", "status");
  }
  function bind(group, label, key, command) {
    const button = add(group, "button", label);
    button.type = "button";
    button.dataset.action = command.action;
    if (command.player) button.dataset.player = command.player;
    const run = () => send(button, command);
    button.addEventListener("click", run);
    keys.set(key, run);
    return button;
  }
  for (const [color, team, offset] of [["blue", "Bleu", 0], ["red", "Rouge", 5]]) {
    const fieldset = add(panel, "fieldset", "", "camera-" + color);
    add(fieldset, "legend", team + "s");
    const group = add(fieldset, "div", "", "camera-team");
    for (let position = 1; position <= 5; position++) {
      const player = offset + position;
      const fallback = team + " " + position;
      const button = bind(group, fallback, String(player % 10), {action:"follow", player});
      slots.push({button, fallback});
    }
  }
  const actions = add(panel, "div", "", "camera-actions");
  for (const [action, label, key] of [
    ["mode", "Mode caméra", "c"], ["attach", "Détacher/Rattacher", "l"],
    ["back", "−10 s", "arrowleft"], ["forward", "+10 s", "arrowright"],
    ["slower", "Vitesse −", "-"], ["faster", "Vitesse +", "+"], ["pause", "Pause", " "],
    ["interface", "Interface", "i"], ["scoreboard", "Scores", "t"], ["minimap", "Mini-carte", "m"],
    ["healthbars", "Vie", "b"], ["fog", "Brouillard", "f"]
  ]) bind(actions, label, key, {action});

  // Only the player supplies keyboard help. A dashboard can have several panels.
  if (help) window.addEventListener("keydown", event => {
    if (!current || event.defaultPrevented || event.isComposing || event.repeat ||
        event.ctrlKey || event.altKey || event.metaKey) return;
    const target = event.target ?? document.activeElement;
    if (target?.isContentEditable || target?.closest?.("input, textarea, select, [role=textbox]")) return;
    // Keep Space to activate a focused button or summary.
    if (event.key === " " && target?.closest?.("button, summary")) return;
    // Physical digits include the unshifted French AZERTY row, including '-' on Digit6.
    const key = event.code?.match(/^(?:Digit|Numpad)([0-9])$/)?.[1] ?? event.key?.toLowerCase();
    if (key === "h") {
      event.preventDefault();
      help.open = !help.open;
    } else if (keys.has(key)) {
      event.preventDefault();
      keys.get(key)();
    }
  });

  function clear() {
    current = null;
    panel.hidden = true;
  }
  function update(path, item) {
    const result = item.camera;
    if (item.state !== "Streaming" || result?.available !== true) return clear();
    if (current?.path !== path) current = {path, errorUntil:0};
    panel.hidden = false;
    slots.forEach(({button, fallback}, index) => {
      const label = result.players?.[index] || fallback;
      if (button.textContent !== label) button.textContent = label;
    });
    if (Date.now() >= current.errorUntil && status.textContent !== result.message)
      status.textContent = result.message;
  }
  async function send(button, command) {
    const session = current;
    if (!session || button.disabled) return;
    const focused = document.activeElement === button;
    button.disabled = true;
    const request = new AbortController();
    const timer = setTimeout(() => request.abort(), 3000);
    let error;
    try {
      const response = await fetch(session.path + "/camera", {
        method:"POST", headers:{"Content-Type":"application/json"}, body:JSON.stringify(command),
        credentials:"omit", redirect:"error", signal:request.signal
      });
      if (session !== current) return;
      if (response.status === 409) {
        clear();
        onInactive?.();
      } else if (response.status === 429) error = "Trop de commandes, patiente un instant.";
      else if (!response.ok) throw new Error();
    } catch {
      error = "Envoi de la commande incertain. Vérifie la vidéo.";
    } finally {
      clearTimeout(timer);
      button.disabled = false;
      if (focused && session === current && document.activeElement === document.body)
        button.focus({preventScroll:true});
    }
    if (error && session === current) {
      current.errorUntil = Date.now() + 3000;
      status.textContent = error;
    }
  }
  return {update, clear};
};

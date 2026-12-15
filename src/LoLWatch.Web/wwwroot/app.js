"use strict";
let accessToken = "";
let timer;
let revision = 0;
let agents = null;
let creating = false;
let retry;
const cards = new Map();
const agent = document.getElementById("agent");
const agentStatus = document.getElementById("agents-status");
const create = document.getElementById("create");
const startTest = document.getElementById("start-test");
const feedback = document.getElementById("feedback");
function message(text, error = false) { feedback.textContent = text; feedback.className = error ? "error" : "success"; }
function newRequestId() {
  const bytes = crypto.getRandomValues(new Uint8Array(16));
  bytes[6] = (bytes[6] & 15) | 64; bytes[8] = (bytes[8] & 63) | 128;
  const hex = Array.from(bytes, b => b.toString(16).padStart(2,"0")).join("");
  return hex.slice(0,8) + "-" + hex.slice(8,12) + "-" + hex.slice(12,16) + "-" + hex.slice(16,20) + "-" + hex.slice(20);
}
async function api(path, options = {}) {
  const controller = new AbortController();
  const timeout = setTimeout(() => controller.abort(), options.method === "POST" ? 30000 : 9000);
  try {
    const response = await fetch("/api/admin/" + path, {
      ...options, headers:{Authorization:"Bearer " + accessToken, "Content-Type":"application/json"},
      cache:"no-store", redirect:"error", signal:controller.signal
    });
    if (!response.ok) {
      if (response.status === 401) throw new Error("Accès refusé. Vérifie ta clé d’accès administrateur.");
      const body = await response.json().catch(() => ({}));
      throw new Error(body.title || "Le serveur ne peut pas traiter cette demande.");
    }
    return response.status === 204 ? null : await response.json();
  } catch (error) {
    if (controller.signal.aborted) throw new Error("Délai dépassé. Vérifie l’état des sessions avant de réessayer.");
    throw error;
  } finally { clearTimeout(timeout); }
}
document.getElementById("login-form").addEventListener("submit", async event => {
  event.preventDefault();
  accessToken = document.getElementById("access").value;
  try {
    const response = await fetch("/api/public/config", {cache:"no-store"});
    if (!response.ok) throw new Error("Configuration du serveur inaccessible.");
    const config = await response.json();
    await refresh();
    document.getElementById("page-title").textContent = config.testStreamOnly ? "Tester la diffusion" : "Regarder une partie";
    document.getElementById("intro").textContent = config.testStreamOnly
      ? "Vérifie la vidéo et le son avec une fenêtre de test, puis arrête la diffusion à distance."
      : "Recherche un joueur sur EUW. Chaque poste peut diffuser une partie à la fois, en parallèle des autres postes.";
    document.getElementById("access").value = "";
    document.getElementById("login").hidden = true;
    document.getElementById("control").hidden = false;
    document.getElementById("history").hidden = false;
    document.getElementById("create-form").hidden = config.testStreamOnly;
    document.getElementById("test-control").hidden = !config.testStreamOnly;
    document.getElementById("setup-help").textContent = config.testStreamOnly
      ? "Ouvre OBS et connecte l’agent au serveur. Aucune connexion à LoL ou à Riot n’est nécessaire pour ce test."
      : "Avant de commencer, ouvre LoL et OBS sur le poste de diffusion, puis connecte l’agent au serveur.";
    document.getElementById(config.testStreamOnly ? (startTest.disabled ? "logout" : "start-test") : "player").focus();
    message("Connexion établie.");
    clearInterval(timer);
    let polling = false;
    timer = setInterval(async () => {
      if (polling) return;
      polling = true;
      try { await refresh(); }
      catch (error) { if (accessToken) message(error.message, true); }
      finally { polling = false; }
    }, 4000);
  } catch (error) { accessToken = ""; message(error.message, true); }
});
document.getElementById("logout").addEventListener("click", () => {
  clearInterval(timer); accessToken = "";
  revision++;
  retry = null;
  document.getElementById("control").hidden = true;
  document.getElementById("history").hidden = true;
  document.getElementById("login").hidden = false;
  renderSessions([]);
  agent.value = "";
  renderAgents(null);
  document.getElementById("access").focus(); message("Déconnexion effectuée.");
});

function updateCreation() {
  const selected = agent.value;
  const unavailable = selected && !agents?.some(item => item.id === selected && !item.busy);
  const hint = !agents ? "Liste des postes indisponible. Nouvelle tentative automatique…"
    : !agents.length ? "Aucun poste connecté. Ouvre le lanceur sur un PC avec LoL et OBS."
    : unavailable ? "Le poste choisi n’est plus libre ou connecté. Choisis un autre poste ou « Premier poste libre »."
    : agents.every(item => item.busy) ? "Tous les postes sont occupés. La demande restera en file."
    : "";
  if (agentStatus.textContent !== hint) agentStatus.textContent = hint;
  agent.disabled = creating || !agents?.length;
  create.disabled = startTest.disabled = agent.disabled || !!unavailable;
}

function renderAgents(items) {
  const selected = agent.value;
  agents = items;
  const rows = [], options = [text("option", "Premier poste libre")];
  options[0].value = "";
  for (const item of items ?? []) {
    const row = document.createElement("li");
    row.append(text("strong", item.label + (item.busy ? " · Occupé" : " · Libre")),
      text("span", "LoL " + (item.lolReady ? "prêt" : "non prêt") + " · " + item.phase),
      text("span", item.obsReady ? "OBS prêt" : "OBS non prêt"),
      text("span", item.cameraAvailable ? "Caméra disponible" : "Caméra indisponible"));
    rows.push(row);
    if (!item.busy || item.id === selected) {
      const option = text("option", item.label);
      option.value = item.id;
      option.disabled = item.busy;
      options.push(option);
    }
  }
  // Losing a selected agent must never silently turn a reservation into a general request.
  if (selected && !items?.some(item => item.id === selected)) {
    const missing = text("option", "Poste " + selected.slice(0, 4) + " · Indisponible");
    missing.value = selected;
    missing.disabled = true;
    options.push(missing);
  }
  document.getElementById("agents").replaceChildren(...rows);
  agent.replaceChildren(...options);
  agent.value = selected;
  updateCreation();
}
agent.addEventListener("change", () => renderAgents(agents));

startTest.addEventListener("click", () => start(null));
document.getElementById("create-form").addEventListener("submit", event => {
  event.preventDefault();
  return start(document.getElementById("player").value.trim());
});

async function start(player) {
  const test = player === null;
  if ((test ? startTest : create).disabled) return;
  const agentId = agent.value || undefined;
  // A retry is the same request only if both the player and the chosen agent match.
  if (!retry || retry.player !== player || retry.agentId !== agentId)
    retry = {requestId:newRequestId(), player, agentId};
  const request = retry;
  creating = true;
  updateCreation();
  message(test ? "Préparation de la diffusion de test…" : "Recherche de la partie…");
  try {
    const body = JSON.stringify({requestId:request.requestId, player:test ? undefined : player, agentId});
    await api(test ? "test-sessions" : "sessions", {method:"POST", body});
    if (retry !== request) return;
    retry = null;
    agent.value = "";
    message((test ? "Test créé. " : "Session créée. ") +
      (agentId ? "La demande est réservée au poste choisi." : "Le premier poste libre recevra la demande."));
    await refresh();
  } catch (error) { if (accessToken) message(error.message, true); }
  finally { creating = false; updateCreation(); }
}

function text(tag, value, className) { const node = document.createElement(tag); node.textContent = value; if (className) node.className = className; return node; }
async function refresh() {
  const request = ++revision;
  const [{sessions, activeSessions, maxActiveSessions}, items] = await Promise.all([
    api("sessions?withCapacity=true"), api("agents").catch(() => null)
  ]);
  if (request !== revision || !accessToken) return;
  if (JSON.stringify(items) !== JSON.stringify(agents)) renderAgents(items);
  else updateCreation();
  const capacity = document.getElementById("capacity");
  const count = `${activeSessions} / ${maxActiveSessions} observations en cours`;
  if (capacity.textContent !== count) {
    capacity.textContent = count;
    const gauge = document.querySelector(".capacity meter");
    gauge.max = maxActiveSessions;
    gauge.value = activeSessions;
  }
  renderSessions(sessions);
}

function renderSessions(sessions) {
  document.getElementById("empty").hidden = sessions.length > 0;
  const container = document.getElementById("sessions");
  const live = new Set(sessions.map(session => session.id));
  for (const [id, card] of cards) {
    if (live.has(id)) continue;
    card.article.remove();
    cards.delete(id);
  }
  // Keep the existing nodes, focus and open camera panels across refreshes.
  sessions.forEach((session, index) => {
    if (!cards.has(session.id)) {
      const card = createCard(session);
      cards.set(session.id, card);
      container.insertBefore(card.article, container.children[index] ?? null);
    }
    cards.get(session.id).update(session);
  });
}

function createCard(session) {
  const article = document.createElement("article"); article.className = "session";
  const info = document.createElement("div");
  const state = text("p", "", "state");
  const owner = text("p", "", "help");
  const note = text("p", "");
  info.append(text("h3", session.player), state, owner);
  info.append(text("p", (session.isTest ? "Fenêtre de test" : "Partie " + session.gameId) + " · " + new Date(session.createdAtUtc).toLocaleString("fr-FR"), "help"), note);
  const actions = document.createElement("div"); actions.className = "session-actions";
  const player = text("a", "Ouvrir le lecteur"); player.href = "/player.html?session=" + encodeURIComponent(session.id);
  const direct = text("a", "Vidéo directe"); direct.href = session.readUrl;
  const stop = text("button", "Arrêter", "danger");
  stop.addEventListener("click", async () => {
    stop.disabled = true;
    try { await api("sessions/" + session.id + "/stop", {method:"POST"}); message("Arrêt demandé."); await refresh(); }
    catch (error) { message(error.message, true); }
    finally { stop.disabled = false; }
  });
  actions.append(player, direct, stop);
  info.append(actions);
  const qr = document.createElement("img"); qr.src = "/api/public/sessions/" + session.id + "/qr.svg";
  qr.alt = "QR code vers la vidéo de " + session.player; qr.width = 120; qr.height = 120;
  article.append(info, qr);
  let panel;
  function update(item) {
    state.textContent = states[item.state] || "État inconnu";
    state.dataset.state = item.state;
    const assigned = agents?.find(agent => agent.id === item.agentId);
    const missing = agents && item.state === "Queued" && item.agentId && !assigned;
    owner.hidden = !item.agentId;
    owner.className = missing ? "error" : "help";
    if (item.agentId) owner.textContent = (assigned?.label || "Poste " + item.agentId.slice(0, 4))
      + (missing ? " déconnecté. La demande reste en file pour ce poste." : "");
    note.hidden = !item.message;
    note.textContent = item.message ?? "";
    note.className = item.state === "Failed" ? "error" : "help";
    stop.hidden = ["Completed", "Stopping"].includes(item.state);
    if (item.state === "Streaming") {
      panel ??= createCameraPanel(article);
      panel.update(item);
    } else if (panel) {
      panel.remove();
      panel = null;
    }
  }
  return {article, update};
}

function createCameraPanel(article) {
  const details = document.createElement("details");
  const unavailable = text("p", "", "help");
  const controls = text("div", "", "camera");
  controls.hidden = true;
  details.append(text("summary", "Caméra"), unavailable, controls);
  article.append(details);
  const camera = window.createCamera?.(controls, {onInactive() {
    unavailable.textContent = "Diffusion inactive.";
    unavailable.hidden = false;
  }});
  return {
    update(item) {
      camera?.update("/api/public/sessions/" + item.id, item);
      unavailable.hidden = !controls.hidden;
      if (controls.hidden) unavailable.textContent = camera && item.camera?.message || "Caméra indisponible pour le moment.";
    },
    remove() { camera?.clear(); details.remove(); }
  };
}
if ("serviceWorker" in navigator) navigator.serviceWorker.register("/sw.js").catch(() => {});

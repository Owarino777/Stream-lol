"use strict";
let accessToken = "";
let timer;
const feedback = document.getElementById("feedback");
function message(text, error = false) { feedback.textContent = text; feedback.className = error ? "error" : "success"; }
function newRequestId() {
  const bytes = crypto.getRandomValues(new Uint8Array(16));
  bytes[6] = (bytes[6] & 15) | 64; bytes[8] = (bytes[8] & 63) | 128;
  const hex = Array.from(bytes, b => b.toString(16).padStart(2,"0")).join("");
  return hex.slice(0,8) + "-" + hex.slice(8,12) + "-" + hex.slice(12,16) + "-" + hex.slice(16,20) + "-" + hex.slice(20);
}
async function api(path, options = {}) {
  const response = await fetch("/api/admin/" + path, {...options, headers: {...options.headers, Authorization:"Bearer " + accessToken, "Content-Type":"application/json"}, cache:"no-store"});
  if (!response.ok) {
    if (response.status === 401) throw new Error("Accès refusé. Vérifie ta clé d’accès administrateur.");
    const body = await response.json().catch(() => ({}));
    throw new Error(body.title || "Le serveur ne peut pas traiter cette demande.");
  }
  return response.status === 204 ? null : response.json();
}
document.getElementById("login-form").addEventListener("submit", async event => {
  event.preventDefault();
  accessToken = document.getElementById("access").value;
  try {
    const response = await fetch("/api/public/config", {cache:"no-store"});
    if (!response.ok) throw new Error("Configuration du serveur inaccessible.");
    const config = await response.json();
    await refresh();
    document.getElementById("page-title").textContent = config.testStreamOnly ? "Tester la diffusion sur mobile" : "Regarder une partie sur mobile";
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
    document.getElementById(config.testStreamOnly ? "start-test" : "player").focus();
    message("Connexion établie.");
    clearInterval(timer);
    timer = setInterval(() => refresh().catch(error => message(error.message, true)), 4000);
  } catch (error) { accessToken = ""; message(error.message, true); }
});
document.getElementById("start-test").addEventListener("click", async event => {
  const button = event.currentTarget; button.disabled = true;
  const requestId = button.dataset.requestId || newRequestId();
  button.dataset.requestId = requestId;
  message("Préparation de la diffusion de test…");
  try {
    await api("test-sessions", {method:"POST", body:JSON.stringify({requestId})});
    delete button.dataset.requestId;
    message("Test créé. Le premier agent libre qui le réclame démarrera la diffusion OBS."); await refresh();
  } catch (error) { message(error.message, true); }
  finally { button.disabled = false; }
});
document.getElementById("logout").addEventListener("click", () => {
  clearInterval(timer); accessToken = "";
  document.getElementById("control").hidden = true;
  document.getElementById("history").hidden = true;
  document.getElementById("login").hidden = false;
  document.getElementById("sessions").replaceChildren();
  document.getElementById("access").focus(); message("Déconnexion effectuée.");
});
document.getElementById("create-form").addEventListener("submit", async event => {
  event.preventDefault();
  const button = document.getElementById("create"); button.disabled = true;
  message("Recherche de la partie…");
  try {
    // Preserve the request ID across an uncertain network response; a retry cannot create two sessions.
    const player = document.getElementById("player").value.trim();
    const previous = event.target.dataset.player;
    const requestId = previous === player && event.target.dataset.requestId ? event.target.dataset.requestId : newRequestId();
    event.target.dataset.player = player; event.target.dataset.requestId = requestId;
    await api("sessions", {method:"POST", body:JSON.stringify({requestId, player})});
    delete event.target.dataset.requestId;
    message("Session créée. Les agents libres prennent les observations dans l’ordre des demandes."); await refresh();
  } catch (error) { message(error.message, true); }
  finally { button.disabled = false; }
});
function text(tag, value, className) { const node = document.createElement(tag); node.textContent = value; if (className) node.className = className; return node; }
async function refresh() {
  const {sessions, activeSessions, maxActiveSessions} = await api("sessions?withCapacity=true");
  const capacity = document.getElementById("capacity");
  const count = `${activeSessions} / ${maxActiveSessions} observations en cours`;
  if (capacity.textContent !== count) {
    capacity.textContent = count;
    const gauge = document.querySelector(".capacity meter");
    gauge.max = maxActiveSessions;
    gauge.value = activeSessions;
  }
  document.getElementById("empty").hidden = sessions.length > 0;
  const container = document.getElementById("sessions"); container.replaceChildren();
  for (const session of sessions) {
    const article = document.createElement("article"); article.className = "session";
    const info = document.createElement("div");
    const state = text("p", states[session.state] || "État inconnu", "state");
    state.dataset.state = session.state;
    info.append(text("h3", session.player), state);
    info.append(text("p", (session.isTest ? "Fenêtre de test" : "Partie " + session.gameId) + " · " + new Date(session.createdAtUtc).toLocaleString("fr-FR"), "help"));
    if (session.message) info.append(text("p", session.message, session.state === "Failed" ? "error" : "help"));
    const actions = document.createElement("div"); actions.className = "session-actions";
    const direct = text("a", "Ouvrir la vidéo"); direct.href = session.readUrl;
    const mobile = text("a", "Lecteur mobile"); mobile.href = "/player.html?session=" + encodeURIComponent(session.id);
    actions.append(direct, mobile);
    if (!["Completed","Stopping"].includes(session.state)) {
      const stop = text("button", "Arrêter", "danger");
      stop.addEventListener("click", async () => {
        stop.disabled = true;
        try { await api("sessions/" + session.id + "/stop", {method:"POST"}); message("Arrêt demandé."); await refresh(); }
        catch (error) { message(error.message, true); stop.disabled = false; }
      }); actions.append(stop);
    }
    info.append(actions);
    const qr = document.createElement("img"); qr.src = "/api/public/sessions/" + session.id + "/qr.svg";
    qr.alt = "QR code vers la vidéo de " + session.player; qr.width = 120; qr.height = 120;
    article.append(info, qr); container.append(article);
  }
}
if ("serviceWorker" in navigator) navigator.serviceWorker.register("/sw.js").catch(() => {});

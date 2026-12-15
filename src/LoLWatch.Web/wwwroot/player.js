"use strict";
const field = document.getElementById("stream-url");
const form = document.getElementById("connect-form");
const feedback = document.getElementById("player-status");
const video = document.getElementById("video");
const frame = document.getElementById("relay");
const sound = document.getElementById("sound");
const disconnect = document.getElementById("disconnect");
const direct = document.getElementById("direct");
const camera = document.getElementById("camera");
const cameraStatus = document.getElementById("camera-status");
const slots = [];
for (const button of camera.querySelectorAll("button")) {
  const command = {action:button.dataset.action};
  if (command.action === "follow") {
    command.player = Number(button.dataset.player);
    slots.push({button, index:command.player - 1, fallback:button.textContent});
  }
  button.addEventListener("click", () => sendCommand(button, command));
}
const allowedOrigins = new Set();
const sessionPath = /^\/session-([0-9a-f]{8})([0-9a-f]{4})([0-9a-f]{4})([0-9a-f]{4})([0-9a-f]{12})$/;
const fromQr = sessionPath.test(location.pathname);
let active = null;
let tracked = null;

function showStatus(text, className = "") {
  feedback.className = className;
  feedback.textContent = text;
}

async function getJson(path, request = new AbortController()) {
  const timer = setTimeout(() => request.abort(), 10000);
  try {
    const response = await fetch(path, {cache:"no-store", signal:request.signal});
    if (response.status === 404) return null;
    if (!response.ok) throw new Error();
    return await response.json();
  } finally { clearTimeout(timer); }
}

function updateCamera(session, item) {
  const result = item.camera;
  camera.hidden = item.state !== "Streaming" || result?.available !== true;
  if (camera.hidden) return;
  for (const {button, index, fallback} of slots) {
    const label = result.players?.[index] || fallback;
    if (button.textContent !== label) button.textContent = label;
  }
  if (Date.now() >= session.errorUntil && cameraStatus.textContent !== result.message)
    cameraStatus.textContent = result.message;
}

function stopTracking() {
  if (tracked) {
    clearTimeout(tracked.timer);
    tracked.request?.abort();
    tracked = null;
  }
  camera.hidden = true;
}

function trackSession(path, initial) {
  if (tracked?.path === path) return;
  stopTracking();
  if (!path) return;
  const session = {path, errorUntil:0};
  tracked = session;
  if (initial) updateCamera(session, initial);
  // Same cadence as session.js. Keep the first QR request out of the WHEP handshake.
  async function refresh() {
    session.request = new AbortController();
    try {
      const item = await getJson(path, session.request);
      if (tracked !== session) return;
      if (!item || ["Stopping", "Completed", "Failed"].includes(item.state)) {
        stopTracking();
        return;
      }
      updateCamera(session, item);
    } catch {
      if (tracked !== session) return;
      camera.hidden = true;
    }
    session.timer = setTimeout(refresh, 3000);
  }
  session.timer = setTimeout(refresh, 3000);
}

async function sendCommand(button, command) {
  const session = tracked;
  if (!session || camera.hidden || button.disabled) return;
  button.disabled = true;
  const request = new AbortController();
  const timer = setTimeout(() => request.abort(), 3000);
  let error;
  try {
    const response = await fetch(session.path + "/camera", {
      method:"POST", headers:{"Content-Type":"application/json"}, body:JSON.stringify(command),
      credentials:"omit", redirect:"error", signal:request.signal
    });
    if (tracked !== session) return;
    if (response.status === 409) stopTracking();
    else if (response.status === 429) error = "Trop de commandes, patiente un instant.";
    else if (!response.ok) throw new Error();
  } catch {
    error = "Envoi de la commande incertain. Vérifie la vidéo.";
  } finally {
    clearTimeout(timer);
    button.disabled = false;
  }
  if (error && tracked === session) {
    session.errorUntil = Date.now() + 3000;
    cameraStatus.textContent = error;
  }
}

async function initialize() {
  // On Kapsule Caddy serves this page at the relay's exact session URL.
  if (fromQr) {
    document.querySelector("header").hidden = true;
    document.getElementById("installation").hidden = true;
    allowedOrigins.add(location.origin);
    field.value = location.origin + location.pathname;
    await connect();
    return;
  }
  try {
    const config = await getJson("/api/public/config");
    for (const relay of config.relays ?? [config.relay]) allowedOrigins.add(new URL(relay).origin);
    if (!allowedOrigins.size) {
      showStatus("Aucun relais vidéo prêt. Recharge la page dans quelques secondes.", "error");
      return;
    }
    const session = new URLSearchParams(location.search).get("session");
    if (session) {
      if (!/^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(session)) throw new Error();
      const path = "/api/public/sessions/" + session.toLowerCase();
      const item = await getJson(path);
      if (!item) { showStatus("Session introuvable. Demande un nouveau lien de lecture.", "error"); return; }
      if (item.state === "Failed" || item.state === "Completed") {
        showStatus("Cette session est terminée ou en échec. Ouvre le lecteur d’une nouvelle session.", "error");
        return;
      }
      field.value = item.readUrl;
      trackSession(path, item);
      if (item.state === "Streaming") showStatus("Le flux est disponible. Appuie sur Se connecter.", "success");
      else showStatus("La session n’est pas encore en diffusion. Vérifie son état avant de te connecter.");
    } else showStatus("Ouvre le lien Lecteur mobile depuis une session en diffusion, ou saisis son adresse de lecture.");
  } catch { showStatus("Serveur inaccessible. Reconnecte-toi au réseau puis recharge la page.", "error"); }
}

function closePlayer() {
  stopTracking();
  closePlayback();
}

function closePlayback() {
  const stream = active;
  active = null;
  if (stream) {
    clearTimeout(stream.timer);
    stream.controller.abort();
    stream.peer.close();
    if (stream.resource) {
      const cleanup = new AbortController();
      const timer = setTimeout(() => cleanup.abort(), 5000);
      fetch(stream.resource, {method:"DELETE", credentials:"omit", redirect:"error", signal:cleanup.signal})
        .catch(() => {}).finally(() => clearTimeout(timer));
    }
  }
  video.pause();
  video.srcObject = null;
  form.hidden = false;
  video.hidden = sound.hidden = disconnect.hidden = true;
  if (!frame.hidden) frame.src = "about:blank";
  frame.hidden = true;
}

function fail(stream) {
  if (stream !== active) return;
  closePlayer();
  showStatus("Flux indisponible. Attends la diffusion, puis réessaie ou ouvre le lecteur MediaMTX.", "error");
}

async function readWhep(base) {
  const peer = new RTCPeerConnection();
  const stream = {peer, controller:new AbortController()};
  active = stream;
  stream.timer = setTimeout(() => fail(stream), 20000);
  const media = new MediaStream();
  video.muted = true;
  video.srcObject = media;
  peer.ontrack = event => {
    if (active !== stream) return;
    media.addTrack(event.track);
    event.track.onended = () => fail(stream);
    if (event.track.kind === "video") {
      video.hidden = false;
      video.play().catch(() => {
        if (active === stream) showStatus("Appuie sur Lecture dans la vidéo.");
      });
    }
  };
  peer.oniceconnectionstatechange = () => {
    if (peer.iceConnectionState === "failed") fail(stream);
  };
  peer.addTransceiver("video", {direction:"recvonly"});
  peer.addTransceiver("audio", {direction:"recvonly"});
  // Send a complete offer. The public relay advertises its own ICE address, no external STUN service.
  await peer.setLocalDescription(await peer.createOffer());
  if (active !== stream) return;
  if (peer.iceGatheringState !== "complete") {
    await new Promise(resolve => {
      peer.onicegatheringstatechange = () => { if (peer.iceGatheringState === "complete") resolve(); };
      stream.controller.signal.addEventListener("abort", resolve, {once:true});
    });
  }
  if (active !== stream) return;
  const endpoint = base + "/whep";
  const response = await fetch(endpoint, {
    method:"POST", headers:{"Content-Type":"application/sdp"}, body:peer.localDescription.sdp,
    credentials:"omit", redirect:"error", cache:"no-store", signal:stream.controller.signal
  });
  if (response.status !== 201) throw new Error();
  const resource = response.headers.get("Location");
  if (resource) {
    const url = new URL(resource, endpoint);
    if (url.href.startsWith(endpoint + "/") && !url.search && !url.hash) stream.resource = url.href;
  }
  const sdp = await response.text();
  if (active === stream) await peer.setRemoteDescription({type:"answer", sdp});
}

async function connect() {
  let target, path, session;
  try {
    target = new URL(field.value);
    path = target.pathname.replace(/\/$/, "");
    session = path.match(sessionPath)?.slice(1).join("-");
    if (!allowedOrigins.has(target.origin) || target.username || target.password || target.search || target.hash ||
        (path !== "/test" && !session)) throw new Error();
  } catch {
    showStatus("Utilise l’adresse de lecture d’un relais autorisé, terminée par /test ou /session-….", "error");
    return;
  }
  if (!navigator.onLine) { showStatus("Tu es hors ligne. Reconnecte-toi au réseau.", "error"); return; }
  closePlayback();
  trackSession(session ? "/api/public/sessions/" + session : null);
  const base = target.origin + path;
  form.hidden = fromQr;
  direct.href = base + "/";
  direct.hidden = disconnect.hidden = false;
  showStatus("Connexion à la vidéo…");
  if (target.protocol !== "https:" || !window.RTCPeerConnection || !RTCPeerConnection.prototype.addTransceiver) {
    frame.src = direct.href + "?autoplay=true&muted=true&playsInline=true&controls=true";
    frame.hidden = false;
    showStatus("Utilise les commandes de la vidéo pour activer le son.");
    return;
  }
  const playback = readWhep(base);
  const stream = active;
  try { await playback; } catch { fail(stream); }
}

video.addEventListener("loadeddata", () => {
  if (!active) return;
  clearTimeout(active.timer);
  sound.hidden = !video.muted;
  if (video.paused) showStatus("Appuie sur Lecture dans la vidéo.");
  else showStatus("Diffusion en cours.", "success");
});
video.addEventListener("volumechange", () => { sound.hidden = !active || video.hidden || !video.muted; });
sound.addEventListener("click", () => {
  // Safari requires unmuting and play() inside the same user gesture.
  video.muted = false;
  video.play().catch(() => { showStatus("Appuie sur Lecture dans la vidéo pour écouter la partie."); });
});
form.addEventListener("submit", event => { event.preventDefault(); connect(); });
disconnect.addEventListener("click", () => {
  closePlayer();
  direct.hidden = true;
  showStatus("Lecture déconnectée.");
  field.focus();
});
window.addEventListener("pagehide", closePlayer);
window.addEventListener("offline", () => {
  closePlayer();
  showStatus("Connexion perdue. Reconnecte-toi puis appuie sur Se connecter.", "error");
});
if (!fromQr && "serviceWorker" in navigator) navigator.serviceWorker.register("/sw.js").catch(() => {});
initialize();

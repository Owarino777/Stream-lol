"use strict";
const field = document.getElementById("stream-url");
const form = document.getElementById("connect-form");
const feedback = document.getElementById("player-status");
const video = document.getElementById("video");
const frame = document.getElementById("relay");
const sound = document.getElementById("sound");
const disconnect = document.getElementById("disconnect");
const direct = document.getElementById("direct");
const allowedOrigins = new Set();
const fromQr = /^\/session-[0-9a-f]{32}$/.test(location.pathname);
let active = null;

function showStatus(text, className = "") {
  feedback.className = className;
  feedback.textContent = text;
}

async function getJson(path) {
  const request = new AbortController();
  const timer = setTimeout(() => request.abort(), 10000);
  try {
    const response = await fetch(path, {cache:"no-store", signal:request.signal});
    if (response.status === 404) return null;
    if (!response.ok) throw new Error();
    return await response.json();
  } finally { clearTimeout(timer); }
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
      if (!/^[0-9a-f-]{36}$/i.test(session)) throw new Error();
      const item = await getJson("/api/public/sessions/" + session);
      if (!item) { showStatus("Session introuvable. Demande un nouveau lien de lecture.", "error"); return; }
      if (item.state === "Failed" || item.state === "Completed") {
        showStatus("Cette session est terminée ou en échec. Ouvre le lecteur d’une nouvelle session.", "error");
        return;
      }
      field.value = item.readUrl;
      if (item.state === "Streaming") showStatus("Le flux est disponible. Appuie sur Se connecter.", "success");
      else showStatus("La session n’est pas encore en diffusion. Vérifie son état avant de te connecter.");
    } else showStatus("Ouvre le lien Lecteur mobile depuis une session en diffusion, ou saisis son adresse de lecture.");
  } catch { showStatus("Serveur inaccessible. Reconnecte-toi au réseau puis recharge la page.", "error"); }
}

function closePlayer() {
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
  let target;
  try {
    target = new URL(field.value);
    if (!allowedOrigins.has(target.origin) || target.username || target.password || target.search || target.hash ||
        !/^\/(test|session-[0-9a-f]{32})\/?$/.test(target.pathname)) throw new Error();
  } catch {
    showStatus("Utilise l’adresse de lecture d’un relais autorisé, terminée par /test ou /session-….", "error");
    return;
  }
  if (!navigator.onLine) { showStatus("Tu es hors ligne. Reconnecte-toi au réseau.", "error"); return; }
  closePlayer();
  const base = target.origin + target.pathname.replace(/\/$/, "");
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

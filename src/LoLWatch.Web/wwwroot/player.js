"use strict";
const field = document.getElementById("stream-url");
const status = document.getElementById("player-status");
const frame = document.getElementById("video");
const allowedOrigins = new Set();
async function initialize() {
  try {
    const config = await fetch("/api/public/config", {cache:"no-store"}).then(r => { if (!r.ok) throw new Error(); return r.json(); });
    const relays = config.relays ?? [config.relay];
    for (const relay of relays) allowedOrigins.add(new URL(relay).origin);
    field.value = "";
    if (!allowedOrigins.size) {
      status.textContent = "Aucun relais vidéo prêt. Recharge la page dans quelques secondes.";
      return;
    }
    const session = new URLSearchParams(location.search).get("session");
    if (session) {
      if (!/^[0-9a-f-]{36}$/i.test(session)) throw new Error();
      const response = await fetch("/api/public/sessions/" + session, {cache:"no-store"});
      if (!response.ok) { status.textContent = "Session introuvable. Demande un nouveau lien de lecture."; return; }
      const item = await response.json();
      if (item.state === "Failed" || item.state === "Completed") {
        status.textContent = "Cette session est terminée ou en échec. Reviens aux Observations et ouvre le lecteur d’une nouvelle session en diffusion.";
        return;
      }
      field.value = item.readUrl;
      status.textContent = item.state === "Streaming" ? "Le flux est disponible. Appuie sur Se connecter." : "La session n’est pas encore en diffusion. Vérifie son état avant de te connecter.";
    } else status.textContent = "Ouvre le lien Lecteur mobile depuis une session en diffusion, ou saisis son adresse de lecture.";
  } catch { status.textContent = "Serveur inaccessible. Reconnecte-toi au réseau puis recharge la page."; }
}
document.getElementById("connect-form").addEventListener("submit", event => {
  event.preventDefault();
  try {
    const target = new URL(field.value);
    if (!allowedOrigins.has(target.origin) || target.username || target.password || target.search || target.hash || !/^\/(test|session-[0-9a-f]{32})\/?$/.test(target.pathname))
      throw new Error("Utilise l’adresse de lecture d’un relais autorisé, terminée par /test ou /session-….");
    if (!navigator.onLine) throw new Error("Tu es hors ligne. Reconnecte-toi au réseau avant de lancer la vidéo.");
    frame.src = target.href + "?autoplay=false&muted=true";
    frame.hidden = false; document.getElementById("disconnect").hidden = false;
    status.textContent = "Lecteur chargé. Appuie sur Lecture dans la vidéo ; active le son si nécessaire.";
  } catch (error) { status.textContent = error.message; }
});
document.getElementById("disconnect").addEventListener("click", () => {
  frame.src = "about:blank"; frame.hidden = true; document.getElementById("disconnect").hidden = true;
  status.textContent = "Lecture déconnectée.";
});
window.addEventListener("offline", () => { status.textContent = "Connexion réseau perdue. Reconnecte-toi puis appuie sur Se connecter."; });
if ("serviceWorker" in navigator) navigator.serviceWorker.register("/sw.js").catch(() => {});
initialize();

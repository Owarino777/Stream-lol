"use strict";
const state = document.getElementById("session-state");
function showState(value) {
  const label = states[value] || "État inconnu";
  if (state.dataset.state !== value) state.dataset.state = value;
  if (state.textContent !== label) state.textContent = label;
}
showState(state.dataset.state);
let pending = false;
const timer = setInterval(async () => {
  if (pending) return;
  pending = true;
  const controller = new AbortController();
  const timeout = setTimeout(() => controller.abort(), 9000);
  try {
    const response = await fetch("/api/public/sessions/" + state.dataset.id, {
      cache: "no-store", signal: controller.signal
    });
    if (response.status === 404) {
      delete state.dataset.state;
      state.textContent = "Cette session n’est plus disponible.";
      clearInterval(timer);
      return;
    }
    if (!response.ok) throw new Error();
    const session = await response.json();
    showState(session.state);
    if (session.state === "Completed") clearInterval(timer);
  } catch {
    delete state.dataset.state;
    const message = "Serveur inaccessible. Nouvelle tentative automatique…";
    if (state.textContent !== message) state.textContent = message;
  } finally {
    clearTimeout(timeout);
    pending = false;
  }
}, 3000);

"use strict";
const CACHE = "lol-watch-shell-v4";
const SHELL = [
  "/player.html", "/player.js", "/camera.js", "/style.css", "/icon.svg", "/icon-192.png", "/icon-512.png", "/manifest.webmanifest",
  "/fonts/cinzel-latin-600-normal.woff2", "/fonts/cinzel-latin-700-normal.woff2",
  "/fonts/inter-latin-400-normal.woff2", "/fonts/inter-latin-600-normal.woff2", "/fonts/inter-latin-700-normal.woff2"
];
self.addEventListener("install", event => { event.waitUntil(caches.open(CACHE).then(cache => cache.addAll(SHELL))); self.skipWaiting(); });
self.addEventListener("activate", event => event.waitUntil(caches.keys().then(keys => Promise.all(keys.filter(key => key !== CACHE).map(key => caches.delete(key)))).then(() => self.clients.claim())));
self.addEventListener("fetch", event => {
  const url = new URL(event.request.url);
  if (event.request.method !== "GET" || url.origin !== location.origin || !SHELL.includes(url.pathname)) return;
  event.respondWith(fetch(event.request).then(response => {
    if (response.ok) { const copy = response.clone(); caches.open(CACHE).then(cache => cache.put(url.pathname, copy)); }
    return response;
  }).catch(() => caches.match(url.pathname)));
});

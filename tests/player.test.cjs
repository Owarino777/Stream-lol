// Run offline with node --test tests/player.test.cjs. No camera, browser or relay.
const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

const root = path.join(__dirname, "../src/LoLWatch.Web/wwwroot");
const player = fs.readFileSync(path.join(root, "player.js"), "utf8");
const html = fs.readFileSync(path.join(root, "player.html"), "utf8");
const origin = "https://video.example.com";
const stream = "/session-" + "0".repeat(32);
const id = "00000000-0000-0000-0000-000000000000";
const sessionPath = "/api/public/sessions/" + id;
const settle = () => new Promise(resolve => setImmediate(resolve));

function load(qr = true, session = null, command = () => ({status:202, ok:true})) {
  const elements = {};
  const requests = [];
  const peers = [];
  const timers = new Map();
  async function tick() {
    for (const [fn, delay] of [...timers]) {
      if (delay !== 3000) continue;
      timers.delete(fn);
      fn();
    }
    await settle();
  }
  function element(id) {
    return elements[id] ??= {
      hidden: true, muted: true, paused: true, value: "",
      addEventListener(name, fn) { this[name] = fn; },
      focus() {},
      pause() { this.paused = true; },
      async play() { this.paused = false; this.playedMuted = this.muted; }
    };
  }
  const buttons = [...html.matchAll(/<button type="button" data-action="([a-z]+)"(?: data-player="(\d+)")?>([^<]+)<\/button>/g)]
    .map(([, action, player, textContent]) =>
      Object.assign(element(action + (player ?? "")), {dataset:{action, player}, textContent}));
  element("camera").querySelectorAll = () => buttons;
  class Peer {
    constructor() { peers.push(this); this.iceGatheringState = "complete"; this.tracks = []; }
    addTransceiver(kind, options) { this.tracks.push([kind, options.direction]); }
    async createOffer() { return {type:"offer", sdp:"test offer"}; }
    async setLocalDescription(description) { this.localDescription = description; }
    async setRemoteDescription(description) {
      assert.equal(description.sdp, "test answer");
      this.ontrack({track:{kind:"audio"}});
      this.ontrack({track:{kind:"video"}});
      element("video").loadeddata();
    }
    close() { this.closed = true; }
  }
  const context = {
    URL, URLSearchParams, AbortController, RTCPeerConnection:Peer,
    setTimeout(fn, delay) { timers.set(fn, delay); return fn; },
    clearTimeout(fn) { timers.delete(fn); },
    MediaStream:class { addTrack() {} },
    window:{RTCPeerConnection:Peer, addEventListener() {}}, navigator:{onLine:true},
    document:{getElementById:element, querySelector:element},
    location:new URL(qr ? origin + stream : "https://app.example.com/player.html" + (session ? "?session=" + id : "")),
    async fetch(url, options) {
      requests.push({url, options});
      if (url === "/api/public/config") return {ok:true, json:async () => ({relays:[origin]})};
      if (url === sessionPath) return session ? {ok:true, json:async () => session} : {status:404};
      if (url === sessionPath + "/camera") return command(options);
      return {status:201, headers:{get:() => stream + "/whep/reader-1"}, text:async () => "test answer"};
    }
  };
  vm.runInNewContext(player, context);
  return {elements, requests, peers, tick};
}

test("QR plays inline and muted, sound needs a gesture, disconnect closes WHEP", async () => {
  assert.match(html, /<video [^>]*playsinline muted autoplay/);
  assert.match(html, /id="sound"[^>]*>Activer le son/);
  const {elements, requests, peers} = load();
  await settle();
  assert.equal(requests.length, 1);
  assert.equal(requests[0].url, origin + stream + "/whep");
  assert.equal(requests[0].options.method, "POST");
  assert.equal(requests[0].options.credentials, "omit");
  assert.equal(requests[0].options.body, "test offer");
  assert.deepEqual(peers[0].tracks, [["video","recvonly"], ["audio","recvonly"]]);
  assert.equal(elements.video.playedMuted, true);
  assert.equal(elements.sound.hidden, false);
  elements.sound.click();
  assert.equal(elements.video.playedMuted, false);
  elements.disconnect.click();
  assert.equal(peers[0].closed, true);
  assert.equal(elements.video.srcObject, null);
  assert.equal(requests[1].options.method, "DELETE");
  assert.equal(requests[1].url, origin + stream + "/whep/reader-1");
});

test("mobile form connects only to a declared relay with a public read path", async () => {
  const {elements, requests, peers} = load(false);
  await settle();
  function submit(url) {
    elements["stream-url"].value = url;
    elements["connect-form"].submit({preventDefault() {}});
  }
  for (const url of ["https://other.example.com/test", origin + stream + "/whip", origin + "/test?token=bad",
    "https://user@video.example.com/test", origin + "/test#key"]) submit(url);
  assert.equal(peers.length, 0);
  assert.equal(requests.length, 1);
  submit(origin + stream);
  await settle();
  assert.equal(elements.video.playedMuted, true);
  assert.equal(requests[1].url, origin + stream + "/whep");
  elements.disconnect.click();
});

test("QR shows only an available camera and displays champion names and status as plain text", async () => {
  assert.match(html, /id="camera"[^>]*hidden/);
  assert.match(html, /id="camera-status" role="status"/);
  assert.match(html, /Toute personne qui a ce lien peut piloter la caméra\./);
  const item = {state:"Streaming", camera:null};
  const {elements, requests, tick} = load(true, item);
  await settle();
  await tick();
  assert.equal(requests[1].url, sessionPath);
  assert.equal(elements.camera.hidden, true);
  item.camera = {available:false};
  await tick();
  assert.equal(elements.camera.hidden, true);
  item.camera = {available:true, message:"<b>Ahri</b>", players:["Ahri", "<i>Zoé</i>"]};
  await tick();
  assert.equal(elements.camera.hidden, false);
  assert.equal(elements["camera-status"].textContent, "<b>Ahri</b>");
  assert.equal(elements.follow1.textContent, "Ahri");
  assert.equal(elements.follow2.textContent, "<i>Zoé</i>");
  assert.equal(elements.follow6.textContent, "Rouge 1");
  assert.equal(elements.follow10.textContent, "Rouge 5");
  item.camera.players = null;
  await tick();
  assert.equal(elements.follow1.textContent, "Bleu 1");
  item.state = "Completed";
  await tick();
  assert.equal(elements.camera.hidden, true);
  const count = requests.length;
  await tick();
  assert.equal(requests.length, count);
  elements.disconnect.click();
});

test("QR sends the slot number only for follow, disabling the button until the response", async () => {
  const {elements, requests, tick} = load(true, {state:"Streaming", camera:{available:true, message:""}});
  await settle();
  await tick();
  for (let player = 1; player <= 10; player++) {
    const button = elements["follow" + player];
    const pending = button.click();
    assert.equal(button.disabled, true);
    await pending;
    assert.equal(button.disabled, false);
    const {url, options} = requests.at(-1);
    assert.equal(url, sessionPath + "/camera");
    assert.equal(options.method, "POST");
    assert.equal(options.headers["Content-Type"], "application/json");
    assert.deepEqual(JSON.parse(options.body), {action:"follow", player});
  }
  for (const action of ["mode", "attach", "pause", "back", "forward", "faster", "slower", "interface",
    "scoreboard", "minimap", "healthbars", "fog"]) {
    await elements[action].click();
    assert.deepEqual(JSON.parse(requests.at(-1).options.body), {action});
  }
  elements.disconnect.click();
  assert.equal(elements.camera.hidden, true);
  const count = requests.length;
  await tick();
  assert.equal(requests.length, count);
});

test("admin link reuses session status, displays 429 and hides the camera on 409", async () => {
  const item = {state:"Streaming", readUrl:origin + stream, camera:{available:true, message:"Prête"}};
  let status = 429;
  const {elements, requests, tick} = load(false, item, () => ({status}));
  await settle();
  assert.equal(elements.camera.hidden, false);
  elements["connect-form"].submit({preventDefault() {}});
  await settle();
  assert.equal(elements.camera.hidden, false);
  await tick();
  assert.equal(requests.filter(request => request.url === sessionPath).length, 2);
  await elements.pause.click();
  assert.equal(elements["camera-status"].textContent, "Trop de commandes, patiente un instant.");
  assert.equal(elements.pause.disabled, false);
  status = 409;
  await elements.mode.click();
  await tick();
  assert.equal(elements.camera.hidden, true);
  elements.disconnect.click();
});

test("a slow camera command is cancelled after three seconds without replaying it", async () => {
  const {elements, requests, tick} = load(true, {state:"Streaming", camera:{available:true, message:""}},
    ({signal}) => new Promise((resolve, reject) => signal.addEventListener("abort", reject)));
  await settle();
  await tick();
  const pending = elements.pause.click();
  assert.equal(elements.pause.disabled, true);
  await tick();
  await pending;
  assert.equal(elements.pause.disabled, false);
  assert.equal(requests.filter(request => request.url.endsWith("/camera")).length, 1);
  elements.disconnect.click();
});

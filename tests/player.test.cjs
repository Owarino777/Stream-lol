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
const settle = () => new Promise(resolve => setImmediate(resolve));

function load(qr = true) {
  const elements = {};
  const requests = [];
  const peers = [];
  function element(id) {
    return elements[id] ??= {
      hidden: true, muted: true, paused: true, value: "",
      addEventListener(name, fn) { this[name] = fn; },
      focus() {},
      pause() { this.paused = true; },
      async play() { this.paused = false; this.playedMuted = this.muted; }
    };
  }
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
    URL, URLSearchParams, AbortController, setTimeout, clearTimeout, RTCPeerConnection:Peer,
    MediaStream:class { addTrack() {} },
    window:{RTCPeerConnection:Peer, addEventListener() {}}, navigator:{onLine:true},
    document:{getElementById:element, querySelector:element},
    location:new URL(qr ? origin + stream : "https://app.example.com/player.html"),
    async fetch(url, options) {
      requests.push({url, options});
      if (url === "/api/public/config") return {ok:true, json:async () => ({relays:[origin]})};
      return {status:201, headers:{get:() => stream + "/whep/reader-1"}, text:async () => "test answer"};
    }
  };
  vm.runInNewContext(player, context);
  return {elements, requests, peers};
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

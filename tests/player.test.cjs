// Run offline with node --test tests/player.test.cjs. No camera, browser or relay.
const test = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
const vm = require("node:vm");

const root = path.join(__dirname, "../src/LoLWatch.Web/wwwroot");
const camera = fs.readFileSync(path.join(root, "camera.js"), "utf8");
const player = fs.readFileSync(path.join(root, "player.js"), "utf8");
const html = fs.readFileSync(path.join(root, "player.html"), "utf8");
const origin = "https://video.example.com";
const stream = "/session-" + "0".repeat(32);
const id = "00000000-0000-0000-0000-000000000000";
const sessionPath = "/api/public/sessions/" + id;
const settle = () => new Promise(resolve => setImmediate(resolve));

function dom() {
  const elements = {};
  function createElement(tagName) {
    return {
      tagName, children:[], dataset:{}, value:"", textContent:"", open:false, hidden:false, disabled:false,
      setAttribute(name, value) { this[name] = value; },
      addEventListener(name, fn) { this[name] = fn; },
      focus() {},
      append(...children) { for (const child of children) this.insertBefore(child, null); },
      replaceChildren(...children) { this.children = []; this.append(...children); },
      insertBefore(child, next) {
        child.parent = this;
        this.children.splice(next ? this.children.indexOf(next) : this.children.length, 0, child);
      },
      remove() { this.parent.children.splice(this.parent.children.indexOf(this), 1); },
      closest(selector) { return selector.split(", ").includes(tagName) ? this : null; }
    };
  }
  function element(id) {
    return elements[id] ??= Object.assign(createElement(id), {
      hidden:true, muted:true, paused:true,
      pause() { this.paused = true; },
      async play() { this.paused = false; this.playedMuted = this.muted; }
    });
  }
  return {elements, element, document:{getElementById:element, querySelector:element, createElement}};
}
function descendants(node) {
  return node.children.flatMap(child => [child, ...descendants(child)]);
}

function load(qr = true, session = null, command = () => ({status:202, ok:true}), query = "") {
  const {elements, element, document} = dom();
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
    window:{RTCPeerConnection:Peer, addEventListener(name, fn) { this[name] = fn; }}, navigator:{onLine:true},
    document,
    location:new URL(qr ? origin + stream : "https://app.example.com/player.html" + (session ? "?session=" + id + query : "")),
    async fetch(url, options) {
      requests.push({url, options});
      if (url === "/api/public/config") return {ok:true, json:async () => ({relays:[origin]})};
      if (url === sessionPath) return session ? {ok:true, json:async () => session} : {status:404};
      if (url === sessionPath + "/camera") return command(options);
      return {status:201, headers:{get:() => stream + "/whep/reader-1"}, text:async () => "test answer"};
    }
  };
  vm.createContext(context);
  vm.runInContext(camera, context);
  vm.runInContext(player, context);
  for (const button of descendants(elements.camera).filter(node => node.tagName === "button")) {
    elements[button.dataset.action + (button.dataset.player ?? "")] = button;
  }
  function press(key, code, target = document.createElement("body"), flags = {}) {
    let prevented = false;
    context.window.keydown({key, code, target, preventDefault() { prevented = true; }, ...flags});
    return prevented;
  }
  return {elements, requests, peers, tick, press, document};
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

test("QR on the site connects to the configured relay with the same camera", async () => {
  const item = {state:"Streaming", readUrl:origin + stream, camera:{available:true, message:"Prête"}};
  const {elements, requests} = load(false, item, undefined, "&qr=1");
  await settle();
  assert.equal(elements.video.playedMuted, true);
  assert.equal(elements.camera.hidden, false);
  await elements.pause.click();
  assert.equal(requests.at(-1).url, sessionPath + "/camera");
  elements.disconnect.click();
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

test("the player, admin and public QR page load the same external camera script", () => {
  for (const [file, script] of [["player.html", "player"], ["index.html", "app"], ["../Sessions/SessionPage.cs", "session"]]) {
    const source = fs.readFileSync(path.join(root, file), "utf8");
    const shared = source.indexOf('<script src="/camera.js" defer>');
    assert.ok(shared >= 0 && shared < source.indexOf('<script src="/' + script + '.js" defer>'));
  }
  assert.match(fs.readFileSync(path.join(root, "sw.js"), "utf8"), /"\/camera\.js"/);
  assert.match(html, /\[H\] aide/);
});

test("player shortcuts leave text entry, native controls, repeats, modifiers and stop alone", async () => {
  const item = {state:"Streaming", readUrl:origin + stream, camera:{available:true, message:"Prête"}};
  const {elements, requests, press, document} = load(false, item);
  await settle();
  const count = requests.length;
  for (const tag of ["input", "select", "textarea"]) {
    assert.equal(press("c", "KeyC", document.createElement(tag)), false);
    assert.equal(press("H", "KeyH", document.createElement(tag)), false);
  }
  assert.equal(press(" ", "Space", document.createElement("button")), false);
  assert.equal(press("c", "KeyC", {isContentEditable:true}), false);
  for (const flag of ["repeat", "ctrlKey", "altKey", "metaKey", "isComposing"])
    assert.equal(press("c", "KeyC", undefined, {[flag]:true}), false);
  assert.equal(press("S", "KeyS"), false);
  assert.equal(press("h", "KeyH"), true);
  assert.equal(elements["camera-help"].open, true);
  assert.equal(requests.length, count);
  for (const [key, code, action, player] of [
    ["&", "Digit1", "follow", 1], ["-", "Digit6", "follow", 6], ["0", "Numpad0", "follow", 10],
    ["C", "KeyC", "mode"], ["l", "KeyL", "attach"], [" ", "Space", "pause"],
    ["ArrowLeft", "ArrowLeft", "back"], ["ArrowRight", "ArrowRight", "forward"],
    ["+", "NumpadAdd", "faster"], ["-", "NumpadSubtract", "slower"],
    ["i", "KeyI", "interface"], ["t", "KeyT", "scoreboard"], ["m", "KeyM", "minimap"],
    ["b", "KeyB", "healthbars"], ["f", "KeyF", "fog"]
  ]) {
    assert.equal(press(key, code), true);
    assert.equal(requests.at(-1).url, sessionPath + "/camera");
    assert.deepEqual(JSON.parse(requests.at(-1).options.body), player ? {action, player} : {action});
    await settle();
  }
  elements.disconnect.click();
  assert.equal(press("c", "KeyC"), false);
});

async function dashboard(data, testStreamOnly = false) {
  const {elements, element, document} = dom();
  const requests = [];
  let refresh;
  const context = vm.createContext({
    document, navigator:{}, window:{}, AbortController, setTimeout, clearTimeout,
    crypto:require("node:crypto").webcrypto,
    setInterval(fn) { refresh = fn; }, clearInterval() {},
    async fetch(url, options) {
      requests.push({url, options});
      if (url === "/api/public/config") return {ok:true, json:async () => ({testStreamOnly})};
      if (options.method === "POST") return {ok:true, status:204};
      if (url === "/api/admin/agents") return {ok:true, json:async () => data.agents};
      if (url === "/api/admin/sessions?withCapacity=true")
        return {ok:true, json:async () => ({sessions:data.sessions, activeSessions:1, maxActiveSessions:6})};
      throw new Error(url);
    }
  });
  for (const file of ["session-states.js", "camera.js", "app.js"])
    vm.runInContext(fs.readFileSync(path.join(root, file), "utf8"), context);
  element("access").value = "test-access";
  await element("login-form").submit({preventDefault() {}});
  return {elements, requests, refresh};
}

test("admin preserves independent collapsible cameras and sends public commands without the admin key", async () => {
  const first = {id, player:"A", state:"Streaming", camera:{available:true, players:["<i>Vi</i>"], message:"<b>Vi</b>"}};
  const second = {...first, id:id.slice(0, -1) + "1", player:"B", camera:null};
  const data = {agents:[], sessions:[first, second, {...first, id:"starting", state:"Starting"}]};
  const {elements, requests, refresh} = await dashboard(data);
  const panels = () => descendants(elements.sessions).filter(node => node.tagName === "details");
  assert.equal(panels().length, 2);
  const [a, b] = panels();
  assert.equal(a.open, false);
  assert.equal(a.children[0].textContent, "Caméra");
  assert.equal(b.children[1].hidden, false);
  assert.equal(b.children[2].hidden, true);
  a.open = true;
  const button = descendants(a).find(node => Number(node.dataset.player) === 1);
  assert.equal(button.textContent, "<i>Vi</i>");
  assert.equal(descendants(a).find(node => node.role === "status").textContent, "<b>Vi</b>");
  first.camera.players = ["Ahri"];
  second.camera = {available:true, message:"OK"};
  await refresh();
  assert.equal(panels()[0], a);
  assert.equal(a.open, true);
  assert.equal(button.textContent, "Ahri");
  b.open = true;
  await descendants(b).find(node => node.dataset.action === "pause").click();
  const {url, options} = requests.at(-1);
  assert.equal(url, "/api/public/sessions/" + second.id + "/camera");
  assert.equal(options.headers.Authorization, undefined);
  assert.equal(options.credentials, "omit");
  assert.deepEqual(JSON.parse(options.body), {action:"pause"});
  first.state = "Stopping";
  await refresh();
  assert.deepEqual(panels(), [b]);
});

test("admin disables both starts without agents, lists free agents only and preserves a missing target", async () => {
  const data = {agents:[], sessions:[]};
  const {elements, requests, refresh} = await dashboard(data);
  assert.equal(elements.create.disabled, true);
  assert.equal(elements["start-test"].disabled, true);
  assert.equal(elements["agents-status"].textContent, "Aucun poste connecté. Ouvre le lanceur sur un PC avec LoL et OBS.");
  const agentId = "abcd" + id.slice(4);
  data.agents = [{id:agentId, label:"Poste abcd (invité)", busy:false, phase:"Accueil", lolReady:true, obsReady:true},
    {id, label:"Poste 0000", busy:true}];
  await refresh();
  assert.equal(elements.create.disabled, false);
  assert.deepEqual(elements.agent.children.map(option => option.value), ["", agentId]);
  elements.agent.value = agentId;
  data.agents = [data.agents[1]];
  data.sessions = [{id, player:"A", state:"Queued", agentId}];
  await refresh();
  assert.equal(elements.agent.value, agentId);
  assert.equal(elements.create.disabled, true);
  assert.ok(descendants(elements.sessions).some(node => node.textContent.includes("Poste abcd déconnecté")));
  data.agents = [{id:agentId, label:"Poste abcd", busy:false}];
  await refresh();
  elements.player.value = "A#EUW";
  await elements["create-form"].submit({preventDefault() {}});
  const request = requests.find(item => item.url === "/api/admin/sessions");
  assert.equal(JSON.parse(request.options.body).agentId, agentId);
  const test = await dashboard(data, true);
  test.elements.agent.value = agentId;
  await test.elements["start-test"].click();
  const testRequest = test.requests.find(item => item.url === "/api/admin/test-sessions");
  assert.equal(JSON.parse(testRequest.options.body).agentId, agentId);
});

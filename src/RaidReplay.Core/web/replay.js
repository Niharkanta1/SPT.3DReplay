// ---- The raid

const Tints = { Player: [.2, .8, .45], USEC: [.25, .52, .95], BEAR: [.9, .25, .2], Scav: [.88, .68, .2], Boss: [.55, .2, .62], Guard: [.72, .42, .72], Cultist: [.45, .45, .55], Raider: [.2, .55, .58], Special: [.55, .55, .5] };
const css = tint => `rgb(${tint.map(v => Math.round(v * 255))})`;
const clock = t => `${Math.floor(t / 60)}:${String(Math.floor(t % 60)).padStart(2, "0")}`;
const Size = 6, ShotSize = 7;

class Actor {
  constructor(from) {
    Object.assign(this, from); this.count = this.points.length / Size; this.tint = Tints[this.kind] ?? Tints.Special; this.hint = 0; this.turn = 0; this.shots = []; this.last = this.points[(this.count - 1) * Size];
    this.dies = this.fate === "died" ? this.end : Infinity; this.leaders = [];
  }

  /** The number of the last point before this time. */
  index(time) {
    const p = this.points; let i = this.hint;
    if (p[i * Size] > time || i + 8 < this.count && p[(i + 8) * Size] < time) { let a = 0, b = this.count - 1; while (a < b) { const m = (a + b + 1) >> 1; if (p[m * Size] <= time) a = m; else b = m - 1; } i = a; }
    while (i + 1 < this.count && p[(i + 1) * Size] <= time) i++;
    return this.hint = i;
  }

  /** Where it is, in the coordinates of the page. */
  where(time) {
    const p = this.points, i = this.index(time), a = i * Size, b = Math.min(i + 1, this.count - 1) * Size, long = p[b] - p[a], k = long > 0 ? Math.min(1, Math.max(0, (time - p[a]) / long)) : 0;
    const mix = n => p[a + n] + (p[b + n] - p[a + n]) * k;
    return { x: mix(1), y: mix(2), z: -mix(3), state: p[a + 4], text: this.texts[p[a + 5]] };
  }

  present(time) { return time >= this.points[0] && time <= Math.max(this.end, this.last); }

  /** Where it looks, as an angle around Y: along its way, or along its last shot. */
  heading(time) {
    let a = 0, b = this.shots.length; while (a < b) { const m = (a + b) >> 1; if (this.shots[m][0] <= time) a = m + 1; else b = m; }
    if (a > 0 && time - this.shots[a - 1][0] < 2) return this.shots[a - 1][1];
    const p = this.points, i = this.index(time);
    for (let k = i; k >= Math.max(0, i - 12); k--) { const q = Math.min(k + 1, this.count - 1) * Size, o = k * Size, dx = p[q + 1] - p[o + 1], dz = p[q + 3] - p[o + 3]; if (dx * dx + dz * dz > .25) return Math.atan2(-dz, dx); }
    return null;
  }

  leader(time) { let who = 0; for (const [t, leader] of this.leaders) if (t <= time) who = leader; return who; }
}

// ---- What the page shows

const state = { time: 0, playing: false, speed: 1, chosen: null, level: "auto", showing: null, camera: "free", eye: { x: 0, y: 0, z: 0, far: 300, turn: .5, tilt: .9 }, keys: new Set(), hidden: new Set() };
let raid, actors = [], byId = new Map(), world = null, placeNames = [], painter, parts = [], area = [0, 0, 1, 1], views = new Map(), labels = new Map(), stairsWait = null;
const canvas = $("view");
window.replay = { state, get actors() { return actors; }, get world() { return world; } };

start().catch(error => { console.error(error); say("The replay could not be shown: " + error.message); });

function say(text) { $("note").textContent = text; $("note").hidden = !text; }

async function start() {
  painter = new Painter(canvas);
  raid = DATA.files ? JSON.parse(new TextDecoder().decode(await unpack(await load("replay")))) : await (await fetch(DATA.replay)).json();
  actors = raid.actors.map(from => new Actor(from)); byId = new Map(actors.map(actor => [actor.id, actor]));
  for (let i = 0; i < raid.shots.length; i += ShotSize) byId.get(raid.shots[i + 1])?.shots.push([raid.shots[i], (raid.shots[i + 5] - 90) * Math.PI / 180, i]);
  for (let i = 0; i < raid.squads.length; i += 3) byId.get(raid.squads[i + 1])?.leaders.push([raid.squads[i], raid.squads[i + 2]]);
  if (DATA.model) world = await World.open();
  // A map without names is still a map.
  if (world) placeNames = await load("labels.json").then(bytes => sortNames(JSON.parse(new TextDecoder().decode(bytes))), () => []);
  $("placesLabel").hidden = !placeNames.length;
  const from = new URLSearchParams(location.hash.slice(1)), before = from.get("who") ? byId.get(Number(from.get("who"))) : null;
  if (from.has("t")) state.time = Math.min(raid.end, Math.max(0, Number(from.get("t")) || 0));
  build(); choose(before ?? actors.find(actor => actor.you) ?? actors[0]);
  if (world) { const s = world.info.sheet; area = [s.minX, s.minZ, s.width, s.height]; whole(); if (before) goTo(before); await show(want()); say(""); }
  else { whole(); say("There is no 3D model of this map yet. The tracks are shown without it."); setTimeout(() => say(""), 6000); }
  requestAnimationFrame(frame);
}

// ---- Which part of the map

const levelName = k => { const levels = world.info.levels, ground = levels.findIndex(level => level.floor === world.info.ground), n = k - ground; return (n === 0 ? "Ground level" : n > 0 ? `${n} up` : `${-n} down`) + ` (${Math.round(levels[k].floor)} m)`; };

function want() {
  if (state.level !== "auto") return state.level;
  const levels = world.info.levels, at = state.chosen?.where(state.time), y = at ? at.y : world.info.ground; let best = 0;
  // Crates and rubble belong to the floor they stand on, so the next one begins only just below its height.
  const margin = gap => gap > 6.5 ? 2.5 : gap < 3.3 ? 1 : .8, own = floors => floors.reduce((best, floor, k) => k && y >= floor - margin(floor - floors[k - 1]) ? floor : best, floors[0]);
  // Each building has its own floors. Elsewhere the open ground is never cut, so the main level will do.
  const nearest = floor => levels.reduce((best, level, k) => Math.abs(level.floor - floor) < Math.abs(levels[best].floor - floor) ? k : best, 0);
  if (world.info.stacks) { const stack = at && world.stackAt(at.x, -at.z); return String(nearest(stack ? own(stack) : world.info.ground)); }
  best = levels.findIndex(level => level.floor === own(levels.map(level => level.floor)));
  return String(best);
}

/** Makes and shows a view: "outside", "all" or the number of a level. */
async function show(view) {
  if (state.showing === view) return;
  state.showing = view;
  if (!views.has(view)) views.set(view, make(view));
  const made = await views.get(view);
  if (state.showing === view) parts = made;
}

/** Each picture is sent to the graphics card once. */
const sheets = new Map();
function sheet(name) { if (!sheets.has(name)) sheets.set(name, load(name + ".jpg").then(bytes => painter.texture(bytes))); return sheets.get(name); }

async function make(view) {
  const outside = await sheet("outside"), none = world.bottom() + 1e4, part = (picture, quads) => ({ sheet: picture, outside, mesh: painter.mesh(quads) });
  if (view === "outside") return [part(outside, world.surface(world.outside, world.outsideKinds)), part(outside, world.trees(world.outside, none))];
  if (view === "all") {
    const levels = world.info.levels, ground = levels.findIndex(level => level.floor === world.info.ground), all = [...await views.get(String(ground)) ?? await (views.set(String(ground), make(String(ground))), views.get(String(ground)))];
    for (let k = ground + 1; k < levels.length; k++) {
      const level = await world.level(k), s = await sheet(level.name);
      all.push(part(s, world.surface(level.heights, level.kinds, i => level.kinds[i] === 1)), part(s, world.boxes(level)));
    }
    return all;
  }
  const level = await world.level(Number(view)), s = await sheet(level.name);
  return [part(s, world.surface(level.heights, level.kinds, null, level.looks)), part(s, world.boxes(level)), part(s, world.trees(level.heights, level.floor + Cut))];
}

// ---- Panels

/* The kind and number stay, because two scavs can have the same name. Bosses are called by their name already. */
const called = actor => $("named").value !== "simple" && actor.nick && actor.kind !== "Boss" ? `${actor.name} · ${actor.nick}` : actor.name;
function rename() {
  for (const actor of actors) actor.button.textContent = actor.button.title = called(actor);
  for (const kill of raid.kills) {
    const by = byId.get(kill.by), victim = byId.get(kill.victim);
    const dye = (actor, text) => { const b = document.createElement("b"); b.textContent = text; if (actor) b.style.color = `color-mix(in oklab, ${css(actor.tint)} 65%, #fff)`; return b; }, dead = dye(victim, victim ? called(victim) : "somebody");
    kill.button.lastChild.replaceChildren(...by && by === victim ? [dead, " died by their own hand"] : [dye(by, by ? called(by) : kill.cause.includes("by a human") ? "A player" : "Somebody"), " killed ", dead]);
  }
}

function build() {
  try { $("named").value = localStorage.getItem("outrider3dreplay-names") || "full"; } catch { /* Shown then. */ }
  if (!$("named").value) $("named").value = "full";
  $("named").onchange = () => { try { localStorage.setItem("outrider3dreplay-names", $("named").value); } catch { /* Not remembered then. */ } rename(); canvas.focus(); };
  const names = { sandbox: "Ground Zero", factory4: "Factory", tarkovstreets: "Streets", bigmap: "Customs", rezervbase: "Reserve", laboratory: "The Lab" }, map = raid.map.replace(/_(high|start|day|night)$/, "");
  const place = names[map.toLowerCase()] ?? map; $("title").textContent = place; document.title = `${place}: Outrider 3D Replay`;
  if (DATA.other) {
    // The flat map goes on at the same moment with the same person.
    $("other").href = DATA.other; $("other").hidden = false;
    $("other").onclick = () => { $("other").href = `${DATA.other}#t=${state.time.toFixed(1)}&who=${state.chosen?.id ?? ""}`; };
  }
  if (DATA.export) {
    $("export").href = DATA.export; $("export").hidden = false;
    $("export").onclick = () => { $("export").href = `${DATA.export}?t=${state.time.toFixed(1)}`; };
  }
  if (DATA.home) { $("home").href = DATA.home; $("home").hidden = false; }
  if (world) {
    const add = (value, text) => $("level").add(new Option(text, value));
    add("auto", "Floor of the chosen one"); add("outside", "Outside with roofs"); add("all", "All floors"); for (let k = world.info.levels.length - 1; k >= 0; k--) add(String(k), levelName(k));
    $("level").onchange = event => { state.level = event.target.value; show(want()); canvas.focus(); };
  } else $("level").parentElement.hidden = true;
  $("camera").onchange = event => { state.camera = event.target.value; if (state.camera === "behind") Object.assign(state.eye, { far: 11, tilt: .5 }); else if (state.camera === "follow") state.eye.far = Math.min(state.eye.far, 60); canvas.focus(); };
  $("whole").onclick = () => { whole(); canvas.focus(); };
  $("play").onclick = play; $("speed").onchange = event => { state.speed = Number(event.target.value); canvas.focus(); };
  $("back").onclick = () => jump(-10); $("ahead").onclick = () => jump(10); $("next").onclick = nextKill;
  $("helping").onclick = () => $("help").showModal(); $("shut").onclick = () => $("help").close();
  $("time").max = raid.end; $("time").oninput = event => { state.time = Number(event.target.value); };

  const groups = new Map(); for (const actor of actors) { if (!groups.has(actor.kind)) groups.set(actor.kind, []); groups.get(actor.kind).push(actor); }
  for (const kind of Object.keys(Tints)) {
    const list = groups.get(kind); if (!list) continue;
    const label = document.createElement("label"), box = document.createElement("input"), dot = document.createElement("span"); box.type = "checkbox"; box.checked = true; dot.className = "dot"; dot.style.background = css(Tints[kind]);
    box.onchange = () => { if (box.checked) state.hidden.delete(kind); else state.hidden.add(kind); };
    label.append(box, dot, `${kind === "Player" ? "Players" : kind} (${list.length})`); $("list").append(label);
    for (const actor of list) { const b = actor.button = document.createElement("button"); b.onclick = () => { choose(actor); if (state.camera === "free") goTo(actor); }; $("list").append(b); }
  }
  for (const kill of raid.kills) {
    const b = kill.button = document.createElement("button"), t = document.createElement("time"); t.textContent = clock(kill.time);
    b.append(t, document.createElement("span")); b.title = kill.cause;
    b.onclick = () => watch(kill);
    $("feed").append(b);
  }
  rename();
  if (!raid.kills.length) $("feed").textContent = "Nobody died.";
  new ResizeObserver(ticks).observe($("ticks"));
  new ResizeObserver(() => document.documentElement.style.setProperty("--below", $("top").offsetTop + $("top").offsetHeight + 12 + "px")).observe($("top"));
}

/** Kills as red strokes on the timeline, shots of players as small green ones. */
function ticks() {
  const c = $("ticks"), scale = devicePixelRatio || 1, w = c.width = c.clientWidth * scale, h = c.height = c.clientHeight * scale, d = c.getContext("2d"), x = t => 8 * scale + t / raid.end * (w - 16 * scale);
  d.fillStyle = "#ffffff30"; for (let t = 0; t < raid.end; t += 60) d.fillRect(x(t), h * .75, scale, h * .25);
  d.fillStyle = css(Tints.Player); for (const actor of actors) if (actor.kind === "Player") for (const [t] of actor.shots) d.fillRect(x(t), h * .45, scale, h * .3);
  d.fillStyle = "#e5573f"; for (const kill of raid.kills) d.fillRect(x(kill.time) - scale, 0, 2 * scale, h * .7);
}


// ---- Who somebody is

const SKILLS = [["Reaction", "reaction"], ["Aim speed", "aimSpeed"], ["Accuracy", "accuracy"], ["Sight", "sight"], ["Hearing", "hearing"]], NATURE = [["Aggression", "aggression"], ["Courage", "courage"], ["Composure", "composure"], ["Persistence", "persistence"]];
const SLOTS = { FirstPrimaryWeapon: "Weapon", SecondPrimaryWeapon: "Second weapon", Holster: "Pistol", ArmorVest: "Armour", TacticalVest: "Rig", Headwear: "Head", Earpiece: "Headset", FaceCover: "Face", Eyewear: "Eyes", Backpack: "Backpack" };
const spaced = text => (text || "").replace(/([a-z])([A-Z])/g, "$1 $2");
const piece = (tag, text, ...inside) => { const node = document.createElement(tag); if (text) node.textContent = text; node.append(...inside); return node; };
const facts = rows => piece("dl", "", ...rows.filter(([, value]) => value).flatMap(([name, value]) => [piece("dt", name), piece("dd", String(value))]));

/** A bar from 0 to "most". The mark shows what the unchanged game has. */
function meter(name, value = 0, most, mark) {
  const bar = piece("i"), node = piece("div", "", piece("span", name), bar, piece("em", String(Math.round(value)))); node.className = "meter";
  bar.style.setProperty("--part", `${Math.min(100, value / most * 100)}%`); if (mark) { bar.style.setProperty("--mark", `${mark / most * 100}%`); bar.title = `The game's own value is ${mark}.`; }
  return node;
}

function describe(actor) {
  const c = actor.character, p = actor.profile, parts = [];
  $("more").hidden = !c && !p; if ($("more").hidden) return;
  parts.push(facts([["Level", p?.level], ["Skill", spaced(c?.level)], ["Difficulty of the game", p?.difficulty], ["Character", c?.profile], ["Reacts in", c?.skill?.reactionTime && `${c.skill.reactionTime} s`], ["Sees up to", c?.after?.sightRange && `${Math.round(c.after.sightRange)} m`], ["Hearing", c?.after?.hearingRange && `${c.after.hearingRange.toFixed(1)} times`], ["Scope", c?.zoom > 1 && `${c.zoom}x`]]));
  if (c) parts.push(piece("h3", "Skills"), ...c.skill ? SKILLS.map(([name, field]) => meter(name, c.skill[field], 150, 50)) : [piece("p", "Left as the game made them.")], piece("h3", "Character"), ...NATURE.map(([name, field]) => meter(name, c[field], 100)));
  if (p) parts.push(piece("h3", "Gear at the start"), facts((p.gear ?? []).map(item => [SLOTS[item.slot] ?? item.slot, item.name])));
  if (p?.skills?.length) parts.push(piece("h3", "Skills in the game"), facts(p.skills.map(skill => [spaced(skill.name), skill.level])));
  $("profile").replaceChildren(...parts);
}

function choose(actor) { if (!actor) return; if (actor !== state.chosen) describe(actor); state.chosen?.button?.classList.remove("chosen"); state.chosen = actor; actor.button?.classList.add("chosen"); actor.button?.scrollIntoView({ block: "nearest" }); }

function play() { if (state.time >= raid.end) state.time = 0; state.playing = !state.playing; canvas.focus(); }

function jump(seconds) { state.time = Math.min(raid.end, Math.max(0, state.time + seconds)); }

/** Shows a kill from five seconds before it. */
function watch(kill) { state.time = Math.max(0, kill.time - 5); choose(byId.get(kill.by) ?? byId.get(kill.victim)); if (state.camera === "free") goTo(byId.get(kill.victim)); state.playing = true; }
function nextKill() { const kill = raid.kills.find(k => k.time > state.time + 5.1); if (kill) watch(kill); }

// ---- Camera

function whole() {
  // North is at the top, as on the flat map.
  const north = (world?.info.north ?? 0) * Math.PI / 180, aside = Math.abs(Math.sin(north)) > .5;
  state.camera = $("camera").value = "free";
  let [x0, z0, x1, z1] = [Infinity, Infinity, -Infinity, -Infinity];
  if (world) { const i = world.info; [x0, z0, x1, z1] = [i.minX, -i.minZ - i.height, i.minX + i.width, -i.minZ]; }
  else for (const actor of actors) for (let k = 0; k < actor.points.length; k += Size) { x0 = Math.min(x0, actor.points[k + 1]); x1 = Math.max(x1, actor.points[k + 1]); z0 = Math.min(z0, -actor.points[k + 3]); z1 = Math.max(z1, -actor.points[k + 3]); }
  Object.assign(state.eye, { x: (x0 + x1) / 2, z: (z0 + z1) / 2, y: world?.info.ground ?? 0, far: Math.max(aside ? x1 - x0 : z1 - z0, (aside ? z1 - z0 : x1 - x0) * canvas.clientHeight / canvas.clientWidth) * 1.25, turn: -north, tilt: 1 });
}

function goTo(actor) { if (!actor) return; const at = actor.where(state.time); Object.assign(state.eye, { x: at.x, y: at.y, z: at.z, far: Math.min(state.eye.far, 70) }); }

function pan(right, up) { const e = state.eye, s = Math.sin(e.turn), c = Math.cos(e.turn); e.x += right * c - up * s; e.z += -right * s - up * c; if (state.camera !== "free") state.camera = $("camera").value = "free"; }

let held = null;
canvas.oncontextmenu = event => event.preventDefault();
canvas.onpointerdown = event => { held = { x: event.clientX, y: event.clientY, far: 0, move: event.button === 2 || event.button === 1 || event.shiftKey }; canvas.setPointerCapture(event.pointerId); canvas.classList.add("held"); canvas.focus(); };
canvas.onpointermove = event => {
  if (!held) return;
  const dx = event.clientX - held.x, dy = event.clientY - held.y, e = state.eye; held.x = event.clientX; held.y = event.clientY; held.far += Math.abs(dx) + Math.abs(dy);
  if (held.move) { const k = e.far * .9 / canvas.clientHeight; pan(-dx * k, dy * k); }
  else { e.turn -= dx * .005; e.tilt = Math.min(1.55, Math.max(.06, e.tilt + dy * .005)); if (state.camera === "behind" && held.far > 6) state.camera = $("camera").value = "follow"; }
};
canvas.onpointerup = event => { if (held && held.far < 5 && !held.move) pick(event.clientX, event.clientY); held = null; canvas.classList.remove("held"); };
canvas.onpointercancel = () => { held = null; canvas.classList.remove("held"); };
canvas.addEventListener("wheel", event => { event.preventDefault(); state.eye.far = Math.min(1600, Math.max(3, state.eye.far * Math.exp(event.deltaY * .0012))); }, { passive: false });
addEventListener("keydown", event => {
  if ($("help").open || event.target.matches("select, input") || event.ctrlKey || event.altKey || event.metaKey) return;
  if (event.code === "Space") { if (event.target.matches("button")) return; play(); }
  else if (event.code === "ArrowLeft") jump(-10);
  else if (event.code === "ArrowRight") jump(10);
  else if (event.code === "KeyF") { $("camera").value = state.camera === "follow" ? "free" : "follow"; $("camera").onchange({ target: $("camera") }); }
  else if (event.code === "KeyN") nextKill();
  else if (event.code === "KeyH") document.body.classList.toggle("bare");
  else { state.keys.add(event.code); return; }
  event.preventDefault();
});
addEventListener("keyup", event => state.keys.delete(event.code));
addEventListener("blur", () => state.keys.clear());

function pick(x, y) { let best = 26, who = null; for (const actor of actors) if (actor.spot) { const far = Math.hypot(actor.spot[0] - x, actor.spot[1] - y); if (far < best) { best = far; who = actor; } } choose(who); }

// ---- Every frame

let before = 0;
function frame(now) {
  requestAnimationFrame(frame);
  const step = Math.min(.1, (now - before) / 1000); before = now;
  if (state.playing) { state.time += step * state.speed; if (state.time >= raid.end) { state.time = raid.end; state.playing = false; } }
  const t = state.time, e = state.eye, chosen = state.chosen, at = chosen?.where(t);
  const go = (state.keys.has("ShiftLeft") ? 2 : .8) * e.far * step; if (state.keys.has("KeyW")) pan(0, go); if (state.keys.has("KeyS")) pan(0, -go); if (state.keys.has("KeyA")) pan(-go, 0); if (state.keys.has("KeyD")) pan(go, 0);
  if (state.camera !== "free" && at) {
    const k = 1 - Math.exp(-step * 7); e.x += (at.x - e.x) * k; e.y += (at.y + 1 - e.y) * k; e.z += (at.z - e.z) * k;
    if (Math.hypot(at.x - e.x, at.z - e.z) > 40) Object.assign(e, { x: at.x, y: at.y + 1, z: at.z });
    if (state.camera === "behind") { const to = -Math.PI / 2 - chosen.turn; e.turn += Math.atan2(Math.sin(to - e.turn), Math.cos(to - e.turn)) * (1 - Math.exp(-step * 2.5)); }
  }

  // Somebody on stairs should not make the floors flicker.
  if (world) { const view = want(); if (view === state.showing) stairsWait = null; else if (state.level !== "auto" || !stairsWait || stairsWait.view !== view) { if (state.level === "auto") stairsWait = { view, since: now }; else show(view); } else if (now - stairsWait.since > 500) show(view); }

  painter.resize();
  const [w, h] = painter.size, eye = [e.x + Math.sin(e.turn) * Math.cos(e.tilt) * e.far, e.y + Math.sin(e.tilt) * e.far, e.z + Math.cos(e.turn) * Math.cos(e.tilt) * e.far];
  const seen = mul(perspective(.8, w / h, Math.max(.3, e.far * .03), e.far * 3 + 900), lookAt(eye, [e.x, e.y, e.z]));
  const spot = (x, y, z) => { const q = seen[3] * x + seen[7] * y + seen[11] * z + seen[15]; return q <= 0 ? null : [(1 + (seen[0] * x + seen[4] * y + seen[8] * z + seen[12]) / q) / 2 * canvas.clientWidth, (1 - (seen[1] * x + seen[5] * y + seen[9] * z + seen[13]) / q) / 2 * canvas.clientHeight, q]; };

  const pawns = [], lines = [], line = (ax, ay, az, bx, by, bz, tint, alpha, width) => lines.push(ax, ay, az, bx, by, bz, ...tint, alpha, width);
  const ring = (x, y, z, r, tint, alpha, width) => { for (let k = 0; k < 20; k++) { const a = k * Math.PI / 10, b = a + Math.PI / 10; line(x + Math.cos(a) * r, y, z + Math.sin(a) * r, x + Math.cos(b) * r, y, z + Math.sin(b) * r, tint, alpha, width); } };
  const cut = world && /^\d+$/.test(state.showing) ? world.info.levels[state.showing].floor + Cut : Infinity, shownNames = new Set(), light = [1, 1, 1];
  if (!world) for (let k = -10; k <= 10; k++) { const s = 50, y = state.eye.y - 1; line(e.x - 500, y, Math.round(e.z / s + k) * s, e.x + 500, y, Math.round(e.z / s + k) * s, [.45, .52, .6], .35, 1); line(Math.round(e.x / s + k) * s, y, e.z - 500, Math.round(e.x / s + k) * s, y, e.z + 500, [.45, .52, .6], .35, 1); }

  for (const actor of actors) {
    actor.spot = null;
    if (state.hidden.has(actor.kind) || t < actor.points[0]) continue;
    const p = actor === chosen ? at : actor.where(t), size = Math.max(1, Math.hypot(p.x - eye[0], p.y - eye[1], p.z - eye[2]) * .011), above = p.y > cut + .3 && !(p.y < world.at(world.info.levels[state.showing].heights, p.x, -p.z) + 2.5);
    if (t >= actor.dies) {
      const s = .8 * size, fresh = t - actor.dies < 6; line(p.x - s, p.y + .2, p.z - s, p.x + s, p.y + .2, p.z + s, actor.tint, above ? .4 : 1, 3.5); line(p.x - s, p.y + .2, p.z + s, p.x + s, p.y + .2, p.z - s, actor.tint, above ? .4 : 1, 3.5);
      if (fresh) ring(p.x, p.y + .2, p.z, size * (1 + (t - actor.dies) * .7), Tints.BEAR, 1 - (t - actor.dies) / 6, 3);
      actor.spot = spot(p.x, p.y, p.z); if (actor === chosen || fresh) name(actor, p, size, " †"); continue;
    }
    if (!actor.present(t)) continue;
    const heading = actor.heading(t); if (heading !== null) actor.turn += Math.atan2(Math.sin(heading - actor.turn), Math.cos(heading - actor.turn)) * (1 - Math.exp(-Math.max(step, .016) * 10));
    pawns.push({ x: p.x, y: p.y, z: p.z, scale: size, turn: actor.turn, tint: actor.tint, faint: above }); actor.spot = spot(p.x, p.y + size, p.z);
    if (above) line(p.x, p.y, p.z, p.x, cut, p.z, actor.tint, .5, 1.5);
    if (actor === chosen) ring(p.x, p.y + .15, p.z, 1.15 * size, light, .95, 3);
    if ($("named").value !== "off") name(actor, p, size, "");
    if ($("trails").checked) {
      // The last minute of the chosen one, the last 15 seconds of the others.
      const long = actor === chosen ? 60 : 15; let ahead = p;
      for (let k = actor.index(t); k >= 0 && actor.points[k * Size] > t - long; k--) { const o = k * Size, q = { x: actor.points[o + 1], y: actor.points[o + 2], z: -actor.points[o + 3] }; line(q.x, q.y + .3, q.z, ahead.x, ahead.y + .3, ahead.z, actor.tint, .85 * (1 - (t - actor.points[o]) / long), actor === chosen ? 4 : 2.5); ahead = q; }
    }
    for (let k = actor.shots.length - 1; k >= 0; k--) {
      const [when, turn, o] = actor.shots[k]; if (when > t) continue; const age = t - when; if (age > .5) break;
      const x = raid.shots[o + 2], y = Math.max(raid.shots[o + 3], p.y + 1.2), z = -raid.shots[o + 4], reach = raid.shots[o + 6] || 60; line(x, y, z, x + Math.cos(turn) * reach, y, z + Math.sin(turn) * reach, [1, .45, .1], 1 - age * 2, 3);
    }
  }

  if ($("exits").checked) for (const place of raid.places) {
    if (!place.kind.includes("exit") || place.time > t + 5) continue;
    const up = Math.max(6, e.far * .05), green = [.35, .85, .5], x = place.x, y = place.y, z = -place.z; line(x, y, z, x, y + up, z, green, .9, 3); ring(x, y + .2, z, 2, green, .9, 2.5);
    if ($("named").value !== "off") tag("exit" + place.name, place.name.replaceAll("_", " "), "exit", spot(x, y + up, z), shownNames);
  }

  if ($("places").checked && placeNames.length) {
    const level = /^\d+$/.test(state.showing) ? world.info.levels[state.showing] : null, near = 2 * Math.tan(.4) / canvas.clientHeight;
    const spots = placeNames.filter(place => isNameOn(place, level ? level.floor : null)).map(place => {
      const x = place.x, z = -place.z, own = level && place.floor !== undefined, found = world.at(level ? level.heights : world.outside, x, place.z), y = (own ? level.floor : Number.isFinite(found) ? found : world.info.ground) + 2.5, at = spot(x, y, z);
      // Streets are not turned here, because the camera turns.
      return at && at[0] > 0 && at[1] > 0 && at[0] < canvas.clientWidth && at[1] < canvas.clientHeight && { name: { ...place, turn: 0 }, x: at[0], y: at[1], at, unit: Math.hypot(x - eye[0], y - eye[1], z - eye[2]) * near };
    }).filter(Boolean);
    for (const { name: place, at } of chooseNames(spots)) tag(`place${place.name}${place.x}`, place.name, `place s${place.size}${place.street ? " street" : ""}`, at, shownNames);
  }

  function name(actor, p, size, end) { tag(actor.id, called(actor) + end, actor === chosen ? "chosen" : "", spot(p.x, p.y + 2.1 * size, p.z), shownNames); }
  for (const [key, label] of labels) if (!shownNames.has(key)) label.hidden = true;
  painter.draw(seen, parts, area, pawns, lines); panels(t, chosen, at);
}

function tag(key, text, kind, spot, shown) {
  if (!spot || spot[0] < -80 || spot[1] < -20 || spot[0] > canvas.clientWidth + 80 || spot[1] > canvas.clientHeight + 20) return;
  let label = labels.get(key); if (!label) { label = document.createElement("span"); $("names").append(label); labels.set(key, label); }
  if (label.textContent !== text) label.textContent = text; if (label.className !== kind) label.className = kind;
  label.style.transform = `translate(${spot[0].toFixed(1)}px, ${spot[1].toFixed(1)}px) translate(-50%, -100%)`; label.style.zIndex = kind === "chosen" ? 9 : kind.startsWith("place") ? 0 : 1; label.hidden = false; shown.add(key);
}

let written = 0;
function panels(t, chosen, at) {
  if (document.activeElement !== $("time") || state.playing) $("time").value = t;
  const word = state.playing ? "Pause" : "Play"; if ($("play").textContent !== word) $("play").textContent = word;
  if (Math.abs(performance.now() - written) < 120) return; written = performance.now();
  $("clock").textContent = `${clock(t)} / ${clock(raid.end)}`;
  for (const actor of actors) { actor.button.classList.toggle("gone", t >= actor.dies); actor.button.classList.toggle("absent", !actor.present(t) && t < actor.dies); }
  for (const kill of raid.kills) kill.button.classList.toggle("later", kill.time > t);
  $("card").hidden = !chosen; if (!chosen) return;
  const leader = byId.get(chosen.leader(t)); $("chosen").textContent = called(chosen);
  $("state").textContent = t >= chosen.dies ? "Dead" : t < chosen.points[0] ? "Not there yet" : !chosen.present(t) ? "Left the raid" : ["Calm", "Has an enemy", "Led by Outrider"][at.state] + (leader ? `, follows ${called(leader)}` : "");
  if (chosen.kind === "Player" && chosen.present(t)) $("state").textContent = "Alive";
  $("doing").textContent = t < chosen.dies && chosen.present(t) ? at.text : "";
}

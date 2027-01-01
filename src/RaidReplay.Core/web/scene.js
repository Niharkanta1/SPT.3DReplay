"use strict";
const DATA = JSON.parse(document.getElementById("data").textContent);
const $ = id => document.getElementById(id);

// ---- Files

async function unpack(bytes) {
  return new Uint8Array(await new Response(new Blob([bytes]).stream().pipeThrough(new DecompressionStream("gzip"))).arrayBuffer());
}

/** One file of the map model, from the page itself or from the server. */
async function load(name) {
  if (DATA.files) return Uint8Array.from(atob(DATA.files[name]), c => c.charCodeAt(0));
  const answer = await fetch(DATA.model + "/" + name);
  if (!answer.ok) throw new Error(name + ": " + answer.status);
  return new Uint8Array(await answer.arrayBuffer());
}

// ---- The world. X and Y are those of the game, Y is up, and +Z of the game is -Z here, because the game counts the other way round.
// None of them follows the compass: "north" in model.json says where north is, in degrees clockwise from +Z of the game.

const Cut = 2.2;       // Metres above a floor where everything is cut off to look inside.
const CellarRim = 25;   // Metres around the rooms of a cellar where the ground above is cut off too.
const Jump = 0.6;      // Neighbours that differ more than this get an upright side between them.
const Kind = { sheet: 0, earth: 1, house: 2, wall: 3, door: 4, tall: 5, low: 6, trunk: 7, leaves: 8, out: 9, cap: 10 };

/** Collects quads: four corners of x, y, z and kind. */
class Quads {
  constructor() { this.data = new Float32Array(1 << 18); this.used = 0; }
  add(ax, ay, az, bx, by, bz, cx, cy, cz, dx, dy, dz, kind) {
    if (this.used + 16 > this.data.length) { const more = new Float32Array(this.data.length * 2); more.set(this.data); this.data = more; }
    const d = this.data; let n = this.used;
    d[n++] = ax; d[n++] = ay; d[n++] = az; d[n++] = kind; d[n++] = bx; d[n++] = by; d[n++] = bz; d[n++] = kind;
    d[n++] = cx; d[n++] = cy; d[n++] = cz; d[n++] = kind; d[n++] = dx; d[n++] = dy; d[n++] = dz; d[n++] = kind;
    this.used = n;
  }
  box(x0, y0, z0, x1, y1, z1, kind) {
    this.add(x0, y1, z0, x1, y1, z0, x1, y1, z1, x0, y1, z1, kind);
    this.add(x0, y0, z0, x1, y0, z0, x1, y1, z0, x0, y1, z0, kind);
    this.add(x0, y0, z1, x1, y0, z1, x1, y1, z1, x0, y1, z1, kind);
    this.add(x0, y0, z0, x0, y0, z1, x0, y1, z1, x0, y1, z0, kind);
    this.add(x1, y0, z0, x1, y0, z1, x1, y1, z1, x1, y1, z0, kind);
  }
}

class World {
  static async open() {
    const world = new World();
    world.info = JSON.parse(new TextDecoder().decode(await load("model.json")));
    world.outside = world.fill(world.heights(await world.codes("outside")), await unpack(await load("outside.kinds.gz")));
    world.outsideKinds = await unpack(await load("outside.kinds.gz"));
    // Skyscrapers would hide everything else. Hills keep their height; only single things that stick out of them are cut.
    const open = []; for (let i = 0; i < world.outside.length; i += 97) if (world.outsideKinds[i] !== 2) open.push(world.outside[i]);
    open.sort((a, b) => a - b); const part = k => open.length ? open[Math.floor((open.length - 1) * k)] : world.info.ground;
    const roofs = Math.max(...world.info.levels.map(level => level.floor)) + 11, hills = Math.max(roofs, part(.99) + 20);
    // A house on a hill is measured from the hill.
    for (let i = 0; i < world.outside.length; i++) world.outside[i] = Math.min(world.outside[i], world.outsideKinds[i] === 2 ? Math.max(roofs, part(.95) + 11) : hills);
    world.lowest = Math.min(world.info.levels[0].floor, part(.01)) - 4;
    world.fell();
    world.outside = world.calm(world.outside, i => world.outsideKinds[i] !== 2);
    return world;
  }

  /** The heights of a file as whole numbers. How they are packed: see Relief.cs. */
  async codes(name) {
    if (!this.info.relief) return new Uint16Array((await unpack(await load(name + ".heights.gz"))).buffer);
    const bytes = await unpack(await load(name + ".relief.gz")), n = bytes.length / 2, wide = this.info.wide, all = new Uint16Array(n), first = name === "outside" ? null : this.first;
    for (let i = 0; i < n; i++) {
      let v = bytes[i] | bytes[n + i] << 8;
      if (first && v-- === 0) { all[i] = first[i]; continue; }
      all[i] = (i % wide ? all[i - 1] : 0) + (v & 1 ? -(v + 1) / 2 : v / 2);
    }
    if (!first) this.first = all;
    return all;
  }

  heights(codes) {
    const { heightsFrom, heightStep, wide, high } = this.info, all = new Float32Array(wide * high);
    for (let i = 0; i < all.length; i++) { const v = codes[i]; all[i] = v ? heightsFrom + (v - 1) * heightStep : NaN; }
    return all;
  }

  /** Holes take the height of the nearest place; those in buildings that of the nearest part of a building. */
  fill(all, kinds) {
    const W = this.info.wide, N = all.length, beside = i => [i % W ? i - 1 : -1, i % W < W - 1 ? i + 1 : -1, i - W, i + W].filter(j => j >= 0 && j < N);
    // Single trunks and fences in the middle of nothing say little about the ground.
    const seen = new Uint8Array(N);
    for (let s = 0; s < N; s++) {
      if (seen[s] || isNaN(all[s])) continue;
      const part = [s]; seen[s] = 1;
      for (let n = 0; n < part.length; n++) for (const j of beside(part[n])) if (!seen[j] && !isNaN(all[j])) { seen[j] = 1; part.push(j); }
      if (part.length < 700) for (const i of part) if (kinds[i] !== 2) all[i] = NaN;
    }
    const holes = []; for (let i = 0; i < N; i++) if (isNaN(all[i]) && kinds[i] !== 2) holes.push(i);
    // A fence or a lamp at the edge of a hole must not become a wall through it: the ground beside it goes on instead.
    const known = all.slice(), ground = i => {
      let least = known[i];
      if (isNaN(least) || kinds[i] === 2) return all[i];
      for (let dy = -8; dy <= 8; dy++) for (let dx = -8; dx <= 8; dx++) { const j = i + dy * W + dx; if (j >= 0 && j < N && Math.abs(j % W - i % W) <= 8 && kinds[j] !== 2 && known[j] < least) least = known[j]; }
      return known[i] - least > 2 ? least : known[i];
    };
    for (const strict of [true, false]) {
      let edge = [];
      for (let i = 0; i < N; i++) if (!isNaN(all[i])) edge.push(i);
      while (edge.length) {
        const next = [];
        for (const i of edge) { let from; for (const j of [i - 1, i + 1, i - W, i + W]) {
          if (j < 0 || j >= N || Math.abs(j % W - i % W) > 1 || !isNaN(all[j]) || strict && (kinds[i] === 2) !== (kinds[j] === 2)) continue;
          all[j] = from ??= ground(i); next.push(j);
        } }
        edge = next;
      }
    }
    for (let round = 0; round < 60; round++) for (const i of holes) { let sum = 0, n = 0; for (const j of [i - 1, i + 1, i - W, i + W]) if (j >= 0 && j < N && Math.abs(j % W - i % W) < 2 && Math.abs(all[j] - all[i]) < 6) { sum += all[j]; n++; } if (n) all[i] = sum / n; }
    return all;
  }

  /** Tall trunks and masts were measured as ground. The ground goes on under them, and they become slim poles of the same height. */
  fell() {
    const { wide: W, high: H, cell, minX, minZ } = this.info, N = W * H, all = this.outside, reach = 3, least = 4;
    // The lowest around, then the highest of those: what is narrower than the window is gone, slopes and rocks stay.
    const slide = (from, better, stride, count, lines, next) => {
      const to = new Float32Array(N);
      for (let l = 0; l < lines; l++) for (let n = 0; n < count; n++) { let best = from[l * next + n * stride]; for (let m = Math.max(0, n - reach); m <= Math.min(count - 1, n + reach); m++) { const v = from[l * next + m * stride]; if (better(v, best)) best = v; } to[l * next + n * stride] = best; }
      return to;
    };
    const less = (a, b) => a < b, more = (a, b) => a > b, both = (from, better) => slide(slide(from, better, 1, W, H, W), better, W, H, W, 1);
    const ground = both(both(all, less), more), seen = new Uint8Array(N), stands = i => !seen[i] && this.outsideKinds[i] !== 2 && all[i] - ground[i] > least;
    this.poles = [];
    for (let s = 0; s < N; s++) {
      if (!stands(s)) continue;
      const part = [s]; seen[s] = 1; let x = 0, y = 0, top = -Infinity, base = Infinity;
      for (let n = 0; n < part.length; n++) {
        const i = part[n], c = i % W; x += c; y += (i - c) / W; top = Math.max(top, all[i]); base = Math.min(base, ground[i]);
        for (const j of [c ? i - 1 : -1, c < W - 1 ? i + 1 : -1, i - W, i + W]) if (j >= 0 && j < N && stands(j)) { seen[j] = 1; part.push(j); }
      }
      // Long things are fences, cliffs and bridges.
      if (part.length > 40) continue;
      for (const i of part) all[i] = ground[i];
      this.poles.push(minX + (x / part.length + .5) * cell, minZ + (H - 1 - y / part.length + .5) * cell, top - base);
    }
  }

  /** Takes out poles, trunks and the like: the middle one of nine neighbours. */
  calm(all, where) {
    const W = this.info.wide, H = this.info.high, out = all.slice(), nine = new Float32Array(9);
    for (let y = 1; y < H - 1; y++) for (let x = 1; x < W - 1; x++) {
      const i = y * W + x; if (!where(i)) continue;
      let n = 0; for (let dy = -W; dy <= W; dy += W) for (let dx = -1; dx <= 1; dx++) nine[n++] = all[i + dy + dx];
      nine.sort(); out[i] = nine[4];
    }
    return out;
  }

  /** Marks the cells that have one of this kind within so many cells across and along. */
  around(kinds, kind, reach) {
    const { wide: W, high: H } = this.info, across = new Uint8Array(W * H), out = new Uint8Array(W * H);
    const spread = (from, to, start, step, count) => {
      let last = -Infinity; for (let n = 0; n < count; n++) { const i = start + n * step; if (from(i)) last = n; if (n - last <= reach) to[i] = 1; }
      last = Infinity; for (let n = count - 1; n >= 0; n--) { const i = start + n * step; if (from(i)) last = n; if (last - n <= reach) to[i] = 1; }
    };
    for (let y = 0; y < H; y++) spread(i => kinds[i] === kind, across, y * W, 1, W);
    for (let x = 0; x < W; x++) spread(i => across[i], out, x, W, H);
    return out;
  }

  /** Everything that one floor needs, made when it is first shown. */
  async level(k) {
    const level = this.info.levels[k];
    if (level.plan) return level;
    const kinds = await unpack(await load(level.name + ".kinds.gz")), own = this.heights(await this.codes(level.name));
    const plan = await unpack(await load(level.name + ".plan.gz")), { wide: W, high: H, planWide, planHigh, planCell, cell } = this.info, floor = level.floor;
    const covered = new Uint8Array(W * H), stairs = new Uint8Array(W * H);
    for (let i = 0; i < plan.length; i++) {
      if (!plan[i]) continue;
      const x = Math.min(W - 1, Math.floor((i % planWide + .5) * planCell / cell)), y = H - 1 - Math.floor((planHigh - 1 - Math.floor(i / planWide) + .5) * planCell / cell);
      if (y >= 0) (plan[i] === 5 ? stairs : covered)[y * W + x] = 1;
    }
    let all = new Float32Array(W * H);
    // Open ground is never cut, however high it lies; only the ground over and around a cellar is. A valley is no cellar.
    const cellar = floor < this.info.ground - 2 ? this.around(kinds, 1, Math.round(CellarRim / cell)) : null;
    const cut = i => (kinds[i] === 2 || cellar?.[i]) && this.outside[i] > floor + Cut;
    const fits = i => i >= 0 && i < W * H && kinds[i] === 1 && !covered[i] && own[i] > floor - 1.5 && own[i] < floor + Cut;
    for (let i = 0; i < all.length; i++) {
      if (kinds[i] !== 1) { all[i] = cut(i) ? floor + Cut : this.outside[i]; continue; }
      if (fits(i)) { all[i] = own[i]; continue; }
      // Walls and furniture stand on the ground next to them.
      let least = Infinity;
      for (let dy = -2; dy <= 2; dy++) for (let dx = -2; dx <= 2; dx++) { const j = i + dy * W + dx; if (fits(j)) least = Math.min(least, own[j]); }
      all[i] = least === Infinity ? floor : least;
    }
    all = this.calm(all, i => kinds[i] === 1 && !stairs[i]);
    const looks = new Uint8Array(W * H);
    for (let i = 0; i < looks.length; i++) looks[i] = kinds[i] === 1 ? Kind.sheet : cut(i) ? Kind.cap : Kind.out;
    return Object.assign(level, { kinds, plan, looks, heights: all });
  }

  /**
   * The surface as quads: big ones where it is flat, small ones where it is not, and upright sides at every jump.
   * @param shown which cells belong to it, or null for all; the others are left open.
   * @param looks what each cell looks like from above, or null for the sheet everywhere.
   */
  surface(all, kinds, shown, looks) {
    const { wide: W, high: H, cell, minX, minZ } = this.info, out = new Quads(), Z0 = -(minZ + H * cell), bottom = this.bottom();
    const there = (x, y) => x >= 0 && y >= 0 && x < W && y < H && (!shown || shown(y * W + x));
    // Corners between cells of about the same height are shared, so slopes are smooth.
    const corner = (x, y, dx, dy) => {
      const h = all[y * W + x]; let sum = h, n = 1;
      for (const [a, b] of [[x + dx, y], [x, y + dy], [x + dx, y + dy]]) if (there(a, b) && Math.abs(all[b * W + a] - h) < Jump) { sum += all[b * W + a]; n++; }
      return sum / n;
    };
    const top = (x, y, size) => {
      const x1 = x + size - 1, y1 = y + size - 1;
      if (size > 1) {
        let least = Infinity, most = -Infinity, whole = x1 < W && y1 < H; const look = looks?.[y * W + x];
        for (let b = y; whole && b <= y1; b++) for (let a = x; a <= x1; a++) { if (!there(a, b) || looks && looks[b * W + a] !== look) { whole = false; break; } const h = all[b * W + a]; if (h < least) least = h; if (h > most) most = h; }
        if (!whole || most - least > .08) { const half = size / 2; top(x, y, half); top(x + half, y, half); top(x, y + half, half); top(x + half, y + half, half); return; }
      } else if (!there(x, y)) return;
      const X = minX + x * cell, Z = Z0 + y * cell, s = size * cell;
      out.add(X, corner(x, y, -1, -1), Z, X + s, corner(x1, y, 1, -1), Z, X + s, corner(x1, y1, 1, 1), Z + s, X, corner(x, y1, -1, 1), Z + s, looks ? looks[y * W + x] : Kind.sheet);
    };
    for (let y = 0; y < H; y += 8) for (let x = 0; x < W; x += 8) top(x, y, 8);

    // Sides, joined to long ones.
    const side = (count, length, at, draw) => {
      for (let line = 0; line <= count; line++) {
        let from = -1, a = 0, b = 0, k = 0;
        for (let p = 0; p <= length; p++) {
          let lo = 0, hi = 0, kind = 0, is = false;
          if (p < length) {
            const [x, y, u, v] = at(line, p), one = there(x, y), two = there(u, v);
            if (one || two) {
              const h = one ? all[y * W + x] : NaN, g = two ? all[v * W + u] : NaN, high = one && (!two || h > g);
              hi = high ? h : g; lo = one && two ? Math.min(h, g) : shown ? hi - .3 : bottom;
              is = hi - lo > (one && two ? Jump : 0); kind = kinds[high ? y * W + x : v * W + u] === 2 ? Kind.house : Kind.earth;
            }
          }
          if (from >= 0 && (!is || kind !== k || Math.abs(hi - b) > .1 || Math.abs(lo - a) > .1)) { draw(line, from, p, a, b, k); from = -1; }
          if (is && from < 0) { from = p; a = lo; b = hi; k = kind; }
        }
      }
    };
    side(W, H, (x, y) => [x - 1, y, x, y], (x, y0, y1, a, b, k) => { const X = minX + x * cell, z0 = Z0 + y0 * cell, z1 = Z0 + y1 * cell; out.add(X, a - .05, z0, X, a - .05, z1, X, b, z1, X, b, z0, k); });
    side(H, W, (y, x) => [x, y - 1, x, y], (y, x0, x1, a, b, k) => { const Z = Z0 + y * cell, l = minX + x0 * cell, r = minX + x1 * cell; out.add(l, a - .05, Z, r, a - .05, Z, r, b, Z, l, b, Z, k); });
    return out;
  }

  /** Walls, doors and furniture of a floor as boxes, as few as possible. */
  boxes(level) {
    const { planWide: W, planHigh: H, planCell: s, minX, minZ } = this.info, out = new Quads(), plan = level.plan, done = new Uint8Array(plan.length), Z0 = -(minZ + H * s);
    const look = [null, [Kind.low, .75], [Kind.tall, 1.5], [Kind.wall, Cut], [Kind.door, 1.95]];
    for (let i = 0; i < plan.length; i++) {
      const what = look[plan[i]]; if (!what || done[i]) continue;
      const x = i % W, y = (i - x) / W, same = j => plan[j] === plan[i] && !done[j];
      let wide = 1, high = 1;
      while (x + wide < W && same(i + wide)) wide++;
      grow: while (y + high < H) { for (let a = 0; a < wide; a++) if (!same(i + high * W + a)) break grow; high++; }
      for (let b = 0; b < high; b++) done.fill(1, i + b * W, i + b * W + wide);
      out.box(minX + x * s, level.floor - .5, Z0 + y * s, minX + (x + wide) * s, level.floor + what[1], Z0 + (y + high) * s, what[0]);
    }
    return out;
  }

  /** Trees on a surface; those whose ground is cut off are left out. */
  trees(all, below) {
    const out = new Quads(), t = this.info.trees, p = this.poles;
    for (let n = 0; n < p.length; n += 3) {
      const x = p[n], z = -p[n + 1], ground = this.at(all, x, p[n + 1]), w = .22;
      if (!isNaN(ground) && ground < below - .05) out.box(x - w, ground, z - w, x + w, ground + Math.min(p[n + 2], 14), z + w, Kind.trunk);
    }
    for (let n = 0; n < t.length; n += 3) {
      const x = t[n], z = -t[n + 1], r = Math.min(t[n + 2], 3.2), ground = this.at(all, x, t[n + 1]);
      if (isNaN(ground) || ground >= below - .05) continue;
      const w = .12 * r, rise = r * 1.1, turn = n * 1.7;
      out.box(x - w, ground, z - w, x + w, ground + rise, z + w, Kind.trunk);
      // A crown of three rings.
      const rings = [[.55, 0], [1, .75], [.72, 1.5], [0, 2.1]], sides = 7;
      for (let k = 0; k < 3; k++) for (let a = 0; a < sides; a++) {
        const p = (ring, b) => { const [q, h] = rings[ring], c = turn + b * 2 * Math.PI / sides, rough = 1 + .13 * Math.sin(b % sides * 2.4 + n + ring); return [x + Math.cos(c) * q * r * rough, ground + rise * .8 + h * r, z + Math.sin(c) * q * r * rough]; };
        out.add(...p(k, a), ...p(k, a + 1), ...p(k + 1, a + 1), ...p(k + 1, a), Kind.leaves);
      }
    }
    return out;
  }

  /** The height there; none where nothing is, or while the level is still being made. */
  at(all, x, z) {
    const { wide: W, high: H, cell, minX, minZ } = this.info, c = Math.floor((x - minX) / cell), r = H - 1 - Math.floor((z - minZ) / cell);
    return !all || c < 0 || r < 0 || c >= W || r >= H ? NaN : all[r * W + c];
  }

  /** The floors of the building at this place, or nothing. */
  stackAt(x, z) {
    const { stacks, stackCell } = this.info; this.stacks ??= new Map(stacks.map(([a, b, ...floors]) => [`${a},${b}`, floors]));
    return this.stacks.get(`${Math.floor(x / stackCell)},${Math.floor(z / stackCell)}`);
  }

  bottom() { return this.lowest; }
}

// ---- Matrices, column by column

const mul = (a, b) => { const o = new Float32Array(16); for (let c = 0; c < 4; c++) for (let r = 0; r < 4; r++) o[c * 4 + r] = a[r] * b[c * 4] + a[4 + r] * b[c * 4 + 1] + a[8 + r] * b[c * 4 + 2] + a[12 + r] * b[c * 4 + 3]; return o; };
const perspective = (angle, ratio, near, far) => { const f = 1 / Math.tan(angle / 2); return new Float32Array([f / ratio, 0, 0, 0, 0, f, 0, 0, 0, 0, (far + near) / (near - far), -1, 0, 0, 2 * far * near / (near - far), 0]); };
const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
const unit = a => { const n = Math.hypot(...a) || 1; return a.map(v => v / n); };
const lookAt = (eye, to) => { const f = unit(eye.map((v, i) => v - to[i])), s = unit(cross([0, 1, 0], f)), u = cross(f, s); return new Float32Array([s[0], u[0], f[0], 0, s[1], u[1], f[1], 0, s[2], u[2], f[2], 0, -dot(s, eye), -dot(u, eye), -dot(f, eye), 1]); };

// ---- Drawing

const Shaders = {
  map: [`
    layout(location=0) in vec4 at; uniform mat4 seen; out vec3 world; flat out float kind;
    void main() { world = at.xyz; kind = at.w; gl_Position = seen * vec4(at.xyz, 1); }`, `
    in vec3 world; flat in float kind; uniform sampler2D sheet, outside; uniform vec4 area; out vec4 colour;
    float grain(vec2 p) { return fract(sin(dot(floor(p), vec2(12.9, 78.2))) * 43758.5); }
    void main() {
      vec3 n = normalize(cross(dFdx(world), dFdy(world))); if (n.y < 0.) n = -n;
      float side = 1. - smoothstep(.3, .5, n.y), light = mix(.94 + .12 * (n.y - .9), .5 + .32 * abs(dot(n, normalize(vec3(.8, 0., .45)))), side);
      vec2 where = vec2((world.x - area.x) / area.z, (-world.z - area.y) / area.w); float along = abs(n.x) > abs(n.z) ? world.z : world.x;
      vec3 here = texture(sheet, where).rgb, out1 = texture(outside, where).rgb, c;
      if (kind < .5) c = here;
      else if (kind < 1.5) c = mix(out1, vec3(.42, .4, .37), .4);
      else if (kind < 2.5) { c = mix(vec3(.5, .51, .53), out1, .3); float w = fwidth(world.y); c *= 1. - .3 * (1. - smoothstep(0., w * 1.5 + .05, abs(fract(world.y / 3.) - .5) * 3.)) * clamp(1.5 - w * 2., 0., 1.); }
      else if (kind < 3.5) c = side > .5 ? vec3(.74, .74, .72) : vec3(.13, .14, .16);
      else if (kind < 4.5) c = vec3(.62, .39, .2);
      else if (kind < 6.5) c = mix(here, vec3(.46, .45, .43), .25);
      else if (kind < 7.5) c = vec3(.34, .27, .2);
      else if (kind < 8.5) { c = mix(out1, vec3(.25, .36, .16), .5); light = .72 + .4 * dot(n, normalize(vec3(-.5, .8, .3))); }
      else if (kind < 9.5) c = out1;
      else c = side > .5 ? vec3(.4, .41, .43) : vec3(.17, .18, .2);
      if (kind > .5 && kind < 8.5) c *= .975 + .05 * grain(vec2(along, world.y) * 9.);
      colour = vec4(c * light, 1);
    }`],
  pawn: [`
    layout(location=0) in vec3 at; uniform mat4 seen; uniform vec4 place; uniform vec2 turn; out vec3 world; out vec3 body;
    void main() { vec3 p = vec3(at.x * turn.x - at.z * turn.y, at.y, at.x * turn.y + at.z * turn.x) * place.w + place.xyz; world = p; body = at; gl_Position = seen * vec4(p, 1); }`, `
    in vec3 world, body; uniform vec4 tint; out vec4 colour;
    void main() {
      vec3 n = normalize(cross(dFdx(world), dFdy(world))); float l = .62 + .38 * abs(dot(n, normalize(vec3(.6, .7, .4))));
      vec3 c = body.x > .34 ? vec3(.1) : body.y > 1.53 ? (body.y > 1.68 ? tint.rgb * .7 : vec3(.72, .55, .43)) : body.y < .86 ? tint.rgb * .5 : tint.rgb;
      colour = vec4(c * l, tint.a);
    }`],
  line: [`
    layout(location=0) in vec3 a; layout(location=1) in vec3 b; layout(location=2) in vec4 tint; layout(location=3) in float width;
    uniform mat4 seen; uniform vec2 size; out vec4 c;
    void main() {
      vec4 p = seen * vec4(a, 1), q = seen * vec4(b, 1); float near = .05;
      if (p.w < near) p = mix(p, q, (near - p.w) / (q.w - p.w + 1e-6)); if (q.w < near) q = mix(q, p, (near - q.w) / (p.w - q.w + 1e-6));
      vec2 way = (q.xy / q.w - p.xy / p.w) * size; float size2 = length(way); vec2 across = size2 > .001 ? vec2(-way.y, way.x) / size2 : vec2(0, 1);
      vec4 o = gl_VertexID < 2 ? p : q; o.xy += across * (gl_VertexID % 2 == 0 ? 1. : -1.) * width / size * o.w; o.z -= .0004 * o.w; gl_Position = o; c = tint;
    }`, `in vec4 c; out vec4 colour; void main() { colour = c; }`],
  // A thin dark edge where the depth breaks: on a flat surface the depth changes evenly, so its second difference is nothing.
  ink: [`out vec2 at; void main() { at = vec2(gl_VertexID & 1, gl_VertexID >> 1) * 2.; gl_Position = vec4(at * 2. - 1., 0, 1); }`, `
    in vec2 at; uniform sampler2D picture, depth; uniform vec2 pixel; out vec4 colour;
    float d(vec2 o) { return texture(depth, at + o * pixel).r; }
    void main() {
      vec3 c = texture(picture, at).rgb; float m = d(vec2(0)), far = 1. - m;
      if (far > 0.) { float e = abs(d(vec2(1, 0)) + d(vec2(-1, 0)) - 2. * m) + abs(d(vec2(0, 1)) + d(vec2(0, -1)) - 2. * m); c = mix(c, vec3(.05, .055, .065), .5 * smoothstep(.006, .04, e / far)); }
      vec2 q = at - .5; colour = vec4(c * (1. - .25 * dot(q, q)), 1);
    }`],
};

class Painter {
  constructor(canvas) {
    const gl = this.gl = canvas.getContext("webgl2", { antialias: false, alpha: false, powerPreference: "high-performance" });
    if (!gl) throw new Error("This browser cannot draw in 3D (WebGL 2 is off).");
    this.canvas = canvas; this.programs = {};
    for (const [name, [v, f]] of Object.entries(Shaders)) this.programs[name] = this.program(v, f);
    this.index = gl.createBuffer(); this.indexed = 0; this.empty = gl.createVertexArray();
    this.sharp = gl.getExtension("EXT_texture_filter_anisotropic"); this.size = [0, 0];
    this.pawn = this.pawnMesh(); this.lines = this.lineBuffer();
  }

  program(vertex, fragment) {
    const gl = this.gl, p = gl.createProgram();
    for (const [type, text] of [[gl.VERTEX_SHADER, vertex], [gl.FRAGMENT_SHADER, fragment]]) {
      const s = gl.createShader(type); gl.shaderSource(s, "#version 300 es\nprecision highp float;\nprecision highp int;\n" + text); gl.compileShader(s);
      if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(s));
      gl.attachShader(p, s);
    }
    gl.linkProgram(p); if (!gl.getProgramParameter(p, gl.LINK_STATUS)) throw new Error(gl.getProgramInfoLog(p));
    const at = {}; for (let i = 0; i < gl.getProgramParameter(p, gl.ACTIVE_UNIFORMS); i++) { const name = gl.getActiveUniform(p, i).name; at[name] = gl.getUniformLocation(p, name); }
    return { p, at };
  }

  /** Sends quads to the graphics card. */
  mesh(quads) {
    const gl = this.gl, count = quads.used / 16, array = gl.createVertexArray(), buffer = gl.createBuffer();
    gl.bindVertexArray(array); gl.bindBuffer(gl.ARRAY_BUFFER, buffer); gl.bufferData(gl.ARRAY_BUFFER, quads.data.subarray(0, quads.used), gl.STATIC_DRAW);
    gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 4, gl.FLOAT, false, 0, 0); gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, this.index);
    if (count > this.indexed) {
      const all = new Uint32Array(count * 6); for (let i = 0, n = 0; i < count; i++) for (const k of [0, 1, 2, 0, 2, 3]) all[n++] = i * 4 + k;
      gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, all, gl.STATIC_DRAW); this.indexed = count;
    }
    gl.bindVertexArray(null); return { array, count: count * 6 };
  }

  async texture(bytes) {
    const gl = this.gl, t = gl.createTexture(), image = await createImageBitmap(new Blob([bytes], { type: "image/jpeg" }), { imageOrientation: "flipY" });
    gl.bindTexture(gl.TEXTURE_2D, t); gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGB8, gl.RGB, gl.UNSIGNED_BYTE, image); image.close(); gl.generateMipmap(gl.TEXTURE_2D);
    gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.CLAMP_TO_EDGE); gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
    if (this.sharp) gl.texParameterf(gl.TEXTURE_2D, this.sharp.TEXTURE_MAX_ANISOTROPY_EXT, 8);
    return t;
  }

  /** A simple person, 1.8 m high, that holds a gun and looks to +X. */
  pawnMesh() {
    const gl = this.gl, v = [];
    // A box that may be narrower at the top; every triangle turns the same way seen from outside.
    const box = (x0, y0, z0, x1, y1, z1, top = 1) => {
      const mx = (x0 + x1) / 2, my = (y0 + y1) / 2, mz = (z0 + z1) / 2, p = [];
      for (const y of [y0, y1]) for (const [x, z] of [[x0, z0], [x1, z0], [x1, z1], [x0, z1]]) { const k = y === y1 ? top : 1; p.push([mx + (x - mx) * k, y, mz + (z - mz) * k]); }
      for (const [a, b, c, d] of [[0, 1, 2, 3], [4, 5, 6, 7], [0, 1, 5, 4], [1, 2, 6, 5], [2, 3, 7, 6], [3, 0, 4, 7]]) for (const three of [[a, b, c], [a, c, d]]) {
        const [q, r, s] = three.map(i => p[i]), n = cross(r.map((o, i) => o - q[i]), s.map((o, i) => o - q[i]));
        v.push(...q, ...(dot(n, [q[0] - mx, q[1] - my, q[2] - mz]) > 0 ? [...s, ...r] : [...r, ...s]));
      }
    };
    box(-.12, 0, -.21, .16, .86, -.03, .9); box(-.12, 0, .03, .16, .86, .21, .9);
    box(-.17, .86, -.26, .17, 1.52, .26, .85); box(-.3, 1, -.18, -.17, 1.45, .18);
    box(.05, 1.18, -.34, .33, 1.32, -.22); box(.05, 1.18, .22, .33, 1.32, .34);
    box(-.11, 1.53, -.11, .13, 1.8, .11, .85); box(.35, 1.22, -.04, 1.05, 1.32, .04);
    const array = gl.createVertexArray(); gl.bindVertexArray(array); gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(v), gl.STATIC_DRAW);
    gl.enableVertexAttribArray(0); gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 0, 0); gl.bindVertexArray(null); return { array, count: v.length / 3 };
  }

  lineBuffer() {
    const gl = this.gl, array = gl.createVertexArray(), buffer = gl.createBuffer(); gl.bindVertexArray(array); gl.bindBuffer(gl.ARRAY_BUFFER, buffer);
    for (const [i, size, from] of [[0, 3, 0], [1, 3, 12], [2, 4, 24], [3, 1, 40]]) { gl.enableVertexAttribArray(i); gl.vertexAttribPointer(i, size, gl.FLOAT, false, 44, from); gl.vertexAttribDivisor(i, 1); }
    gl.bindVertexArray(null); return { array, buffer };
  }

  resize() {
    const gl = this.gl, scale = Math.min(devicePixelRatio || 1, 2), w = Math.max(1, Math.round(this.canvas.clientWidth * scale)), h = Math.max(1, Math.round(this.canvas.clientHeight * scale));
    if (this.size[0] === w && this.size[1] === h) return;
    this.size = [w, h]; this.canvas.width = w; this.canvas.height = h;
    for (const old of this.targets ?? []) old();
    const samples = Math.min(4, gl.getParameter(gl.MAX_SAMPLES)), colour = gl.createRenderbuffer(), depth = gl.createRenderbuffer();
    this.many = gl.createFramebuffer(); gl.bindFramebuffer(gl.FRAMEBUFFER, this.many);
    gl.bindRenderbuffer(gl.RENDERBUFFER, colour); gl.renderbufferStorageMultisample(gl.RENDERBUFFER, samples, gl.RGBA8, w, h); gl.framebufferRenderbuffer(gl.FRAMEBUFFER, gl.COLOR_ATTACHMENT0, gl.RENDERBUFFER, colour);
    gl.bindRenderbuffer(gl.RENDERBUFFER, depth); gl.renderbufferStorageMultisample(gl.RENDERBUFFER, samples, gl.DEPTH_COMPONENT24, w, h); gl.framebufferRenderbuffer(gl.FRAMEBUFFER, gl.DEPTH_ATTACHMENT, gl.RENDERBUFFER, depth);
    this.one = gl.createFramebuffer(); gl.bindFramebuffer(gl.FRAMEBUFFER, this.one);
    const flat = (inner, format, type, where) => { const t = gl.createTexture(); gl.bindTexture(gl.TEXTURE_2D, t); gl.texImage2D(gl.TEXTURE_2D, 0, inner, w, h, 0, format, type, null); for (const k of [gl.TEXTURE_MIN_FILTER, gl.TEXTURE_MAG_FILTER]) gl.texParameteri(gl.TEXTURE_2D, k, gl.NEAREST); for (const k of [gl.TEXTURE_WRAP_S, gl.TEXTURE_WRAP_T]) gl.texParameteri(gl.TEXTURE_2D, k, gl.CLAMP_TO_EDGE); gl.framebufferTexture2D(gl.FRAMEBUFFER, where, gl.TEXTURE_2D, t, 0); return t; };
    this.picture = flat(gl.RGBA8, gl.RGBA, gl.UNSIGNED_BYTE, gl.COLOR_ATTACHMENT0); this.depth = flat(gl.DEPTH_COMPONENT24, gl.DEPTH_COMPONENT, gl.UNSIGNED_INT, gl.DEPTH_ATTACHMENT);
    const [many, one, picture, deep] = [this.many, this.one, this.picture, this.depth];
    this.targets = [() => { gl.deleteFramebuffer(many); gl.deleteFramebuffer(one); gl.deleteRenderbuffer(colour); gl.deleteRenderbuffer(depth); gl.deleteTexture(picture); gl.deleteTexture(deep); }];
  }

  /**
   * @param parts { mesh, sheet, outside } of the map: the picture of the floor and the one from outside
   * @param pawns { x, y, z, scale, turn, tint, faint }
   * @param lines numbers for each line: from, to, colour with alpha, width in pixels
   */
  draw(seen, parts, area, pawns, lines) {
    const gl = this.gl, [w, h] = this.size, { map, pawn, line, ink } = this.programs;
    gl.bindFramebuffer(gl.FRAMEBUFFER, this.many); gl.viewport(0, 0, w, h); gl.depthMask(true); gl.disable(gl.BLEND); gl.clearColor(.055, .063, .075, 1); gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT); gl.enable(gl.DEPTH_TEST); gl.depthFunc(gl.LEQUAL);
    gl.useProgram(map.p); gl.uniformMatrix4fv(map.at.seen, false, seen); gl.uniform4fv(map.at.area, area); gl.activeTexture(gl.TEXTURE0); gl.uniform1i(map.at.sheet, 0); gl.uniform1i(map.at.outside, 1);
    for (const part of parts) { gl.activeTexture(gl.TEXTURE1); gl.bindTexture(gl.TEXTURE_2D, part.outside); gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, part.sheet); gl.bindVertexArray(part.mesh.array); gl.drawElements(gl.TRIANGLES, part.mesh.count, gl.UNSIGNED_INT, 0); }

    gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA); gl.enable(gl.BLEND); gl.enable(gl.CULL_FACE); gl.frontFace(gl.CW); gl.useProgram(pawn.p); gl.uniformMatrix4fv(pawn.at.seen, false, seen); gl.bindVertexArray(this.pawn.array);
    // What is hidden behind walls shines through.
    for (const behind of [true, false]) {
      gl.depthFunc(behind ? gl.GREATER : gl.LEQUAL); gl.depthMask(!behind);
      for (const p of pawns) {
        gl.uniform4f(pawn.at.place, p.x, p.y, p.z, p.scale); gl.uniform2f(pawn.at.turn, Math.cos(p.turn), Math.sin(p.turn)); gl.uniform4f(pawn.at.tint, ...p.tint, behind || p.faint ? .38 : 1); gl.drawArrays(gl.TRIANGLES, 0, this.pawn.count);
      }
    }
    gl.disable(gl.CULL_FACE);

    gl.depthMask(false); gl.useProgram(line.p); gl.uniformMatrix4fv(line.at.seen, false, seen); gl.uniform2f(line.at.size, w, h); gl.bindVertexArray(this.lines.array); gl.bindBuffer(gl.ARRAY_BUFFER, this.lines.buffer); gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(lines), gl.DYNAMIC_DRAW);
    gl.disable(gl.DEPTH_TEST); gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, lines.length / 11); gl.enable(gl.DEPTH_TEST); gl.depthMask(true); gl.disable(gl.BLEND);

    gl.bindFramebuffer(gl.READ_FRAMEBUFFER, this.many); gl.bindFramebuffer(gl.DRAW_FRAMEBUFFER, this.one); gl.blitFramebuffer(0, 0, w, h, 0, 0, w, h, gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT, gl.NEAREST);
    gl.bindFramebuffer(gl.FRAMEBUFFER, null); gl.disable(gl.DEPTH_TEST); gl.useProgram(ink.p); gl.uniform2f(ink.at.pixel, 1 / w, 1 / h); gl.uniform1i(ink.at.picture, 0); gl.uniform1i(ink.at.depth, 1);
    gl.activeTexture(gl.TEXTURE1); gl.bindTexture(gl.TEXTURE_2D, this.depth); gl.activeTexture(gl.TEXTURE0); gl.bindTexture(gl.TEXTURE_2D, this.picture); gl.bindVertexArray(this.empty); gl.drawArrays(gl.TRIANGLES, 0, 3);
  }
}

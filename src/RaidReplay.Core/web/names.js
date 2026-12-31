// ---- Names of places, for the flat map and for 3D. They lie in maps/<map>/labels.json: x and z in metres of the game.

/** A name of a floor counts on that floor, and on the view from outside only when it is marked for it. */
const isNameOn = (name, floor) => name.floor === undefined || name.floor === null ? true : floor === null ? !!name.roof : Math.abs(name.floor - floor) < 1.5;

/** Which names show: smaller ones only close up, and none covers a more important one.
    Each spot has the place on the screen (x, y) and the metres that one pixel shows there (unit). */
function chooseNames(spots) {
  const taken = [];
  return spots.filter(({ name, x, y, unit }) => {
    if (name.size > 1 && unit >= (name.size === 2 ? 1.1 : .5)) return false;
    const wide = name.name.length * NameSizes[name.size] * .56 + 10, high = NameSizes[name.size] + 6, turn = (name.turn || 0) * Math.PI / 180, s = Math.abs(Math.sin(turn)), c = Math.abs(Math.cos(turn)), w = wide * c + high * s, h = wide * s + high * c;
    if (taken.some(other => Math.abs(other.x - x) < (other.w + w) / 2 + 4 && Math.abs(other.y - y) < (other.h + h) / 2 + 4)) return false;
    taken.push({ x, y, w, h });
    return true;
  });
}
const NameSizes = [0, 15, 13, 12];
const sortNames = file => (file && file.labels || []).sort((a, b) => a.size - b.size);

// Cron expression explainer: plain-English meaning and the next run times (5 fields, Vixie cron rules).
const V = new URL(import.meta.url).searchParams.get("v") || "";
const K = await import(`/ui/kit.mjs?v=${V}`);
const MON = ["JAN", "FEB", "MAR", "APR", "MAY", "JUN", "JUL", "AUG", "SEP", "OCT", "NOV", "DEC"];
const DOW = ["SUN", "MON", "TUE", "WED", "THU", "FRI", "SAT"];
const MONTH_NAMES = ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];
const DAY_NAMES = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];
const FIELDS = [
  { name: "minute", lo: 0, hi: 59 }, { name: "hour", lo: 0, hi: 23 }, { name: "day of month", lo: 1, hi: 31 },
  { name: "month", lo: 1, hi: 12, names: MON }, { name: "day of week", lo: 0, hi: 7, names: DOW },
];
const MACROS = { "@yearly": "0 0 1 1 *", "@annually": "0 0 1 1 *", "@monthly": "0 0 1 * *", "@weekly": "0 0 * * 0", "@daily": "0 0 * * *", "@midnight": "0 0 * * *", "@hourly": "0 * * * *" };

function parseField(src, f) {
  const set = new Set();
  for (const part of src.split(",")) {
    const m = /^(\*|[\w]+(?:-[\w]+)?)(?:\/(\d+))?$/i.exec(part);
    if (!m) throw new Error(`"${part}" isn't valid in the ${f.name} field.`);
    const val = (t) => {
      const i = f.names?.indexOf(t.toUpperCase().slice(0, 3));
      const n = i >= 0 && /^[a-z]/i.test(t) ? i + (f.lo === 1 ? 1 : 0) : /^\d+$/.test(t) ? +t : NaN;
      if (Number.isNaN(n) || n < f.lo || n > f.hi) throw new Error(`${t} is out of range for the ${f.name} (${f.lo}–${f.hi}).`);
      return n;
    };
    let lo = f.lo, hi = f.hi;
    if (m[1] !== "*") { const [a, b] = m[1].split("-"); lo = val(a); hi = b != null ? val(b) : m[2] ? f.hi : lo; }
    const step = m[2] ? +m[2] : 1;
    if (step < 1) throw new Error(`The step in the ${f.name} field must be 1 or more.`);
    if (lo > hi) throw new Error(`${lo}-${hi} runs backwards in the ${f.name} field.`);
    for (let v = lo; v <= hi; v += step) set.add(f.name === "day of week" && v === 7 ? 0 : v);
  }
  return set;
}

export function parse(expr) {
  let e = expr.trim().replace(/\s+/g, " ");
  e = MACROS[e.toLowerCase()] || e;
  const parts = e.split(" ");
  if (parts.length !== 5) throw new Error(`A cron expression has 5 fields (minute hour day month weekday); this has ${parts.length}.`);
  const sets = parts.map((p, i) => parseField(p, FIELDS[i]));
  return { parts, sets, domStar: parts[2] === "*", dowStar: parts[4] === "*" };
}

/** Next `count` run times after `from`, in local time. */
export function next(c, from = new Date(), count = 10) {
  const out = [], d = new Date(from); d.setSeconds(0, 0); d.setMinutes(d.getMinutes() + 1);
  const dayOk = (x) => {
    const dom = c.sets[2].has(x.getDate()), dow = c.sets[4].has(x.getDay());
    return c.domStar && c.dowStar ? true : c.domStar ? dow : c.dowStar ? dom : dom || dow;
  };
  for (let guard = 0; out.length < count && guard < 600000; guard++) {
    if (!c.sets[3].has(d.getMonth() + 1)) { d.setMonth(d.getMonth() + 1, 1); d.setHours(0, 0); continue; }
    if (!dayOk(d)) { d.setDate(d.getDate() + 1); d.setHours(0, 0); continue; }
    if (!c.sets[1].has(d.getHours())) { d.setHours(d.getHours() + 1, 0); continue; }
    if (!c.sets[0].has(d.getMinutes())) { d.setMinutes(d.getMinutes() + 1); continue; }
    out.push(new Date(d)); d.setMinutes(d.getMinutes() + 1);
  }
  return out;
}

const list = (a) => a.length < 3 ? a.join(" and ") : a.slice(0, -1).join(", ") + " and " + a.at(-1);
const two = (n) => String(n).padStart(2, "0");

export function describe(c) {
  const [mi, hr, dom, mon, dow] = c.parts;
  const mins = [...c.sets[0]].sort((a, b) => a - b), hours = [...c.sets[1]].sort((a, b) => a - b);
  let time;
  if (mi === "*" && hr === "*") time = "every minute";
  else if (/^\*\/\d+$/.test(mi) && hr === "*") time = `every ${mi.slice(2)} minutes`;
  else if (hr === "*") time = `at minute ${list(mins)} of every hour`;
  else if (mi === "*") time = `every minute during hour ${list(hours)}`;
  else if (/^\*\/\d+$/.test(hr) && mins.length === 1) time = `every ${hr.slice(2)} hours, at minute ${mins[0]}`;
  else if (hours.length * mins.length <= 6) time = "at " + list(hours.flatMap((h) => mins.map((m) => `${two(h)}:${two(m)}`)));
  else time = `at minute ${list(mins)} past hour ${list(hours)}`;
  const parts = [time];
  if (dom !== "*") parts.push(`on day ${list([...c.sets[2]].sort((a, b) => a - b))} of the month`);
  if (dow !== "*") parts.push(`${dom !== "*" ? "or " : ""}on ${list([...c.sets[4]].sort((a, b) => a - b).map((d) => DAY_NAMES[d]))}`);
  if (mon !== "*") parts.push(`in ${list([...c.sets[3]].sort((a, b) => a - b).map((m) => MONTH_NAMES[m - 1]))}`);
  const s = parts.join(", ");
  return s[0].toUpperCase() + s.slice(1) + ".";
}

const EXAMPLES = [["*/15 * * * *", "Every 15 minutes"], ["0 9 * * 1-5", "9 AM on weekdays"], ["30 2 * * *", "2:30 AM daily"], ["0 0 1 * *", "Midnight on the 1st"], ["0 */6 * * *", "Every 6 hours"], ["0 18 * * FRI", "6 PM on Fridays"]];

export function mount({ host }) {
  host.innerHTML = `
    <div class="app">
      <div class="field"><label for="cr-in">Cron expression</label><input id="cr-in" class="mono" value="0 9 * * 1-5" spellcheck="false" autocomplete="off" style="font-size:1.2rem"></div>
      <div class="cr-ex" style="display:flex;gap:6px;flex-wrap:wrap">${EXAMPLES.map(([e, l]) => `<button type="button" class="btn small" data-e="${e}" title="${e}">${l}</button>`).join("")}</div>
      <div class="app-out"><b class="cr-desc" style="font-size:1.05rem"></b><p class="error cr-err" hidden></p>
        <div class="cr-fields mono small muted"></div></div>
      <div class="app-out"><strong>Next runs (your time zone)</strong><ol class="cr-next mono" style="margin:0;padding-left:1.4em"></ol></div>
      <p class="muted small">Standard 5-field cron (minute, hour, day of month, month, day of week). Names like MON or JAN and @daily, @weekly, @monthly work. When both day fields are set, it runs when either matches.</p>
    </div>`;
  const q = (s) => host.querySelector(s);
  const fmt = new Intl.DateTimeFormat(undefined, { weekday: "short", year: "numeric", month: "short", day: "numeric", hour: "2-digit", minute: "2-digit" });
  function run() {
    try {
      const c = parse(q("#cr-in").value);
      K.say(q(".cr-err"), "");
      q(".cr-desc").textContent = describe(c);
      q(".cr-fields").innerHTML = c.parts.map((p, i) => `<span style="margin-right:14px">${K.esc(FIELDS[i].name)}: <b>${K.esc(p)}</b></span>`).join("");
      const n = next(c);
      q(".cr-next").innerHTML = n.length ? n.map((d) => `<li>${fmt.format(d)}</li>`).join("") : "<li>Never (this date doesn't occur)</li>";
    } catch (e) {
      q(".cr-desc").textContent = ""; q(".cr-fields").innerHTML = ""; q(".cr-next").innerHTML = "";
      K.say(q(".cr-err"), e.message);
    }
  }
  q("#cr-in").addEventListener("input", run);
  q(".cr-ex").addEventListener("click", (e) => { const b = e.target.closest("[data-e]"); if (b) { q("#cr-in").value = b.dataset.e; run(); } });
  run();
  return { setFiles() {}, destroy() {} };
}

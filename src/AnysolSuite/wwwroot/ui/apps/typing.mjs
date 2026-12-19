// Typing speed test: words per minute (5 characters = 1 word, correct characters only) and accuracy.
const WORDS = ("the of and to in is you that it he was for on are as with his they at be this have from or one had by word but not what all were we when your can said there use an each which she do how their if will up other about out many then them these so some her would make like him into time has look two more write go see number no way could people my than first water been call who oil its now find long down day did get come made may part over new sound take only little work know place year live me back give most very after thing our just name good sentence man think say great where help through much before line right too mean old any same tell boy follow came want show also around form three small set put end does another well large must big even such because turn here why ask went men read need land different home us move try kind hand picture again change off play spell air away animal house point page letter mother answer found study still learn should india world high every near add food between own below country plant last school father keep tree never start city earth eye light thought head under story saw left few while along might close something seem next hard open example begin life always those both paper together got group often run important until children side feet car mile night walk white sea began grow took river four carry state once book hear stop without second later miss idea enough eat face watch far really almost let above girl sometimes mountain cut young talk soon list song being leave family").split(" ");

export function mount({ host }) {
  host.innerHTML = `
    <div class="app">
      <div class="app-row">
        <div class="seg ty-dur">${[30, 60, 120].map((s) => `<button type="button" data-s="${s}"${s === 60 ? ' class="active"' : ""}>${s < 60 ? s + " s" : s / 60 + " min"}</button>`).join("")}</div>
        <button type="button" class="btn small ty-new" style="width:auto">New text</button>
        <b class="ty-left mono" aria-live="off"></b>
      </div>
      <div class="ty-text" aria-hidden="true" style="font:1.25rem/1.9 ui-monospace,Consolas,Menlo,monospace;padding:14px 16px;border:1px solid var(--line);border-radius:12px;background:var(--soft);max-height:9.6em;overflow:hidden;user-select:none"></div>
      <textarea class="ty-in mono" rows="2" autocomplete="off" autocapitalize="off" autocorrect="off" spellcheck="false" aria-label="Type the text shown above" placeholder="Start typing here. The timer starts with your first key."></textarea>
      <div class="ty-res sip-sum" hidden></div>
    </div>`;
  const q = (s) => host.querySelector(s);
  let target = "", started = 0, dur = 60, timer = 0, done = false;
  const box = q(".ty-text"), input = q(".ty-in");

  function fresh() {
    clearInterval(timer); started = 0; done = false;
    target = Array.from({ length: 220 }, () => WORDS[(crypto.getRandomValues(new Uint32Array(1))[0]) % WORDS.length]).join(" ");
    input.value = ""; input.disabled = false; q(".ty-res").hidden = true;
    q(".ty-left").textContent = fmt(dur); paint();
  }
  const fmt = (s) => `${Math.floor(s / 60)}:${String(Math.max(0, s) % 60).padStart(2, "0")}`;
  function paint() {
    const typed = input.value;
    let html = "";
    for (let i = 0; i < Math.min(target.length, typed.length + 400); i++) {
      const ch = target[i], t = typed[i];
      const style = t == null ? (i === typed.length ? "border-left:2px solid var(--brand);margin-left:-2px" : "color:var(--ink-2)") : t === ch ? "color:var(--ok)" : "color:#fff;background:#d93025;border-radius:2px";
      html += `<span style="${style}">${ch === " " ? "&nbsp;" : ch.replace("<", "&lt;")}</span>`;
      if (ch === " ") html += "<wbr>";
    }
    box.innerHTML = html;
    const spans = box.querySelectorAll("span"), cur = spans[Math.min(typed.length, spans.length - 1)];
    const top = cur?.offsetTop - box.offsetTop;
    if (top > 60) box.scrollTop = top - 30; else box.scrollTop = 0;
  }
  function stats() {
    const typed = input.value; let ok = 0;
    for (let i = 0; i < typed.length; i++) if (typed[i] === target[i]) ok++;
    const mins = Math.max(1, (started ? Math.min(Date.now() - started, dur * 1000) : 0)) / 60000;
    return { wpm: Math.round(ok / 5 / mins), raw: Math.round(typed.length / 5 / mins), acc: typed.length ? Math.round((ok / typed.length) * 100) : 100, ok, n: typed.length };
  }
  function finish() {
    clearInterval(timer); done = true; input.disabled = true;
    const s = stats();
    q(".ty-res").innerHTML = `<div><span class="muted">Speed</span><b>${s.wpm} WPM</b></div><div><span class="muted">Accuracy</span><b class="${s.acc >= 95 ? "ok" : ""}">${s.acc}%</b></div><div><span class="muted">Characters</span><b>${s.ok} / ${s.n}</b></div>`;
    q(".ty-res").hidden = false; q(".ty-left").textContent = "Done";
  }
  input.addEventListener("input", () => {
    if (done) return;
    if (!started) {
      started = Date.now();
      timer = setInterval(() => { const left = dur - Math.floor((Date.now() - started) / 1000); q(".ty-left").textContent = fmt(left); if (left <= 0) finish(); }, 250);
    }
    if (input.value.length >= target.length) finish();
    paint();
  });
  input.addEventListener("paste", (e) => e.preventDefault());
  q(".ty-dur").addEventListener("click", (e) => {
    const b = e.target.closest("button"); if (!b) return;
    dur = +b.dataset.s; q(".ty-dur").querySelectorAll("button").forEach((x) => x.classList.toggle("active", x === b)); fresh();
  });
  q(".ty-new").addEventListener("click", () => { fresh(); input.focus(); });
  fresh();
  return { setFiles() {}, destroy() { clearInterval(timer); } };
}

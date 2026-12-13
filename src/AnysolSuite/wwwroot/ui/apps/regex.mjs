// Regex Tester: live matches, groups and replace preview, using the browser's own engine.
const esc = (s) => String(s).replace(/[&<>"']/g, (c) => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));

export function mount({ host }) {
  host.innerHTML = `
    <div class="app">
      <div class="app-row">
        <div class="field grow"><label for="rx-p">Pattern</label>
          <div class="rx-pat"><span>/</span><input id="rx-p" spellcheck="false" value="(\\w+)@(\\w+)\\.com"><span>/</span>
          <span class="rx-flags">${["g", "i", "m", "s", "u"].map((f) => `<label title="${{ g: "Global: find all matches", i: "Ignore case", m: "Multiline: ^ and $ match at line breaks", s: "Dot matches new lines", u: "Unicode" }[f]}"><input type="checkbox" value="${f}" ${f === "g" ? "checked" : ""}>${f}</label>`).join("")}</span></div>
        </div>
      </div>
      <div class="field"><label for="rx-t">Test text</label><textarea id="rx-t" rows="7" spellcheck="false">Contact anna@example.com or raj@mail.com for details.
Support: help@anysol.com</textarea></div>
      <p class="error rx-err" hidden></p>
      <div class="app-out"><div class="app-out-head"><strong>Matches</strong><span class="muted rx-count"></span></div><pre class="rx-hl"></pre></div>
      <div class="app-cols">
        <div class="app-out"><div class="app-out-head"><strong>Match details</strong></div><div class="rx-list"></div></div>
        <div class="app-out">
          <div class="field"><label for="rx-r">Replace with <span class="muted">($1, $2… for groups)</span></label><input id="rx-r" spellcheck="false" value="$1 at $2"></div>
          <pre class="rx-rep"></pre>
        </div>
      </div>
      <details class="app-help"><summary>Cheat sheet</summary>
        <div class="cheat">${[["\\d", "digit"], ["\\w", "letter, digit or _"], ["\\s", "whitespace"], [".", "any character"], ["^ $", "start / end"], ["[abc]", "one of"], ["[^abc]", "none of"], ["a*", "0 or more"], ["a+", "1 or more"], ["a?", "optional"], ["a{2,4}", "2 to 4 times"], ["(…)", "capture group"], ["(?:…)", "group, no capture"], ["(?<name>…)", "named group"], ["a|b", "a or b"], ["\\b", "word boundary"], ["(?=…)", "followed by"], ["(?!…)", "not followed by"]].map(([k, v]) => `<code>${esc(k)}</code><span>${v}</span>`).join("")}</div>
      </details>
    </div>`;
  const q = (s) => host.querySelector(s);
  function run() {
    const flags = [...host.querySelectorAll(".rx-flags input:checked")].map((i) => i.value).join("");
    const text = q("#rx-t").value;
    let re;
    try { re = new RegExp(q("#rx-p").value, flags); q(".rx-err").hidden = true; }
    catch (e) { q(".rx-err").textContent = e.message; q(".rx-err").hidden = false; return; }
    const matches = [];
    if (q("#rx-p").value) {
      if (re.global) { for (const m of text.matchAll(re)) { matches.push(m); if (matches.length > 5000) break; } }
      else { const m = re.exec(text); if (m) matches.push(m); }
    }
    let html = "", last = 0;
    matches.forEach((m) => { if (!m[0].length) return; html += esc(text.slice(last, m.index)) + `<mark>${esc(m[0])}</mark>`; last = m.index + m[0].length; });
    q(".rx-hl").innerHTML = html + esc(text.slice(last)) || '<span class="muted">No text.</span>';
    q(".rx-count").textContent = `${matches.length} match${matches.length === 1 ? "" : "es"}`;
    q(".rx-list").innerHTML = matches.slice(0, 200).map((m, i) => `<div class="rx-m"><b>${i + 1}.</b> <code>${esc(m[0])}</code> <span class="muted">at ${m.index}</span>${m.length > 1 ? `<ul>${[...m].slice(1).map((g, k) => `<li>Group ${k + 1}: <code>${g === undefined ? "—" : esc(g)}</code></li>`).join("")}</ul>` : ""}${m.groups ? `<ul>${Object.entries(m.groups).map(([k, v]) => `<li>${esc(k)}: <code>${esc(v ?? "—")}</code></li>`).join("")}</ul>` : ""}</div>`).join("") || '<p class="muted">No matches.</p>';
    try { q(".rx-rep").textContent = text.replace(re, q("#rx-r").value); } catch { q(".rx-rep").textContent = ""; }
  }
  host.addEventListener("input", run);
  run();
  return { setFiles() {}, destroy() {} };
}

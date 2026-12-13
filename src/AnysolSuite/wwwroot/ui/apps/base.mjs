// Number Base Converter: binary, octal, decimal, hex and any base 2-36 (big numbers too),
// plus text to binary, hex and character codes.
const DIG = "0123456789abcdefghijklmnopqrstuvwxyz";
function parse(s, base) {
  s = s.trim().toLowerCase().replace(/[\s_]/g, "").replace(/^0[xbo]/, "");
  const neg = s.startsWith("-"); if (neg) s = s.slice(1);
  if (!s) return null;
  let n = 0n; const B = BigInt(base);
  for (const ch of s) { const d = DIG.indexOf(ch); if (d < 0 || d >= base) return null; n = n * B + BigInt(d); }
  return neg ? -n : n;
}
const show = (n, base) => (n < 0n ? "-" + (-n).toString(base) : n.toString(base));
const group = (s, size) => s.replace(new RegExp(`\\B(?=(.{${size}})+$)`, "g"), " ");

export function mount({ host }) {
  host.innerHTML = `
    <div class="app">
      <div class="app-row">
        <div class="field grow"><label for="b-v">Number</label><input id="b-v" spellcheck="false" value="255" autocomplete="off"></div>
        <div class="field"><label for="b-f">From base</label><select id="b-f">${[[2, "Binary (2)"], [8, "Octal (8)"], [10, "Decimal (10)"], [16, "Hexadecimal (16)"], ...Array.from({ length: 35 }, (_, i) => [i + 2, `Base ${i + 2}`]).filter(([b]) => ![2, 8, 10, 16].includes(b))].map(([b, l]) => `<option value="${b}" ${b === 10 ? "selected" : ""}>${l}</option>`).join("")}</select></div>
      </div>
      <p class="error b-err" hidden></p>
      <div class="nw-out b-out"></div>
      <div class="app-out">
        <strong>Text ⇄ codes</strong>
        <div class="field"><label for="b-t">Text</label><input id="b-t" value="Anysol"></div>
        <div class="b-text"></div>
      </div>
    </div>`;
  const q = (s) => host.querySelector(s);
  function run() {
    const n = parse(q("#b-v").value, Number(q("#b-f").value));
    q(".b-err").hidden = n !== null || !q("#b-v").value.trim();
    q(".b-err").textContent = "That isn't a valid number in the chosen base.";
    q(".b-out").innerHTML = n === null ? "" : [["Binary", group(show(n, 2), 4)], ["Octal", show(n, 8)], ["Decimal", show(n, 10).replace(/\B(?=(\d{3})+(?!\d))/g, ",")], ["Hexadecimal", show(n, 16).toUpperCase()], ["Base 36", show(n, 36)]]
      .map(([k, v]) => `<div class="nw-row"><span class="muted">${k}</span><div class="nw-val mono">${v}</div><button type="button" class="btn small">Copy</button></div>`).join("");
    const bytes = new TextEncoder().encode(q("#b-t").value);
    q(".b-text").innerHTML = [["Binary (UTF-8)", [...bytes].map((b) => b.toString(2).padStart(8, "0")).join(" ")], ["Hex (UTF-8)", [...bytes].map((b) => b.toString(16).padStart(2, "0")).join(" ")], ["Character codes", [...q("#b-t").value].map((c) => c.codePointAt(0)).join(" ")]]
      .map(([k, v]) => `<div class="nw-row"><span class="muted">${k}</span><div class="nw-val mono">${v || "&nbsp;"}</div><button type="button" class="btn small">Copy</button></div>`).join("");
  }
  host.addEventListener("input", run);
  host.addEventListener("click", async (e) => {
    const b = e.target.closest(".nw-row button"); if (!b) return;
    try { await navigator.clipboard.writeText(b.previousElementSibling.textContent.replace(/,/g, "")); b.textContent = "Copied"; } catch { b.textContent = "Select it"; }
    setTimeout(() => (b.textContent = "Copy"), 1200);
  });
  run();
  return { setFiles() {}, destroy() {} };
}

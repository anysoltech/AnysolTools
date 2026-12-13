// SIP, lump sum and step-up SIP calculator with a year-by-year growth table.
const inr = (v) => "₹" + Math.round(v).toLocaleString("en-IN");

export function mount({ host }) {
  host.innerHTML = `
    <div class="app">
      <div class="seg sip-mode" role="group"><button type="button" data-m="sip" class="active">SIP</button><button type="button" data-m="step">Step-up SIP</button><button type="button" data-m="lump">Lump sum</button></div>
      <div class="app-row">
        <div class="field"><label for="s-a" class="s-al">Monthly investment (₹)</label><input id="s-a" type="number" min="1" step="any" value="10000"></div>
        <div class="field"><label for="s-r">Expected return (% a year)</label><input id="s-r" type="number" min="0" max="50" step="any" value="12"></div>
        <div class="field"><label for="s-y">Time (years)</label><input id="s-y" type="number" min="1" max="50" step="1" value="10"></div>
        <div class="field s-stepf" hidden><label for="s-s">Increase each year (%)</label><input id="s-s" type="number" min="0" max="100" step="any" value="10"></div>
      </div>
      <div class="sip-sum"></div>
      <div class="sip-bar"><span class="inv"></span><span class="gain"></span></div>
      <div class="app-out"><strong>Year by year</strong><div class="table-wrap"><table class="sip-table"><thead><tr><th>Year</th><th>Invested</th><th>Returns</th><th>Value</th></tr></thead><tbody></tbody></table></div></div>
      <p class="muted small">Returns are an estimate at a constant rate, compounded monthly. Actual market returns vary.</p>
    </div>`;
  const q = (s) => host.querySelector(s);
  let mode = "sip";
  function run() {
    const amt = Math.max(0, +q("#s-a").value || 0), rate = Math.max(0, +q("#s-r").value || 0) / 100, years = Math.min(50, Math.max(1, Math.round(+q("#s-y").value || 1)));
    const step = Math.max(0, +q("#s-s").value || 0) / 100, i = rate / 12;
    let value = 0, invested = 0, monthly = amt;
    const rows = [];
    if (mode === "lump") { value = invested = amt; }
    for (let y = 1; y <= years; y++) {
      for (let m = 0; m < 12; m++) {
        if (mode !== "lump") { value += monthly; invested += monthly; }
        value *= 1 + i;
      }
      rows.push([y, invested, value]);
      if (mode === "step") monthly *= 1 + step;
    }
    const gain = value - invested;
    q(".sip-sum").innerHTML = `<div><span class="muted">Invested</span><b>${inr(invested)}</b></div><div><span class="muted">Estimated returns</span><b class="ok">${inr(gain)}</b></div><div><span class="muted">Total value</span><b>${inr(value)}</b></div>`;
    q(".sip-bar .inv").style.width = `${(invested / value) * 100 || 100}%`;
    q(".sip-bar .gain").style.width = `${(gain / value) * 100 || 0}%`;
    q(".sip-table tbody").innerHTML = rows.map(([y, inv, v]) => `<tr><td>${y}</td><td>${inr(inv)}</td><td>${inr(v - inv)}</td><td><b>${inr(v)}</b></td></tr>`).join("");
  }
  q(".sip-mode").addEventListener("click", (e) => {
    const b = e.target.closest("button[data-m]"); if (!b) return;
    mode = b.dataset.m;
    host.querySelectorAll(".sip-mode button").forEach((x) => x.classList.toggle("active", x === b));
    q(".s-al").textContent = mode === "lump" ? "One-time investment (₹)" : "Monthly investment (₹)";
    if (mode === "lump" && +q("#s-a").value < 50000) q("#s-a").value = 100000;
    if (mode !== "lump" && +q("#s-a").value >= 100000) q("#s-a").value = 10000;
    q(".s-stepf").hidden = mode !== "step";
    run();
  });
  host.addEventListener("input", run);
  run();
  return { setFiles() {}, destroy() {} };
}

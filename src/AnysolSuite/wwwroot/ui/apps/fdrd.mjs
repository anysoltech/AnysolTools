// Fixed deposit and recurring deposit maturity, compounded the way Indian banks do (quarterly by default).
const inr = (v) => "₹" + Math.round(v).toLocaleString("en-IN");

/** FD maturity. n = compounding periods a year (0 = simple interest paid out). */
export function fd(p, ratePct, months, n = 4) {
  const r = ratePct / 100, years = months / 12;
  return n === 0 ? p * (1 + r * years) : p * (1 + r / n) ** (n * years);
}
/** RD maturity: each monthly deposit compounds quarterly for the months it stays in. */
export function rd(m, ratePct, months) {
  const r = ratePct / 100;
  let total = 0;
  for (let k = 0; k < months; k++) total += m * (1 + r / 4) ** ((months - k) / 3);
  return total;
}

export function mount({ host }) {
  host.innerHTML = `
    <div class="app">
      <div class="seg fr-mode"><button type="button" data-m="fd" class="active">Fixed deposit (FD)</button><button type="button" data-m="rd">Recurring deposit (RD)</button></div>
      <div class="app-row">
        <div class="field"><label for="fr-a" class="fr-al">Deposit (₹)</label><input id="fr-a" type="number" min="1" step="any" value="100000"></div>
        <div class="field"><label for="fr-r">Interest rate (% a year)</label><input id="fr-r" type="number" min="0" max="20" step="any" value="7.1"></div>
        <div class="field"><label for="fr-y">Years</label><input id="fr-y" type="number" min="0" max="30" step="1" value="5"></div>
        <div class="field"><label for="fr-m">+ Months</label><input id="fr-m" type="number" min="0" max="11" step="1" value="0"></div>
        <div class="field fr-cf"><label for="fr-n">Interest</label><select id="fr-n"><option value="4">Compounded quarterly</option><option value="12">Compounded monthly</option><option value="2">Compounded half-yearly</option><option value="1">Compounded yearly</option><option value="0">Paid out (simple)</option></select></div>
      </div>
      <div class="sip-sum fr-sum"></div>
      <p class="muted small">Banks compound most deposits quarterly. TDS of 10% applies when interest from one bank passes ₹50,000 a year (₹1,00,000 for senior citizens). Actual returns depend on the bank.</p>
    </div>`;
  const q = (s) => host.querySelector(s);
  let mode = "fd";
  function run() {
    const a = Math.max(0, +q("#fr-a").value || 0), r = Math.max(0, +q("#fr-r").value || 0);
    const months = Math.min(360, Math.max(1, Math.round((+q("#fr-y").value || 0) * 12 + (+q("#fr-m").value || 0))));
    const n = +q("#fr-n").value;
    const invested = mode === "fd" ? a : a * months;
    const value = mode === "fd" ? fd(a, r, months, n) : rd(a, r, months);
    const interest = value - invested;
    const label = mode === "fd" && n === 0 ? "Total paid back" : "Maturity value";
    q(".fr-sum").innerHTML = `<div><span class="muted">Invested</span><b>${inr(invested)}</b></div><div><span class="muted">Interest earned</span><b class="ok">${inr(interest)}</b></div><div><span class="muted">${label}</span><b>${inr(value)}</b></div>` +
      (mode === "fd" && n === 0 ? `<div><span class="muted">Interest each month</span><b>${inr((a * r) / 1200)}</b></div>` : "");
  }
  q(".fr-mode").addEventListener("click", (e) => {
    const b = e.target.closest("button"); if (!b) return;
    mode = b.dataset.m; q(".fr-mode").querySelectorAll("button").forEach((x) => x.classList.toggle("active", x === b));
    q(".fr-al").textContent = mode === "fd" ? "Deposit (₹)" : "Monthly deposit (₹)";
    q("#fr-a").value = mode === "fd" ? 100000 : 5000;
    q(".fr-cf").hidden = mode === "rd";
    run();
  });
  host.addEventListener("input", run);
  run();
  return { setFiles() {}, destroy() {} };
}

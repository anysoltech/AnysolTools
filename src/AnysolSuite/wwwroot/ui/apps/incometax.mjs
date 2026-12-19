// Indian income tax, FY 2026-27 (AY 2027-28): new regime vs old regime, side by side.
// Rates: new regime slabs 4/8/12/16/20/24 lakh, standard deduction 75,000, rebate up to 60,000 at 12 lakh
// with marginal relief; old regime 2.5/5/10 lakh (age-based exemption), standard deduction 50,000,
// rebate up to 12,500 at 5 lakh. Surcharge 10/15/25/37% above 50 lakh/1 cr/2 cr/5 cr (new regime capped at 25%).
// Health and education cess 4%. Budget 2026 left these unchanged from FY 2025-26.
const inr = (v) => "₹" + Math.round(v).toLocaleString("en-IN");
const L = 100000;

const NEW = [[4 * L, 0], [8 * L, 0.05], [12 * L, 0.1], [16 * L, 0.15], [20 * L, 0.2], [24 * L, 0.25], [Infinity, 0.3]];
const OLD = (age) => [[age === "80" ? 5 * L : age === "60" ? 3 * L : 2.5 * L, 0], [5 * L, 0.05], [10 * L, 0.2], [Infinity, 0.3]];

function slabTax(income, slabs) {
  let tax = 0, prev = 0;
  for (const [upto, rate] of slabs) {
    if (income > prev) tax += (Math.min(income, upto) - prev) * rate;
    prev = upto;
  }
  return tax;
}
const SUR = [[50 * L, 0.1], [100 * L, 0.15], [200 * L, 0.25], [500 * L, 0.37]];
const surRate = (inc, cap) => { let r = 0; for (const [t, s] of SUR) if (inc > t) r = Math.min(s, cap); return r; };

/** Tax before cess, with the rebate, its marginal relief, and surcharge with marginal relief. */
export function regimeTax(income, regime, age = "below60") {
  const slabs = regime === "new" ? NEW : OLD(age);
  let base = slabTax(income, slabs);
  let rebate = 0;
  if (regime === "new") {
    if (income <= 12 * L) rebate = Math.min(base, 60000);
    else if (base > income - 12 * L) rebate = base - (income - 12 * L); // marginal relief just above 12 lakh
  } else if (income <= 5 * L) rebate = Math.min(base, 12500);
  base -= rebate;
  const cap = regime === "new" ? 0.25 : 0.37;
  const r = surRate(income, cap);
  let surcharge = base * r;
  if (r > 0) { // surcharge marginal relief: extra tax can't exceed the income above the threshold
    const t = [...SUR].reverse().find(([th]) => income > th)[0];
    const atT = slabTax(t, slabs) * (1 + surRate(t, cap));
    surcharge = Math.max(0, Math.min(surcharge, atT + (income - t) - base));
  }
  const cess = (base + surcharge) * 0.04;
  return { slab: base + rebate, rebate, surcharge, cess, total: base + surcharge + cess };
}

const num = (el) => Math.max(0, +el.value || 0);

export function mount({ host }) {
  const f = (id, label, val = "", help = "") => `<div class="field"><label for="${id}">${label}</label><input id="${id}" type="number" min="0" step="any" value="${val}" inputmode="numeric">${help ? `<small class="muted">${help}</small>` : ""}</div>`;
  host.innerHTML = `
    <div class="app">
      <div class="app-row">
        ${f("it-sal", "Salary or pension (gross, a year)", "1500000")}
        ${f("it-oth", "Other income (interest, rent, business)", "0")}
        <div class="field"><label for="it-age">Age</label><select id="it-age"><option value="below60">Below 60</option><option value="60">60 to 79</option><option value="80">80 or more</option></select></div>
      </div>
      <details class="it-ded" open><summary><b>Deductions</b> <span class="muted small">(only the old regime allows most of these)</span></summary>
        <div class="app-row" style="margin-top:10px">
          ${f("it-80c", "80C (PF, PPF, ELSS, LIC…)", "150000", "Up to ₹1,50,000")}
          ${f("it-80d", "80D health insurance", "25000")}
          ${f("it-hra", "HRA exemption", "0")}
          ${f("it-home", "Home loan interest (self-occupied)", "0", "Up to ₹2,00,000")}
          ${f("it-nps", "NPS 80CCD(1B)", "0", "Up to ₹50,000")}
          ${f("it-other", "Other deductions (80E, 80G…)", "0")}
          ${f("it-enps", "Employer NPS 80CCD(2)", "0", "Allowed in both regimes")}
        </div>
      </details>
      <div class="it-out"></div>
      <p class="muted small">For FY 2026-27 (AY 2027-28) for a resident individual, with the standard deduction for salary or pension. It leaves out special-rate income such as capital gains, and the surcharge cap on them. This is an estimate, not tax advice.</p>
    </div>`;
  const q = (s) => host.querySelector(s);
  function run() {
    const sal = num(q("#it-sal")), oth = num(q("#it-oth")), age = q("#it-age").value, enps = num(q("#it-enps"));
    const gross = sal + oth;
    const oldDed = Math.min(num(q("#it-80c")), 150000) + num(q("#it-80d")) + num(q("#it-hra")) + Math.min(num(q("#it-home")), 200000) +
      Math.min(num(q("#it-nps")), 50000) + num(q("#it-other")) + enps;
    const incNew = Math.max(0, gross - Math.min(sal, 75000) - enps);
    const incOld = Math.max(0, gross - Math.min(sal, 50000) - oldDed);
    const n = regimeTax(incNew, "new"), o = regimeTax(incOld, "old", age);
    const better = n.total < o.total ? "new" : o.total < n.total ? "old" : "";
    const row = (label, a, b, cls = "") => `<tr class="${cls}"><td>${label}</td><td>${a}</td><td>${b}</td></tr>`;
    q(".it-out").innerHTML = `
      <div class="app-out">
        <strong>${better ? `The ${better} regime saves you ${inr(Math.abs(n.total - o.total))} a year` : "Both regimes cost the same"}</strong>
        <div class="table-wrap" style="max-height:none"><table class="sip-table">
          <thead><tr><th></th><th>New regime${better === "new" ? " ✓" : ""}</th><th>Old regime${better === "old" ? " ✓" : ""}</th></tr></thead>
          <tbody>
            ${row("Gross income", inr(gross), inr(gross))}
            ${row("Standard deduction", inr(Math.min(sal, 75000)), inr(Math.min(sal, 50000)))}
            ${row("Other deductions", inr(enps), inr(oldDed))}
            ${row("<b>Taxable income</b>", `<b>${inr(incNew)}</b>`, `<b>${inr(incOld)}</b>`)}
            ${row("Tax on slabs", inr(n.slab), inr(o.slab))}
            ${row("Rebate (87A)", "−" + inr(n.rebate), "−" + inr(o.rebate))}
            ${n.surcharge || o.surcharge ? row("Surcharge", inr(n.surcharge), inr(o.surcharge)) : ""}
            ${row("Cess (4%)", inr(n.cess), inr(o.cess))}
            ${row("<b>Total tax</b>", `<b>${inr(n.total)}</b>`, `<b>${inr(o.total)}</b>`)}
            ${row("Each month", inr(n.total / 12), inr(o.total / 12))}
            ${row("Income after tax, a month", inr((gross - n.total) / 12), inr((gross - o.total) / 12))}
          </tbody></table></div>
      </div>`;
  }
  host.addEventListener("input", run);
  run();
  return { setFiles() {}, destroy() {} };
}

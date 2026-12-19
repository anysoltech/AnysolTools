// GST invoice: a form here, the PDF is drawn on the server (which recalculates every total).
const V = new URL(import.meta.url).searchParams.get("v") || "";
const K = await import(`/ui/kit.mjs?v=${V}`);
const KEY = "invoice-seller";
const RATES = [0, 0.25, 3, 5, 12, 18, 28, 40];
const r2 = (v) => Math.round((v + Number.EPSILON) * 100) / 100;
const inr = (v) => (v < 0 ? "-₹" : "₹") + Math.abs(v).toLocaleString("en-IN", { minimumFractionDigits: 2, maximumFractionDigits: 2 });
const today = () => new Date().toISOString().slice(0, 10);

const party = (p, who) => `
  <fieldset class="inv-party" data-p="${p}"><legend>${who}</legend>
    <div class="field"><label>Name</label><input data-k="name" maxlength="120" autocomplete="organization"></div>
    <div class="field"><label>Address</label><textarea data-k="address" rows="2" maxlength="300"></textarea></div>
    <div class="app-row">
      <div class="field"><label>GSTIN</label><input data-k="gstin" maxlength="15" class="mono" placeholder="Optional"></div>
      <div class="field"><label>State</label><input data-k="state" maxlength="40" placeholder="e.g. Telangana (36)"></div>
    </div>
  </fieldset>`;

export function mount({ host, tool }) {
  host.innerHTML = `
    <div class="app inv">
      <div class="app-row">
        <div class="field"><label for="i-no">Invoice no.</label><input id="i-no" maxlength="40" value="INV-001"></div>
        <div class="field"><label for="i-date">Date</label><input id="i-date" type="date" value="${today()}"></div>
        <div class="field"><label for="i-due">Due date</label><input id="i-due" type="date"></div>
        <div class="field"><label for="i-tax">Tax</label><select id="i-tax"><option value="0">CGST + SGST (same state)</option><option value="1">IGST (other state)</option></select></div>
      </div>
      <div class="inv-parties">${party("seller", "From (your business)")}${party("buyer", "Bill to")}</div>
      <label class="check"><input type="checkbox" class="inv-remember"> Remember my business details on this device</label>
      <div class="table-wrap"><table class="inv-items">
        <thead><tr><th>Item</th><th>HSN/SAC</th><th>Qty</th><th>Unit</th><th>Rate (₹)</th><th>GST %</th><th>Amount</th><th></th></tr></thead>
        <tbody></tbody></table></div>
      <button type="button" class="btn small inv-add" style="align-self:flex-start">+ Add item</button>
      <div class="inv-sum app-out"></div>
      <div class="app-row">
        <div class="field grow"><label for="i-bank">Bank details</label><textarea id="i-bank" rows="2" maxlength="300" placeholder="Bank, account no., IFSC, UPI ID"></textarea></div>
        <div class="field grow"><label for="i-notes">Notes / terms</label><textarea id="i-notes" rows="2" maxlength="600" placeholder="e.g. Payment due in 15 days"></textarea></div>
      </div>
      <p class="error inv-err" hidden></p>
      <button type="button" class="btn primary inv-go">Download invoice PDF</button>
      <p class="muted small">Check the GST rates and HSN codes for your goods or services. The invoice is made on our server and deleted straight after; nothing is stored.</p>
    </div>`;
  const q = (s) => host.querySelector(s);
  const body = q(".inv-items tbody");

  function addRow(it = {}) {
    const tr = document.createElement("tr");
    tr.innerHTML = `
      <td><input data-k="description" maxlength="200" aria-label="Item" value="${K.esc(it.description || "")}"></td>
      <td><input data-k="hsn" maxlength="12" class="mono" aria-label="HSN or SAC" style="width:7em" value="${K.esc(it.hsn || "")}"></td>
      <td><input data-k="qty" type="number" min="0" step="any" aria-label="Quantity" style="width:5em" value="${it.qty ?? 1}"></td>
      <td><input data-k="unit" maxlength="10" aria-label="Unit" style="width:4.5em" placeholder="Nos" value="${K.esc(it.unit || "")}"></td>
      <td><input data-k="rate" type="number" min="0" step="any" aria-label="Rate" style="width:7em" value="${it.rate ?? ""}"></td>
      <td><select data-k="gst" aria-label="GST rate">${RATES.map((r) => `<option${r === (it.gst ?? 18) ? " selected" : ""}>${r}</option>`).join("")}</select></td>
      <td class="inv-amt num"></td>
      <td><button type="button" class="btn small inv-del" aria-label="Remove item">✕</button></td>`;
    body.append(tr);
    calc();
  }
  const items = () => [...body.rows].map((tr) => {
    const v = (k) => tr.querySelector(`[data-k="${k}"]`).value;
    return { description: v("description").trim(), hsn: v("hsn").trim(), qty: +v("qty") || 0, unit: v("unit").trim(), rate: +v("rate") || 0, gst: +v("gst") };
  });
  const partyOf = (p) => Object.fromEntries([...q(`[data-p="${p}"]`).querySelectorAll("[data-k]")].map((el) => [el.dataset.k, el.value.trim()]));

  function calc() {
    let taxable = 0, tax = 0;
    [...body.rows].forEach((tr, i) => {
      const it = items()[i], amt = r2(it.qty * it.rate);
      taxable += amt; tax += r2((amt * it.gst) / 100);
      tr.querySelector(".inv-amt").textContent = inr(amt);
    });
    const total = taxable + tax, rounded = Math.round(total), inter = q("#i-tax").value === "1";
    const lines = [["Taxable value", taxable], ...(inter ? [["IGST", tax]] : [["CGST", tax / 2], ["SGST", tax / 2]]), ["Round off", rounded - total]];
    q(".inv-sum").innerHTML = lines.map(([l, v]) => `<div class="inv-line"><span class="muted">${l}</span><span>${inr(r2(v))}</span></div>`).join("") +
      `<div class="inv-line inv-total"><span>Total</span><b>${inr(rounded)}</b></div>`;
  }

  try { const s = JSON.parse(localStorage.getItem(KEY) || "null"); if (s) { q(".inv-remember").checked = true; for (const [k, v] of Object.entries(s)) { const el = q(`[data-p="seller"] [data-k="${k}"]`); if (el && typeof v === "string") el.value = v; } } } catch { /* storage blocked */ }
  addRow({ description: "", qty: 1, gst: 18 });

  host.addEventListener("input", calc);
  host.addEventListener("change", calc);
  q(".inv-add").addEventListener("click", () => addRow());
  body.addEventListener("click", (e) => { const b = e.target.closest(".inv-del"); if (b && body.rows.length > 1) { b.closest("tr").remove(); calc(); } });

  q(".inv-go").addEventListener("click", async () => {
    const btn = q(".inv-go"), err = q(".inv-err");
    const seller = partyOf("seller");
    try { if (q(".inv-remember").checked) localStorage.setItem(KEY, JSON.stringify(seller)); else localStorage.removeItem(KEY); } catch { /* storage blocked */ }
    const data = {
      title: "Tax Invoice", number: q("#i-no").value.trim(), date: q("#i-date").value, due: q("#i-due").value,
      interstate: q("#i-tax").value === "1", seller, buyer: partyOf("buyer"), items: items(),
      bank: q("#i-bank").value.trim(), notes: q("#i-notes").value.trim(),
    };
    if (!seller.name) return K.say(err, "Add your business name.");
    if (!data.items.some((i) => i.description)) return K.say(err, "Add at least one item with a description.");
    K.say(err, "");
    btn.disabled = true; btn.textContent = "Making PDF…";
    try {
      const fd = new FormData();
      fd.append("invoice", JSON.stringify(data));
      const res = await fetch(`/api/tools/${tool.id}`, { method: "POST", body: fd });
      if (!res.ok) { let m = "Couldn't make the invoice."; try { m = (await res.json()).error || m; } catch { /* not json */ } throw new Error(m); }
      K.download(await res.blob(), `invoice-${(data.number || "draft").replace(/[^\w-]+/g, "-")}.pdf`);
    } catch (e) { K.say(err, e.message); }
    finally { btn.disabled = false; btn.textContent = "Download invoice PDF"; }
  });
  return { setFiles() {}, destroy() {} };
}

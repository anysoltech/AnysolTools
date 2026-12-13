// Number to Words: Indian (lakh, crore) and international systems, with a cheque-style amount line.
const ONES = ["", "One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine", "Ten", "Eleven", "Twelve", "Thirteen", "Fourteen", "Fifteen", "Sixteen", "Seventeen", "Eighteen", "Nineteen"];
const TENS = ["", "", "Twenty", "Thirty", "Forty", "Fifty", "Sixty", "Seventy", "Eighty", "Ninety"];
const below100 = (n) => (n < 20 ? ONES[n] : TENS[Math.floor(n / 10)] + (n % 10 ? "-" + ONES[n % 10] : ""));
const below1000 = (n) => [n >= 100 ? ONES[Math.floor(n / 100)] + " Hundred" : "", below100(n % 100)].filter(Boolean).join(" ");

function indian(n) { // n: BigInt
  if (n === 0n) return "Zero";
  const parts = [];
  const crore = n / 10000000n, rest = n % 10000000n;
  if (crore) parts.push((crore >= 100n ? indian(crore) : below100(Number(crore))) + " Crore");
  const lakh = Number(rest / 100000n), th = Number((rest / 1000n) % 100n), h = Number(rest % 1000n);
  if (lakh) parts.push(below100(lakh) + " Lakh");
  if (th) parts.push(below100(th) + " Thousand");
  if (h) parts.push(below1000(h));
  return parts.join(" ");
}
const SCALE = ["", "Thousand", "Million", "Billion", "Trillion", "Quadrillion", "Quintillion"];
function intl(n) {
  if (n === 0n) return "Zero";
  const parts = [];
  for (let i = 0; n > 0n; i++, n /= 1000n) { const c = Number(n % 1000n); if (c) parts.unshift(below1000(c) + (SCALE[i] ? " " + SCALE[i] : "")); }
  return parts.join(" ");
}
const CUR = { INR: ["Rupees", "Rupee", "Paise", "Paisa"], USD: ["Dollars", "Dollar", "Cents", "Cent"], EUR: ["Euros", "Euro", "Cents", "Cent"], GBP: ["Pounds", "Pound", "Pence", "Penny"], AED: ["Dirhams", "Dirham", "Fils", "Fils"] };

export function mount({ host }) {
  host.innerHTML = `
    <div class="app">
      <div class="app-row">
        <div class="field grow"><label for="nw-n">Number or amount</label><input id="nw-n" inputmode="decimal" value="1234567.50" autocomplete="off"></div>
        <div class="field"><label for="nw-c">Currency</label><select id="nw-c">${Object.keys(CUR).map((c) => `<option>${c}</option>`).join("")}</select></div>
        <div class="field"><label for="nw-s">Number system</label><select id="nw-s"><option value="in">Indian (lakh, crore)</option><option value="intl">International (million)</option></select></div>
      </div>
      <p class="error nw-err" hidden></p>
      <div class="nw-out"></div>
    </div>`;
  const q = (s) => host.querySelector(s);
  function run() {
    const raw = q("#nw-n").value.replace(/[,\s₹$€£]/g, "");
    if (!/^\d{1,21}(\.\d{0,2})?$/.test(raw)) {
      q(".nw-err").textContent = raw ? "Enter a positive number with up to 21 digits and 2 decimals." : "";
      q(".nw-err").hidden = !raw; q(".nw-out").innerHTML = ""; return;
    }
    q(".nw-err").hidden = true;
    const [ip, dp = ""] = raw.split(".");
    const whole = BigInt(ip), fraction = Number((dp + "00").slice(0, 2));
    const sys = q("#nw-s").value, words = sys === "in" ? indian : intl;
    const [many, one, subMany, subOne] = CUR[q("#nw-c").value];
    const main = `${words(whole)} ${whole === 1n ? one : many}`;
    const cheque = `${main}${fraction ? ` and ${below100(fraction)} ${fraction === 1 ? subOne : subMany}` : ""} Only`;
    const grp = (s, ind) => ind ? s.replace(/(\d)(?=(\d\d)+\d$)/g, "$1,") : s.replace(/\B(?=(\d{3})+(?!\d))/g, ",");
    const fmtIn = grp(ip, true) + (dp ? "." + (dp + "00").slice(0, 2) : ""), fmtIntl = grp(ip, false) + (dp ? "." + (dp + "00").slice(0, 2) : "");
    const rows = [["In words", words(whole) + (fraction ? ` point ${[...String(fraction).padStart(2, "0")].map((d) => ONES[+d] || "Zero").join(" ")}` : "")],
      ["Amount (cheque)", cheque], ["Upper case", cheque.toUpperCase()], ["Indian format", fmtIn], ["International format", fmtIntl]];
    q(".nw-out").innerHTML = rows.map(([k, v]) => `<div class="nw-row"><span class="muted">${k}</span><div class="nw-val">${v}</div><button type="button" class="btn small">Copy</button></div>`).join("");
  }
  host.addEventListener("input", run);
  host.addEventListener("click", async (e) => {
    const b = e.target.closest(".nw-row button"); if (!b) return;
    try { await navigator.clipboard.writeText(b.previousElementSibling.textContent); b.textContent = "Copied"; } catch { b.textContent = "Select it"; }
    setTimeout(() => (b.textContent = "Copy"), 1200);
  });
  run();
  return { setFiles() {}, destroy() {} };
}

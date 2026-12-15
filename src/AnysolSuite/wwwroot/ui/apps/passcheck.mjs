// Password Strength Checker: estimates how long a password would survive guessing, flags common
// weaknesses, and suggests fixes. The password never leaves the page.
const COMMON = new Set(("123456 password 12345678 qwerty 123456789 12345 1234 111111 1234567 dragon 123123 baseball abc123 football " +
  "monkey letmein 696969 shadow master 666666 qwertyuiop 123321 mustang 1234567890 michael 654321 superman 1qaz2wsx 7777777 " +
  "121212 000000 qazwsx 123qwe killer trustno1 jordan jennifer zxcvbnm asdfgh hunter buster soccer harley batman andrew tigger " +
  "sunshine iloveyou 2000 charlie robert thomas hockey ranger daniel starwars klaster 112233 george computer michelle jessica " +
  "pepper 1111 zxcvbn 555555 11111111 131313 freedom 777777 pass maggie 159753 aaaaaa ginger princess joshua cheese amanda " +
  "summer love ashley nicole chelsea biteme matthew access yankees 987654321 dallas austin thunder taylor matrix admin welcome " +
  "login passw0rd p@ssw0rd p@ssword password1 password123 admin123 india india123 qwerty123 welcome1 abcd1234 changeme secret " +
  "default root toor guest test test123 hello hello123 sachin krishna ganesh sairam om omsairam").split(" "));
const WORDS = ["password", "admin", "welcome", "login", "qwerty", "india", "love", "secret", "monkey", "dragon", "master", "letmein", "sunshine", "princess", "football", "cricket"];
const ROWS = ["qwertyuiop", "asdfghjkl", "zxcvbnm", "1234567890", "1qaz2wsx3edc", "!@#$%^&*()"];
const LEET = { "@": "a", 4: "a", 3: "e", 1: "i", "!": "i", 0: "o", $: "s", 5: "s", 7: "t" };

function sequences(p) {
  const s = p.toLowerCase();
  let n = 0;
  for (let i = 0; i + 2 < s.length; i++) {
    const a = s.charCodeAt(i), b = s.charCodeAt(i + 1), c = s.charCodeAt(i + 2);
    if ((b - a === 1 && c - b === 1) || (a - b === 1 && b - c === 1)) n++;
    else if (ROWS.some((r) => r.includes(s.slice(i, i + 3)) || [...r].reverse().join("").includes(s.slice(i, i + 3)))) n++;
  }
  return n;
}

export function analyse(p) {
  const tips = [];
  const lower = p.toLowerCase();
  const unleet = [...lower].map((c) => LEET[c] || c).join("");
  const pool = (/[a-z]/.test(p) ? 26 : 0) + (/[A-Z]/.test(p) ? 26 : 0) + (/\d/.test(p) ? 10 : 0) + (/[^A-Za-z0-9]/.test(p) ? 33 : 0) + (/[^\x00-\x7f]/.test(p) ? 100 : 0);
  let bits = p.length * Math.log2(Math.max(pool, 1));
  if (COMMON.has(lower) || COMMON.has(unleet)) { bits = Math.min(bits, 10); tips.push("This is one of the most common passwords: it is guessed first."); }
  const word = WORDS.find((w) => unleet.includes(w));
  if (word) { bits -= Math.min(bits / 2, word.length * 3.5); tips.push(`It contains the common word “${word}”. Swapping letters for symbols (like @ for a) doesn't fool guessing tools.`); }
  const seq = sequences(p);
  if (seq) { bits -= Math.min(bits / 3, seq * 3); tips.push("Avoid sequences and keyboard runs such as abc, 123 or qwerty."); }
  const repeats = p.length - new Set(p).size;
  if (p.length && repeats / p.length > 0.4) { bits *= 0.7; tips.push("Too many repeated characters."); }
  if (/(19|20)\d\d/.test(p)) { bits -= 4; tips.push("Years and dates (like birth years) are easy to guess."); }
  if (/^[A-Za-z][a-z]+[\d!@#$%&*._-]{1,6}$/.test(p)) { bits = Math.min(bits, 30); tips.push("“Word + number + symbol” is the first pattern attackers try."); }
  if (p.length < 12) tips.push("Use at least 12 characters; length helps more than symbols.");
  if (pool <= 36 && p.length < 16) tips.push("Mix upper and lower case, digits and symbols, or use a longer passphrase of 4 to 5 random words.");
  bits = Math.max(0, bits);
  const score = bits < 28 ? 0 : bits < 40 ? 1 : bits < 60 ? 2 : bits < 80 ? 3 : 4;
  return { bits, score, tips, pool };
}

function duration(sec) {
  if (!isFinite(sec) || sec > 3.15e16) return "longer than the age of the universe";
  if (sec < 1) return "instantly";
  const units = [["year", 31557600], ["day", 86400], ["hour", 3600], ["minute", 60], ["second", 1]];
  for (const [u, s] of units) if (sec >= s) {
    const n = sec / s;
    if (u === "year" && n >= 1e6) return `${n >= 1e9 ? (n / 1e9).toFixed(0) + " billion" : (n / 1e6).toFixed(0) + " million"} years`;
    const r = Math.round(n);
    return `${r.toLocaleString()} ${u}${r === 1 ? "" : "s"}`;
  }
  return "instantly";
}

export function mount({ host }) {
  host.innerHTML = `
    <div class="app">
      <div class="field"><label for="pc-in">Password</label>
        <div class="pc-wrap"><input id="pc-in" type="password" autocomplete="off" spellcheck="false" placeholder="Type a password to test"><button type="button" class="btn small pc-eye" aria-pressed="false">Show</button></div>
        <small class="muted">Checked on this page only. It is never sent anywhere.</small></div>
      <div class="pc-meter" data-s="-1"><i></i><i></i><i></i><i></i><i></i></div>
      <div class="pc-res" hidden>
        <div class="nw-out">
          <div class="nw-row"><span class="muted">Strength</span><div class="nw-val pc-label"></div></div>
          <div class="nw-row"><span class="muted">Estimated entropy</span><div class="nw-val pc-bits"></div></div>
          <div class="nw-row"><span class="muted">Online attack<br><small>(100 guesses / hour)</small></span><div class="nw-val pc-t1"></div></div>
          <div class="nw-row"><span class="muted">Offline, slow hash<br><small>(10,000 / second)</small></span><div class="nw-val pc-t2"></div></div>
          <div class="nw-row"><span class="muted">Offline, fast hash<br><small>(10 billion / second)</small></span><div class="nw-val pc-t3"></div></div>
        </div>
        <ul class="pc-tips"></ul>
      </div>
      <p class="muted">Need a strong one? Use the <a href="#/tool/password-generator">Password Generator</a>. For files, prefer a long passphrase with <a href="#/tool/pq-encrypt">Quantum-safe Encrypt</a>.</p>
    </div>`;
  const q = (s) => host.querySelector(s);
  const LABELS = ["Very weak", "Weak", "Fair", "Strong", "Very strong"];
  function run() {
    const p = q("#pc-in").value;
    q(".pc-res").hidden = !p;
    if (!p) { q(".pc-meter").dataset.s = "-1"; return; }
    const r = analyse(p);
    q(".pc-meter").dataset.s = r.score;
    q(".pc-label").textContent = LABELS[r.score];
    q(".pc-bits").textContent = `${Math.round(r.bits)} bits`;
    const guesses = 2 ** r.bits / 2;
    q(".pc-t1").textContent = duration(guesses / (100 / 3600));
    q(".pc-t2").textContent = duration(guesses / 1e4);
    q(".pc-t3").textContent = duration(guesses / 1e10);
    const tips = r.tips.length ? r.tips : ["No common weaknesses found. Use it for one site only, and turn on two-factor sign-in where you can."];
    q(".pc-tips").replaceChildren(...tips.map((t) => Object.assign(document.createElement("li"), { textContent: t })));
  }
  q("#pc-in").addEventListener("input", run);
  q(".pc-eye").addEventListener("click", (e) => {
    const show = q("#pc-in").type === "password";
    q("#pc-in").type = show ? "text" : "password";
    e.currentTarget.textContent = show ? "Hide" : "Show";
    e.currentTarget.setAttribute("aria-pressed", show);
  });
  return { setFiles() {}, destroy() { q("#pc-in").value = ""; } };
}

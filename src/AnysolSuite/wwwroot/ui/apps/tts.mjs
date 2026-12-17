// Text to Speech: reads text aloud with the voices built into the browser and operating system
// (including Indian English, Hindi, Tamil, Telugu and more where installed). Nothing is uploaded.
export function mount({ host }) {
  const synth = globalThis.speechSynthesis;
  host.innerHTML = `
    <div class="app">
      ${synth ? "" : '<p class="error">This browser can\'t read text aloud. Try Chrome, Edge or Safari.</p>'}
      <div class="field"><label for="ts-t">Text</label><textarea id="ts-t" rows="7" maxlength="32000">Welcome to Anysol Tools. Type or paste any text here and press Play.</textarea><small class="muted ts-count"></small></div>
      <div class="app-row">
        <div class="field grow"><label for="ts-v">Voice</label><select id="ts-v"></select></div>
        <div class="field"><label for="ts-r">Speed <span class="ts-rv">1.0</span>×</label><input id="ts-r" type="range" min="0.5" max="2" step="0.1" value="1"></div>
        <div class="field"><label for="ts-p">Pitch <span class="ts-pv">1.0</span></label><input id="ts-p" type="range" min="0.5" max="1.5" step="0.1" value="1"></div>
      </div>
      <div class="app-row"><button type="button" class="btn primary ts-play" style="width:auto">▶ Play</button><button type="button" class="btn small ts-pause">Pause</button><button type="button" class="btn small ts-stop">Stop</button></div>
      <p class="muted">Voices come from your device, so the choice differs between phones and computers. Speech is generated on your device.</p>
    </div>`;
  const q = (s) => host.querySelector(s);
  if (!synth) return { setFiles() {}, destroy() {} };
  function voices() {
    const list = synth.getVoices().slice().sort((a, b) => (b.lang.endsWith("IN") - a.lang.endsWith("IN")) || a.lang.localeCompare(b.lang) || a.name.localeCompare(b.name));
    const sel = q("#ts-v"), keep = sel.value;
    sel.replaceChildren(...list.map((v) => Object.assign(document.createElement("option"), { value: v.voiceURI, textContent: `${v.name} (${v.lang})${v.default ? " · default" : ""}` })));
    if (keep) sel.value = keep;
    else { const pref = list.find((v) => v.lang === "en-IN") || list.find((v) => v.default); if (pref) sel.value = pref.voiceURI; }
  }
  voices();
  synth.addEventListener?.("voiceschanged", voices);
  const count = () => (q(".ts-count").textContent = `${q("#ts-t").value.length.toLocaleString()} / 32,000 characters`);
  q("#ts-t").addEventListener("input", count); count();
  q("#ts-r").addEventListener("input", () => (q(".ts-rv").textContent = Number(q("#ts-r").value).toFixed(1)));
  q("#ts-p").addEventListener("input", () => (q(".ts-pv").textContent = Number(q("#ts-p").value).toFixed(1)));
  q(".ts-play").addEventListener("click", () => {
    synth.cancel();
    const voice = synth.getVoices().find((v) => v.voiceURI === q("#ts-v").value);
    // speak sentence by sentence: long single utterances get cut off in some browsers
    const parts = q("#ts-t").value.match(/[^.!?।\n]+[.!?।]*\s*/g) || [];
    for (const part of parts) {
      if (!part.trim()) continue;
      const u = new SpeechSynthesisUtterance(part.trim());
      if (voice) { u.voice = voice; u.lang = voice.lang; }
      u.rate = Number(q("#ts-r").value); u.pitch = Number(q("#ts-p").value);
      synth.speak(u);
    }
  });
  q(".ts-pause").addEventListener("click", (e) => {
    if (synth.paused) { synth.resume(); e.currentTarget.textContent = "Pause"; }
    else if (synth.speaking) { synth.pause(); e.currentTarget.textContent = "Resume"; }
  });
  q(".ts-stop").addEventListener("click", () => { synth.cancel(); q(".ts-pause").textContent = "Pause"; });
  return { setFiles() {}, destroy() { synth.cancel(); synth.removeEventListener?.("voiceschanged", voices); } };
}

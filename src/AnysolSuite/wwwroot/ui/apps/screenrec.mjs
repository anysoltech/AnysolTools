// Screen recorder: getDisplayMedia + MediaRecorder, all in the browser. The recording never leaves the device.
const V = new URL(import.meta.url).searchParams.get("v") || "";
const K = await import(`/ui/kit.mjs?v=${V}`);
const TYPES = ["video/mp4;codecs=avc1,mp4a", "video/mp4", "video/webm;codecs=vp9,opus", "video/webm;codecs=vp8,opus", "video/webm"];

export function mount({ host }) {
  const ok = !!(navigator.mediaDevices?.getDisplayMedia && window.MediaRecorder);
  host.innerHTML = `
    <div class="app">
      ${ok ? "" : `<p class="error">This browser can't record the screen. Use Chrome, Edge or Firefox on a computer.</p>`}
      <div class="app-row">
        <label class="check"><input type="checkbox" class="sr-mic"> Include my microphone</label>
        <label class="check"><input type="checkbox" class="sr-sys" checked> Include tab or system sound (when shared)</label>
        <div class="field"><label for="sr-q">Quality</label><select id="sr-q"><option value="2500000">Standard</option><option value="6000000" selected>High</option><option value="1000000">Small file</option></select></div>
      </div>
      <div class="app-row" style="align-items:center">
        <button type="button" class="btn primary sr-go" style="width:auto"${ok ? "" : " disabled"}>Start recording</button>
        <button type="button" class="btn sr-stop" style="width:auto" hidden>Stop</button>
        <b class="sr-time mono" hidden>00:00</b>
      </div>
      <video class="sr-vid" controls playsinline style="max-width:100%;border-radius:10px;background:#000" hidden></video>
      <div class="app-row sr-out" hidden><button type="button" class="btn primary sr-dl" style="width:auto">Download video</button><span class="muted sr-meta"></span></div>
      <p class="error sr-err" hidden></p>
      <p class="muted small">Your browser asks what to share. The video is made on this device and is never uploaded.</p>
    </div>`;
  const q = (s) => host.querySelector(s);
  let rec = null, streams = [], chunks = [], blob = null, url = null, timer = 0, t0 = 0, actx = null;
  const stopAll = () => { streams.forEach((s) => s.getTracks().forEach((t) => t.stop())); streams = []; actx?.close(); actx = null; clearInterval(timer); };

  q(".sr-go").addEventListener("click", async () => {
    K.say(q(".sr-err"), "");
    try {
      let screen;
      try { screen = await navigator.mediaDevices.getDisplayMedia({ video: { frameRate: 30 }, audio: q(".sr-sys").checked }); }
      catch (e) { if (e?.name === "NotAllowedError" || !q(".sr-sys").checked) throw e; screen = await navigator.mediaDevices.getDisplayMedia({ video: { frameRate: 30 } }); }
      streams.push(screen);
      const tracks = [...screen.getVideoTracks()];
      const audio = [...screen.getAudioTracks()];
      if (q(".sr-mic").checked) {
        try { const mic = await navigator.mediaDevices.getUserMedia({ audio: { echoCancellation: true, noiseSuppression: true } }); streams.push(mic); audio.push(...mic.getAudioTracks()); }
        catch { K.say(q(".sr-err"), "The microphone wasn't allowed, so recording without it."); }
      }
      if (audio.length > 1) { // mix screen sound and microphone into one track
        actx = new AudioContext(); const dest = actx.createMediaStreamDestination();
        audio.forEach((t) => actx.createMediaStreamSource(new MediaStream([t])).connect(dest));
        tracks.push(...dest.stream.getAudioTracks());
      } else tracks.push(...audio);
      const type = TYPES.find((t) => MediaRecorder.isTypeSupported(t)) || "";
      rec = new MediaRecorder(new MediaStream(tracks), { mimeType: type || undefined, videoBitsPerSecond: +q("#sr-q").value });
      chunks = [];
      rec.ondataavailable = (e) => e.data.size && chunks.push(e.data);
      rec.onstop = () => {
        stopAll();
        blob = new Blob(chunks, { type: rec.mimeType || "video/webm" });
        if (url) URL.revokeObjectURL(url);
        q(".sr-vid").src = url = URL.createObjectURL(blob); q(".sr-vid").hidden = false;
        q(".sr-meta").textContent = `${q(".sr-time").textContent} · ${K.fmtSize(blob.size)} · ${blob.type.includes("mp4") ? "MP4" : "WebM"}`;
        q(".sr-out").hidden = false; q(".sr-go").hidden = false; q(".sr-stop").hidden = true;
      };
      screen.getVideoTracks()[0].addEventListener("ended", () => rec?.state === "recording" && rec.stop());
      rec.start(1000);
      t0 = Date.now(); q(".sr-time").hidden = false;
      timer = setInterval(() => { const s = Math.floor((Date.now() - t0) / 1000); q(".sr-time").textContent = `${String(Math.floor(s / 60)).padStart(2, "0")}:${String(s % 60).padStart(2, "0")}`; }, 500);
      q(".sr-go").hidden = true; q(".sr-stop").hidden = false; q(".sr-out").hidden = true;
    } catch (e) {
      stopAll();
      if (e?.name !== "NotAllowedError") K.say(q(".sr-err"), "Recording couldn't start: " + (e?.message || e));
    }
  });
  q(".sr-stop").addEventListener("click", () => rec?.state === "recording" && rec.stop());
  q(".sr-dl").addEventListener("click", () => blob && K.download(blob, `screen-recording-${new Date().toISOString().slice(0, 16).replace(/[:T]/g, "-")}.${blob.type.includes("mp4") ? "mp4" : "webm"}`));
  return { setFiles() {}, destroy() { if (rec?.state === "recording") { rec.onstop = null; rec.stop(); } stopAll(); if (url) URL.revokeObjectURL(url); } };
}
